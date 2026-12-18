using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading.Tasks;

namespace SysprepHelper.Services;

internal sealed record WindowsPasswordPolicy(int? MinimumLength, bool? RequiresComplexity, string? ReadError = null)
{
    public string? GetConfirmationMessage(string userName, SecureString password)
    {
        var warnings = new List<string>();
        if (ReadError is not null)
        {
            warnings.Add(ReadError);
        }
        else
        {
            if (MinimumLength is null)
            {
                warnings.Add("Windows パスワードポリシーの最小文字数を取得できませんでした。");
            }

            if (RequiresComplexity is null)
            {
                warnings.Add("Windows パスワードポリシーの複雑さ設定を取得できませんでした。");
            }
        }

        var minimum = Math.Max(MinimumLength ?? 0, RequiresComplexity == true ? 6 : 0);
        if (password.Length < minimum)
        {
            warnings.Add($"Windows パスワードポリシーでは {minimum} 文字以上が必要です。");
        }

        if (RequiresComplexity == true)
        {
            CheckComplexity(userName, password, warnings);
        }

        return warnings.Count == 0 ? null : string.Join(Environment.NewLine, warnings);
    }

    private static void CheckComplexity(string userName, SecureString password, List<string> warnings)
    {
        var characters = new char[password.Length];
        var buffer = Marshal.SecureStringToBSTR(password);
        try
        {
            Marshal.Copy(buffer, characters, 0, characters.Length);
            ReadOnlySpan<char> text = characters;
            if (userName.Length >= 3 && text.Contains(userName.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add("Windows の複雑さ要件では、パスワードにユーザー名を含めることはできません。");
            }

            var categories = new HashSet<UnicodeCategory>();
            foreach (var character in text.EnumerateRunes())
            {
                if (Rune.IsUpper(character)) categories.Add(UnicodeCategory.UppercaseLetter);
                else if (Rune.IsLower(character)) categories.Add(UnicodeCategory.LowercaseLetter);
                else if (character.Value is >= '0' and <= '9') categories.Add(UnicodeCategory.DecimalDigitNumber);
                else if (Rune.IsLetter(character)) categories.Add(UnicodeCategory.OtherLetter);
                else if (character.Value is >= '!' and <= '~' || Rune.IsPunctuation(character))
                    categories.Add(UnicodeCategory.OtherPunctuation);
            }

            if (categories.Count < 3)
            {
                warnings.Add("Windows の複雑さ要件では、大文字、小文字、数字、記号、その他の文字（漢字など）のうち3種類以上が必要です。");
            }
        }
        finally
        {
            Array.Clear(characters);
            Marshal.ZeroFreeBSTR(buffer);
        }
    }
}

internal sealed class WindowsPasswordPolicyService(IWindowsProcessRunner processes)
{
    public async Task<WindowsPasswordPolicy> ReadAsync()
    {
        DirectoryInfo? directory = null;
        try
        {
            directory = Directory.CreateTempSubdirectory("SysprepHelper.Policy.");
            var config = Path.Combine(directory.FullName, "policy.inf");
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "secedit.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in new[] { "/export", "/mergedpolicy", "/cfg", config, "/areas", "SECURITYPOLICY",
                "/log", Path.Combine(directory.FullName, "export.log"), "/quiet" })
            {
                start.ArgumentList.Add(argument);
            }

            var process = await processes.RunAsync(start);
            return process.ExitCode == 0
                ? Parse(File.ReadAllText(config))
                : new(null, null, $"Windows パスワードポリシーを取得できませんでした（終了コード: 0x{process.ExitCode:X8}）。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception
            or InvalidOperationException or SecurityException)
        {
            return new(null, null, "Windows パスワードポリシーを取得できませんでした。管理者権限と Windows の設定を確認してください。");
        }
        finally
        {
            if (directory is not null)
            {
                try
                {
                    File.Delete(Path.Combine(directory.FullName, "policy.inf"));
                    File.Delete(Path.Combine(directory.FullName, "export.log"));
                    directory.Delete();
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
                {
                    // A temporary policy export contains no supplied credentials.
                }
            }
        }
    }

    internal static WindowsPasswordPolicy Parse(string configuration)
    {
        int? minimumLength = null;
        bool? requiresComplexity = null;
        var systemAccess = false;
        using var reader = new StringReader(configuration);
        while (reader.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line.StartsWith('['))
            {
                systemAccess = string.Equals(line, "[System Access]", StringComparison.OrdinalIgnoreCase);
            }

            if (!systemAccess)
            {
                continue;
            }

            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                continue;
            }

            if (string.Equals(parts[0], "MinimumPasswordLength", StringComparison.OrdinalIgnoreCase))
            {
                minimumLength = value;
            }
            else if (string.Equals(parts[0], "PasswordComplexity", StringComparison.OrdinalIgnoreCase))
            {
                requiresComplexity = value != 0;
            }
        }

        return new(minimumLength, requiresComplexity);
    }
}

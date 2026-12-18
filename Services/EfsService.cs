using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IEfsService
{
    Task<CheckResult> GetStatusAsync();
}

internal sealed class EfsService(SysprepPaths paths, IWindowsProcessRunner processes) : IEfsService
{
    public async Task<CheckResult> GetStatusAsync()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding((int)GetOEMCP());
        var start = new ProcessStartInfo(Path.Combine(paths.SystemDirectory, "cipher.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding
        };
        // /n is essential: /u without /n can update EFS keys.
        start.ArgumentList.Add("/u");
        start.ArgumentList.Add("/n");
        start.ArgumentList.Add("/h");

        return Evaluate(await processes.RunAsync(start));
    }

    internal static CheckResult Evaluate(WindowsProcessResult process)
    {
        var encryptedPaths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var unexpectedOutput = false;
        var recognizedHeader = false;
        using var reader = new StringReader(process.Output);
        while (reader.ReadLine() is { } line)
        {
            var text = line.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (text.StartsWith("E ", StringComparison.OrdinalIgnoreCase))
            {
                text = text[2..].TrimStart();
            }

            var path = text.Trim('"');
            if (Path.IsPathFullyQualified(path))
            {
                encryptedPaths.Add(path);
            }
            else if (IsResultHeader(text))
            {
                recognizedHeader = true;
            }
            else
            {
                unexpectedOutput = true;
            }
        }

        var incomplete = process.ExitCode != 0 || !string.IsNullOrWhiteSpace(process.ErrorOutput) || unexpectedOutput;
        if (encryptedPaths.Count > 0)
        {
            var detail = $"EFS 暗号化ファイル・フォルダーが {encryptedPaths.Count} 件見つかりました。Sysprep 後にアクセスできなくなる可能性があります。暗号化したユーザーで確認・解除し、再チェックしてください。"
                + Environment.NewLine + string.Join(Environment.NewLine, encryptedPaths);
            if (incomplete)
            {
                detail += Environment.NewLine + "検索結果の一部を確認できませんでした。";
            }

            return new(CheckState.NeedsAction, detail);
        }

        return !incomplete && recognizedHeader ? new(CheckState.Confirmed)
            : new(CheckState.Unknown, "EFS 暗号化ファイルの検索結果を確認できませんでした。アクセス権限を確認し、再チェックしてください。"
                + (process.ExitCode != 0 ? $"（終了コード: 0x{process.ExitCode:X8}）" : ""));
    }

    private static bool IsResultHeader(string line)
    {
        // Match the result heading, not a diagnostic line sharing some of its words.
        return string.Equals(line, "Encrypted File(s) on your system:", StringComparison.OrdinalIgnoreCase)
            || string.Equals(line, "このシステムの暗号化されたファイル:", StringComparison.Ordinal)
            || string.Equals(line, "このシステムの暗号化されたファイル：", StringComparison.Ordinal);
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetOEMCP();
}

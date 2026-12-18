using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using SysprepHelper.Services;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class WindowsPasswordPolicyTests
{
    [Theory]
    [InlineData(0, false, "a", null)]
    [InlineData(8, false, "abc", "8 文字以上")]
    [InlineData(8, false, "abcdefgh", null)]
    [InlineData(0, true, "Ab1", "6 文字以上")]
    [InlineData(8, true, "Abcdefg1", null)]
    [InlineData(8, true, "abcdefgh", "3種類以上")]
    [InlineData(8, true, "Abcdefg!", null)]
    [InlineData(8, true, "administratorA1!", "ユーザー名")]
    [InlineData(8, true, "日本語漢字Aa1", null)]
    [InlineData(8, true, "Abcdefg€", "3種類以上")]
    [InlineData(8, true, "Abcdefg$", null)]
    [InlineData(null, false, "abc", "最小文字数を取得できません")]
    [InlineData(3, null, "abc", "複雑さ設定を取得できません")]
    public void ChecksConfiguredMinimumAndComplexity(int? minimum, bool? complexity, string text, string? expectedWarning)
    {
        using var password = new SecureString();
        foreach (var character in text)
        {
            password.AppendChar(character);
        }

        var result = new WindowsPasswordPolicy(minimum, complexity).GetConfirmationMessage("Administrator", password);
        if (expectedWarning is null)
        {
            Assert.Null(result);
        }
        else
        {
            Assert.Contains(expectedWarning, result);
            Assert.DoesNotContain(text, result);
        }
    }

    [Fact]
    public void ReadsOnlyPasswordSettingsFromSystemAccessSection()
    {
        var policy = WindowsPasswordPolicyService.Parse("[System Access]\r\nMinimumPasswordLength = 16\r\nPasswordComplexity = 1\r\n[Other]\r\nMinimumPasswordLength = 0");
        Assert.Equal(16, policy.MinimumLength);
        Assert.True(policy.RequiresComplexity);
    }

    [Fact]
    public void InvalidAndMissingSettingsRemainUnknown()
    {
        var policy = WindowsPasswordPolicyService.Parse("[System Access]\nMinimumPasswordLength = -1\nPasswordComplexity = invalid");
        Assert.Null(policy.MinimumLength);
        Assert.Null(policy.RequiresComplexity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task ExportReadsPolicyAndCleansTemporaryFiles(int exitCode)
    {
        var directories = new List<string>();
        var runner = new StubRunner(start =>
        {
            Assert.Equal(Path.Combine(Environment.SystemDirectory, "secedit.exe"), start.FileName);
            Assert.Equal("/export", start.ArgumentList[0]);
            Assert.Equal(directories.Count == 0, start.ArgumentList.Contains("/mergedpolicy"));
            Assert.Contains("SECURITYPOLICY", start.ArgumentList);
            var path = start.ArgumentList[start.ArgumentList.IndexOf("/cfg") + 1];
            directories.Add(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "[System Access]\r\nMinimumPasswordLength = 7\r\nPasswordComplexity = 0", Encoding.Unicode);
            return new WindowsProcessResult(exitCode, "");
        });

        var policy = await new WindowsPasswordPolicyService(runner, () => null).ReadAsync();

        Assert.All(directories, directory => Assert.False(Directory.Exists(directory)));
        if (exitCode == 0)
        {
            Assert.Single(directories);
            Assert.Equal(7, policy.MinimumLength);
            Assert.False(policy.RequiresComplexity);
        }
        else
        {
            Assert.Equal(2, directories.Count);
            Assert.Null(policy.MinimumLength);
            Assert.Null(policy.RequiresComplexity);
            Assert.Contains("エクスポートに失敗しました", policy.ReadError);
        }
    }

    [Fact]
    public async Task MissingMergedSettingsUseSamMinimumAndLocalComplexity()
    {
        var exports = new List<bool>();
        var runner = new StubRunner(start =>
        {
            var merged = start.ArgumentList.Contains("/mergedpolicy");
            exports.Add(merged);
            var path = start.ArgumentList[start.ArgumentList.IndexOf("/cfg") + 1];
            File.WriteAllText(path, merged ? "[Unicode]\nUnicode=yes\n[Version]\nRevision=1" :
                "[System Access]\nMinimumPasswordLength = 12\nPasswordComplexity = 1", Encoding.Unicode);
            return new WindowsProcessResult(0, "");
        });

        var policy = await new WindowsPasswordPolicyService(runner, () => 8).ReadAsync();

        Assert.Equal(new[] { true, false }, exports);
        Assert.Equal(8, policy.MinimumLength);
        Assert.True(policy.RequiresComplexity);
        Assert.Null(policy.ReadError);
        using var password = new SecureString();
        foreach (var character in "Abcdefg1") password.AppendChar(character);
        Assert.Null(policy.GetConfirmationMessage("Administrator", password));
    }

    [Fact]
    public async Task SamMinimumSurvivesWhenBothExportsOmitComplexity()
    {
        var runner = new StubRunner(start =>
        {
            var path = start.ArgumentList[start.ArgumentList.IndexOf("/cfg") + 1];
            File.WriteAllText(path, "[System Access]\nMinimumPasswordLength = 0", Encoding.Unicode);
            return new WindowsProcessResult(0, "");
        });

        var policy = await new WindowsPasswordPolicyService(runner, () => 10).ReadAsync();

        Assert.Equal(10, policy.MinimumLength);
        Assert.Null(policy.RequiresComplexity);
        Assert.Contains("必要な設定項目がありませんでした", policy.ReadError);
    }

    [Fact]
    public async Task ReadsUnicodeExportWithoutByteOrderMarkAndWithInlineComments()
    {
        var runner = new StubRunner(start =>
        {
            Assert.Contains("/mergedpolicy", start.ArgumentList);
            var path = start.ArgumentList[start.ArgumentList.IndexOf("/cfg") + 1];
            File.WriteAllText(path, "[System Access] ; comment\nMinimumPasswordLength = 5 ; comment\nPasswordComplexity = 0",
                new UnicodeEncoding(bigEndian: false, byteOrderMark: false));
            return new WindowsProcessResult(0, "");
        });

        var policy = await new WindowsPasswordPolicyService(runner, () => null).ReadAsync();

        Assert.Equal(5, policy.MinimumLength);
        Assert.False(policy.RequiresComplexity);
        Assert.Null(policy.ReadError);
    }

    private sealed class StubRunner(Func<ProcessStartInfo, WindowsProcessResult> run) : IWindowsProcessRunner
    {
        public Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken = default) => Task.FromResult(run(startInfo));
    }
}

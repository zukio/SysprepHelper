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
        string? directory = null;
        var runner = new StubRunner(start =>
        {
            Assert.Equal(Path.Combine(Environment.SystemDirectory, "secedit.exe"), start.FileName);
            Assert.Equal("/export", start.ArgumentList[0]);
            Assert.Contains("/mergedpolicy", start.ArgumentList);
            Assert.Contains("SECURITYPOLICY", start.ArgumentList);
            var path = start.ArgumentList[start.ArgumentList.IndexOf("/cfg") + 1];
            directory = Path.GetDirectoryName(path)!;
            File.WriteAllText(path, "[System Access]\r\nMinimumPasswordLength = 7\r\nPasswordComplexity = 0", Encoding.Unicode);
            return new WindowsProcessResult(exitCode, "");
        });

        var policy = await new WindowsPasswordPolicyService(runner).ReadAsync();

        Assert.NotNull(directory);
        Assert.False(Directory.Exists(directory));
        if (exitCode == 0)
        {
            Assert.Equal(7, policy.MinimumLength);
            Assert.False(policy.RequiresComplexity);
        }
        else
        {
            Assert.Null(policy.MinimumLength);
            Assert.Null(policy.RequiresComplexity);
            Assert.Contains("取得できませんでした", policy.ReadError);
        }
    }

    private sealed class StubRunner(Func<ProcessStartInfo, WindowsProcessResult> run) : IWindowsProcessRunner
    {
        public Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo) => Task.FromResult(run(startInfo));
    }
}

using System.Diagnostics;
using System.IO;
using SysprepHelper.Models;
using SysprepHelper.Services;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class EfsServiceTests
{
    [Theory]
    [InlineData(0, "Encrypted File(s) on your system:\r\n", "", nameof(CheckState.Confirmed))]
    [InlineData(0, "このシステムの暗号化されたファイル:\n", "", nameof(CheckState.Confirmed))]
    [InlineData(0, "Encrypted File(s) on your system:\nC:\\Users\\Test\\秘密.txt\nD:\\EncryptedFolder\\", "", nameof(CheckState.NeedsAction))]
    [InlineData(1, "Encrypted File(s) on your system:\nC:\\Users\\Test\\secret.txt", "Access denied", nameof(CheckState.NeedsAction))]
    [InlineData(1, "Encrypted File(s) on your system:\n", "", nameof(CheckState.Unknown))]
    [InlineData(-1, "Encrypted File(s) on your system:\n", "", nameof(CheckState.Unknown))]
    [InlineData(unchecked((int)0xC000013A), "Encrypted File(s) on your system:\n", "", nameof(CheckState.Unknown))]
    [InlineData(0, "Encrypted File(s) on your system:\nAccess denied", "", nameof(CheckState.Unknown))]
    [InlineData(0, "Encrypted File(s) on your system:\n", "Access denied", nameof(CheckState.Unknown))]
    [InlineData(0, "このシステムの暗号化されたファイル:\nアクセスが拒否されました。", "", nameof(CheckState.Unknown))]
    [InlineData(0, "Error searching encrypted files:", "", nameof(CheckState.Unknown))]
    [InlineData(0, "暗号化ファイルの検索に失敗しました:", "", nameof(CheckState.Unknown))]
    [InlineData(0, "", "", nameof(CheckState.Unknown))]
    public void ScanClassifiesFindingsAndFailures(int exitCode, string output, string errors, string state)
    {
        var result = EfsService.Evaluate(new WindowsProcessResult(exitCode, output, errors));
        Assert.Equal(state, result.State.ToString());
        if (result.State == CheckState.NeedsAction)
        {
            Assert.Contains("Sysprep 後にアクセスできなくなる可能性", result.Detail);
            Assert.Contains("C:\\Users\\Test\\", result.Detail);
        }

        if (output.Contains("D:\\EncryptedFolder\\")) Assert.Contains("D:\\EncryptedFolder\\", result.Detail);
    }

    [Fact]
    public async Task CipherIsInvokedWithReadOnlyArguments()
    {
        var paths = new SysprepPaths(@"E:\USB", @"D:\Windows\System32");
        var runner = new StubRunner(start =>
        {
            Assert.Equal(Path.Combine(paths.SystemDirectory, "cipher.exe"), start.FileName);
            Assert.Equal(new[] { "/u", "/n", "/h" }, start.ArgumentList);
            Assert.True(start.RedirectStandardOutput);
            Assert.True(start.RedirectStandardError);
            return new WindowsProcessResult(0, "Encrypted File(s) on your system:\n");
        });

        Assert.Equal(CheckState.Confirmed, (await new EfsService(paths, runner).GetStatusAsync()).State);
    }

    private sealed class StubRunner(Func<ProcessStartInfo, WindowsProcessResult> run) : IWindowsProcessRunner
    {
        public Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo) => Task.FromResult(run(startInfo));
    }
}

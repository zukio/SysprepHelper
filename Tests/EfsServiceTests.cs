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

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InterruptedOrTimedOutScanPreservesPartialFindings(bool timeout, bool foundFile)
    {
        var paths = new SysprepPaths(@"E:\USB", @"D:\Windows\System32");
        var output = "Encrypted File(s) on your system:\n" + (foundFile ? @"D:\Encrypted.txt" + "\n" : "");
        var runner = new CancelableRunner(output);
        using var cancellation = new CancellationTokenSource();
        var service = new EfsService(paths, runner, timeout ? TimeSpan.FromMilliseconds(50) : TimeSpan.FromMinutes(1));
        var search = service.GetStatusAsync(cancellation.Token);
        if (!timeout)
        {
            cancellation.Cancel();
        }

        var result = await search.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(foundFile ? CheckState.NeedsAction : CheckState.Unknown, result.State);
        Assert.Contains(timeout ? "制限時間" : "中断", result.Detail);
        if (foundFile)
        {
            Assert.Contains(@"D:\Encrypted.txt", result.Detail);
        }
    }

    [Fact]
    public async Task ProcessCancellationTerminatesOnlyTheStartedProcessAndKeepsItsOutput()
    {
        var pidPath = Path.Combine(Path.GetTempPath(), $"SysprepHelper-Test-{Guid.NewGuid():N}.pid");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add("[Console]::WriteLine('test output'); [Console]::Out.Flush(); [IO.File]::WriteAllText($env:SYSPREPHELPER_TEST_PID, [string]$PID); Start-Sleep -Seconds 120");
        start.Environment["SYSPREPHELPER_TEST_PID"] = pidPath;
        using var cancellation = new CancellationTokenSource();
        var running = new WindowsProcessRunner().RunAsync(start, cancellation.Token);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!File.Exists(pidPath))
            {
                await Task.Delay(30, timeout.Token);
            }

            // Wait until the PID file has been written completely before identifying the process.
            var pidText = "";
            while (string.IsNullOrWhiteSpace(pidText))
            {
                try { pidText = File.ReadAllText(pidPath); }
                catch (IOException) { }
                if (string.IsNullOrWhiteSpace(pidText)) await Task.Delay(30, timeout.Token);
            }

            using var process = Process.GetProcessById(int.Parse(pidText));
            Assert.False(process.HasExited);
            cancellation.Cancel();
            var result = await running.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(process.HasExited);
            Assert.True(result.WasCanceled);
            Assert.Contains("test output", result.Output);
        }
        finally
        {
            cancellation.Cancel();
            try { await running.WaitAsync(TimeSpan.FromSeconds(15)); }
            finally { File.Delete(pidPath); }
        }
    }

    private sealed class StubRunner(Func<ProcessStartInfo, WindowsProcessResult> run) : IWindowsProcessRunner
    {
        public Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken = default) => Task.FromResult(run(startInfo));
    }

    private sealed class CancelableRunner(string output) : IWindowsProcessRunner
    {
        public async Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken = default)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new(0, output, WasCanceled: true);
            }

            throw new InvalidOperationException("The scan must be canceled.");
        }
    }
}

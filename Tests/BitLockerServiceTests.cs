using System.Diagnostics;
using System.Text;
using SysprepHelper.Models;
using SysprepHelper.Services;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class BitLockerServiceTests
{
    [Theory]
    [InlineData("FullyDecrypted", 0, nameof(CheckState.Confirmed))]
    [InlineData("FullyDecrypted", 1, nameof(CheckState.NeedsAction))]
    [InlineData("FullyEncrypted", 100, nameof(CheckState.NeedsAction))]
    [InlineData("EncryptionInProgress", 25, nameof(CheckState.NeedsAction))]
    [InlineData("DecryptionInProgress", 0, nameof(CheckState.NeedsAction))]
    [InlineData("DecryptionSuspended", 40, nameof(CheckState.NeedsAction))]
    [InlineData("Unknown", 0, nameof(CheckState.Unknown))]
    [InlineData(null, 0, nameof(CheckState.Unknown))]
    [InlineData("FullyDecrypted", null, nameof(CheckState.Unknown))]
    [InlineData("FullyDecrypted", -1, nameof(CheckState.Unknown))]
    [InlineData("FullyDecrypted", 101, nameof(CheckState.Unknown))]
    public void OnlyFullyDecryptedWithZeroEncryptionIsConfirmed(string? status, int? percentage, string expected)
    {
        var result = BitLockerService.Evaluate(status, percentage);

        Assert.Equal(expected, result.State.ToString());
        Assert.Equal(expected == nameof(CheckState.Confirmed), result.AllowsExecution);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(70, 30)]
    [InlineData(0, 100)]
    public void DecryptionProgressDoesNotPermitExecution(int encrypted, int decrypted)
    {
        var result = BitLockerService.Evaluate("DecryptionInProgress", encrypted);
        Assert.Equal(decrypted, result.Progress);
        Assert.Equal(CheckState.NeedsAction, result.State);
        Assert.False(result.AllowsExecution);
    }

    [Theory]
    [InlineData(0, "Succeeded")]
    [InlineData(1, "Failed")]
    public async Task DisableCommandTargetsOnlyTheOsVolume(int exitCode, string _)
    {
        var paths = new SysprepPaths(@"E:\USB", @"D:\Windows\System32");
        var runner = new StubRunner(start =>
        {
            Assert.Equal("D:", start.Environment["SYSPREPHELPER_OS_VOLUME"]);
            var script = Encoding.Unicode.GetString(Convert.FromBase64String(start.ArgumentList[^1]));
            Assert.Contains("Disable-BitLocker -MountPoint $env:SYSPREPHELPER_OS_VOLUME", script);
            return new WindowsProcessResult(exitCode, "");
        });
        var service = new BitLockerService(paths, runner);
        if (exitCode == 0) await service.DisableAsync();
        else await Assert.ThrowsAsync<InvalidOperationException>(service.DisableAsync);
    }

    [Theory]
    [InlineData(0, "{\"MountPoint\":\"D:\",\"VolumeStatus\":\"FullyDecrypted\",\"EncryptionPercentage\":0}", nameof(CheckState.Confirmed))]
    [InlineData(0, "{\"MountPoint\":\"D:\",\"VolumeStatus\":\"FullyEncrypted\",\"EncryptionPercentage\":100}", nameof(CheckState.NeedsAction))]
    [InlineData(0, "{\"MountPoint\":\"D:\",\"VolumeStatus\":\"FullyEncrypted\",\"EncryptionPercentage\":100,\"ProtectionStatus\":\"Off\"}", nameof(CheckState.NeedsAction))]
    [InlineData(0, "{\"MountPoint\":\"D:\",\"VolumeStatus\":\"EncryptionInProgress\",\"EncryptionPercentage\":0,\"ProtectionStatus\":\"Off\"}", nameof(CheckState.NeedsAction))]
    [InlineData(0, "{\"MountPoint\":\"C:\",\"VolumeStatus\":\"FullyDecrypted\",\"EncryptionPercentage\":0}", nameof(CheckState.Unknown))]
    [InlineData(1, "{\"MountPoint\":\"D:\",\"VolumeStatus\":\"FullyDecrypted\",\"EncryptionPercentage\":0}", nameof(CheckState.Unknown))]
    [InlineData(0, "{}", nameof(CheckState.Unknown))]
    [InlineData(0, "invalid output", nameof(CheckState.Unknown))]
    public async Task QueriesOnlyTheWindowsVolumeAndHandlesTheReturnedData(int exitCode, string output, string expected)
    {
        var paths = new SysprepPaths(@"E:\USB", @"D:\Windows\System32");
        var runner = new StubRunner(start =>
        {
            Assert.Equal(paths.PowerShell, start.FileName);
            Assert.Equal("D:", start.Environment["SYSPREPHELPER_OS_VOLUME"]);
            Assert.True(start.RedirectStandardOutput);
            var script = Encoding.Unicode.GetString(Convert.FromBase64String(start.ArgumentList[^1]));
            Assert.Contains("Get-BitLockerVolume -MountPoint $env:SYSPREPHELPER_OS_VOLUME", script);
            Assert.DoesNotContain("Disable-BitLocker", script);
            Assert.DoesNotContain("KeyProtector", script);
            return new WindowsProcessResult(exitCode, output);
        });

        var result = await new BitLockerService(paths, runner).GetStatusAsync();

        Assert.Equal(expected, result.State.ToString());
    }

    private sealed class StubRunner(Func<ProcessStartInfo, WindowsProcessResult> run) : IWindowsProcessRunner
    {
        public Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken = default) => Task.FromResult(run(startInfo));
    }
}

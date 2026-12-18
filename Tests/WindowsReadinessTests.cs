using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using SysprepHelper.Models;
using SysprepHelper.Services;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class WindowsReadinessTests
{
    [Fact]
    public async Task UpdateFailureDoesNotAffectOtherReadinessChecks()
    {
        var components = new FailingUpdateReadinessComponents();
        var service = new WindowsReadinessService(
            components, components, components, components, NullLogger<WindowsReadinessService>.Instance);

        var result = await service.CheckReadinessAsync();

        Assert.Equal("Test Windows", result.SystemInfo);
        Assert.Equal(CheckState.Confirmed, result.Store.State);
        Assert.Equal(CheckState.Unknown, result.WindowsUpdate.State);
        Assert.Contains("Windows Update", result.WindowsUpdate.Detail);
        Assert.Equal(CheckState.Confirmed, result.Network.State);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(4, false)]
    [InlineData("2", false)]
    [InlineData(2, true)]
    public void StoreRequiresTheConfiguredDword(object? value, bool confirmed)
    {
        var result = StoreAutoUpdateService.Evaluate(value);
        Assert.Equal(confirmed ? CheckState.Confirmed : CheckState.NeedsAction, result.State);
    }

    [Fact]
    public void StoreWritesAndClearsOnlyAutoDownloadInAnIsolatedRegistryKey()
    {
        var path = $@"Software\SysprepHelper.Tests.{Guid.NewGuid():N}";
        using var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        var service = new StoreAutoUpdateService(RegistryHive.CurrentUser, path);
        try
        {
            service.Clear();
            Assert.Null(user.OpenSubKey(path));
            Assert.Equal(CheckState.NeedsAction, service.GetStatus().State);
            service.Disable();
            Assert.Equal(CheckState.Confirmed, service.GetStatus().State);
            using var key = Assert.IsType<RegistryKey>(user.OpenSubKey(path, writable: true));
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("AutoDownload"));
            Assert.Equal(2, key.GetValue("AutoDownload"));
            key.SetValue("OtherSetting", 17, RegistryValueKind.DWord);

            service.Clear();
            service.Clear();

            Assert.Equal(CheckState.NeedsAction, service.GetStatus().State);
            using var remainingKey = Assert.IsType<RegistryKey>(user.OpenSubKey(path));
            Assert.Null(remainingKey.GetValue("AutoDownload"));
            Assert.Equal(17, remainingKey.GetValue("OtherSetting"));
        }
        finally
        {
            user.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(false, false, 0, nameof(CheckState.Confirmed), true)]
    [InlineData(false, false, 3, nameof(CheckState.Notice), true)]
    [InlineData(false, false, null, nameof(CheckState.Confirmed), true)]
    [InlineData(true, false, 3, nameof(CheckState.NeedsAction), false)]
    [InlineData(false, true, 3, nameof(CheckState.NeedsAction), false)]
    [InlineData(true, true, null, nameof(CheckState.NeedsAction), false)]
    [InlineData(null, false, null, nameof(CheckState.Unknown), false)]
    [InlineData(false, null, null, nameof(CheckState.Unknown), false)]
    [InlineData(null, true, null, nameof(CheckState.NeedsAction), false)]
    [InlineData(true, null, null, nameof(CheckState.NeedsAction), false)]
    public void WindowsUpdateSeparatesReadinessFromAdvisorySearch(
        bool? busy, bool? reboot, int? pendingUpdates, string expected, bool allowsExecution)
    {
        var result = WindowsUpdateService.Evaluate(busy, reboot, pendingUpdates);
        Assert.Equal(expected, result.State.ToString());
        Assert.Equal(allowsExecution, result.AllowsExecution);
        if (result.State == CheckState.Confirmed)
        {
            Assert.Empty(result.Detail);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0x20 | 0x200, false)]
    [InlineData(0x40, true)]
    [InlineData(0x20 | 0x400, true)]
    public void NetworkChecksInternetFlagsForBothProtocols(int connectivity, bool internet)
    {
        var result = NetworkConnectivityService.Evaluate(connectivity);
        Assert.Equal(internet ? CheckState.NeedsAction : CheckState.Confirmed, result.State);
    }

    [Fact]
    public void Windows11DescriptionPreservesEditionAndActualBuild()
    {
        var description = WindowsSystemInfoService.FormatDescription("Windows 10 Pro", "25H2", 26200, 1234);
        Assert.Equal("Windows 11 Pro 25H2（ビルド 26200.1234）", description);
    }

    private sealed class FailingUpdateReadinessComponents :
        IWindowsSystemInfoService, IStoreAutoUpdateService, IWindowsUpdateService, INetworkConnectivityService
    {
        public string GetDescription() => "Test Windows";

        public CheckResult GetStatus() => new(CheckState.Confirmed);

        public CheckResult GetStatus(bool includePendingUpdates) => throw new InvalidOperationException();

        public void Disable()
        {
        }

        public void Clear()
        {
        }

        public void OpenSettings()
        {
        }
    }
}

using SysprepHelper.Resources;
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal sealed class WindowsReadinessService(
    IWindowsSystemInfoService system,
    IStoreAutoUpdateService store,
    IWindowsUpdateService updates,
    INetworkConnectivityService network,
    IBitLockerService bitLocker,
    IEfsService efs,
    IRecycleBinService recycleBin,
    ILogger<WindowsReadinessService> logger) : IReadinessService
{
    public async Task<ReadinessSnapshot> CheckReadinessAsync(CheckResult previousEfs)
    {
        var systemInfo = ReadAsync(system.GetDescription, Strings.SystemInfo, Strings.SystemInfoFailed);
        var recycleBinStatus = CheckRecycleBinAsync();
        var checks = await ReadChecksAsync(includePendingUpdates: true, previousEfs);
        return new(await systemInfo, checks.Store, checks.WindowsUpdate, checks.Network, checks.BitLocker, checks.Efs, await recycleBinStatus);
    }

    public Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync(CheckResult previousEfs) =>
        ReadChecksAsync(includePendingUpdates: false, previousEfs);

    public Task<CheckResult> CheckBitLockerAsync() => ReadAsync(bitLocker.GetStatusAsync, Strings.BitLocker,
        new CheckResult(CheckState.Unknown, Strings.BitLockerReadFailed));

    public Task DisableBitLockerAsync() => bitLocker.DisableAsync();

    public Task<CheckResult> CheckRecycleBinAsync() => ReadAsync(recycleBin.GetStatus, Strings.RecycleBin,
        new CheckResult(CheckState.Unknown, Strings.RecycleBinRecheck));

    public Task EmptyRecycleBinAsync() => Task.Run(recycleBin.Empty);

    public Task<CheckResult> CheckEfsAsync(CancellationToken cancellationToken = default) => ReadAsync(() => efs.GetStatusAsync(cancellationToken), Strings.EfsFiles,
        new CheckResult(CheckState.Unknown, Strings.EfsReadFailed));

    private async Task<RequiredReadinessSnapshot> ReadChecksAsync(bool includePendingUpdates, CheckResult previousEfs)
    {
        var storeStatus = ReadAsync(store.GetStatus, Strings.StoreAutoUpdate,
            new CheckResult(CheckState.Unknown, Strings.StoreReadFailed));
        var updateStatus = ReadAsync(() => updates.GetStatus(includePendingUpdates), "Windows Update",
            new CheckResult(CheckState.Unknown, Strings.UpdateReadFailed));
        var networkStatus = ReadAsync(network.GetStatus, Strings.InternetConnection,
            new CheckResult(CheckState.Unknown, Strings.NetworkReadFailed));
        var bitLockerStatus = CheckBitLockerAsync();
        await Task.WhenAll(storeStatus, updateStatus, networkStatus, bitLockerStatus);
        return new(await storeStatus, await updateStatus, await networkStatus, await bitLockerStatus, previousEfs);
    }

    public Task DisableStoreUpdatesAsync() => Task.Run(store.Disable);

    public Task ClearStoreUpdatePolicyAsync() => Task.Run(store.Clear);

    public Task OpenUpdateSettingsAsync() => Task.Run(updates.OpenSettings);

    public Task OpenNetworkSettingsAsync() => Task.Run(network.OpenSettings);

    private Task<T> ReadAsync<T>(Func<T> read, string checkName, T fallback) =>
        ReadAsync(() => Task.Run(read), checkName, fallback);

    private async Task<T> ReadAsync<T>(Func<Task<T>> read, string checkName, T fallback)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not read {CheckName}.", checkName);
            return fallback;
        }
    }
}

using System;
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
    public async Task<ReadinessSnapshot> CheckReadinessAsync(CheckResult? previousEfs = null)
    {
        var systemInfo = ReadAsync(system.GetDescription, "システム情報", "システム情報を取得できませんでした。");
        var recycleBinStatus = CheckRecycleBinAsync();
        var checks = await ReadChecksAsync(includePendingUpdates: true, previousEfs);
        return new(await systemInfo, checks.Store, checks.WindowsUpdate, checks.Network, checks.BitLocker, checks.Efs, await recycleBinStatus);
    }

    public async Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync(CheckResult? previousEfs = null)
    {
        // EFS can take much longer than the other checks. Refresh the other conditions after it finishes.
        var efsStatus = previousEfs ?? await CheckEfsAsync();
        return await ReadChecksAsync(includePendingUpdates: false, efsStatus);
    }

    public Task<CheckResult> CheckBitLockerAsync() => ReadAsync(bitLocker.GetStatusAsync, "BitLocker・デバイスの暗号化",
        new CheckResult(CheckState.Unknown, "BitLocker の状態を取得できませんでした。Windows の暗号化設定を確認し、再チェックしてください。"));

    public Task DisableBitLockerAsync() => bitLocker.DisableAsync();

    public Task<CheckResult> CheckRecycleBinAsync() => ReadAsync(recycleBin.GetStatus, "ゴミ箱",
        new CheckResult(CheckState.Unknown, "ゴミ箱の状態を確認できませんでした。再チェックしてください。"));

    public Task EmptyRecycleBinAsync() => Task.Run(recycleBin.Empty);

    public Task<CheckResult> CheckEfsAsync() => ReadAsync(efs.GetStatusAsync, "EFS 暗号化ファイル",
        new CheckResult(CheckState.Unknown, "EFS 暗号化ファイルの状態を取得できませんでした。再チェックしてください。"));

    private async Task<RequiredReadinessSnapshot> ReadChecksAsync(bool includePendingUpdates, CheckResult? previousEfs)
    {
        var storeStatus = ReadAsync(store.GetStatus, "Store 自動更新",
            new CheckResult(CheckState.Unknown, "Store の自動更新ポリシーを読み取れませんでした。再チェックしてください。"));
        var updateStatus = ReadAsync(() => updates.GetStatus(includePendingUpdates), "Windows Update",
            new CheckResult(CheckState.Unknown, "Windows Update の状態を取得できませんでした。「更新設定」で確認し、再チェックしてください。"));
        var networkStatus = ReadAsync(network.GetStatus, "インターネット接続",
            new CheckResult(CheckState.Unknown, "Windows から接続状態を取得できませんでした。「接続設定」で状態を確認し、再チェックしてください。"));
        var bitLockerStatus = CheckBitLockerAsync();
        var efsStatus = previousEfs is null ? CheckEfsAsync() : Task.FromResult(previousEfs);

        await Task.WhenAll(storeStatus, updateStatus, networkStatus, bitLockerStatus, efsStatus);
        return new(await storeStatus, await updateStatus, await networkStatus, await bitLockerStatus, await efsStatus);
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
            return await read();
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not read {CheckName}.", checkName);
            return fallback;
        }
    }
}

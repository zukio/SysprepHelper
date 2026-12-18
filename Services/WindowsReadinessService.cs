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
    IRecycleBinService recycleBin,
    ILogger<WindowsReadinessService> logger) : IReadinessService
{
    public async Task<ReadinessSnapshot> CheckReadinessAsync()
    {
        var systemInfo = ReadAsync(system.GetDescription, "システム情報", "システム情報を取得できませんでした。");
        var recycleBinStatus = CheckRecycleBinAsync();
        var checks = await ReadChecksAsync(includePendingUpdates: true);
        return new(await systemInfo, checks.Store, checks.WindowsUpdate, checks.Network, await recycleBinStatus);
    }

    public Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync() => ReadChecksAsync(includePendingUpdates: false);

    public Task<CheckResult> CheckRecycleBinAsync() => ReadAsync(recycleBin.GetStatus, "ゴミ箱",
        new CheckResult(CheckState.Unknown, "ゴミ箱の状態を確認できませんでした。再チェックしてください。"));

    public Task EmptyRecycleBinAsync() => Task.Run(recycleBin.Empty);

    private async Task<RequiredReadinessSnapshot> ReadChecksAsync(bool includePendingUpdates)
    {
        var storeStatus = ReadAsync(store.GetStatus, "Store 自動更新",
            new CheckResult(CheckState.Unknown, "Store の自動更新ポリシーを読み取れませんでした。再チェックしてください。"));
        var updateStatus = ReadAsync(() => updates.GetStatus(includePendingUpdates), "Windows Update",
            new CheckResult(CheckState.Unknown, "Windows Update の状態を取得できませんでした。「更新設定」で確認し、再チェックしてください。"));
        var networkStatus = ReadAsync(network.GetStatus, "インターネット接続",
            new CheckResult(CheckState.Unknown, "Windows から接続状態を取得できませんでした。「接続設定」で状態を確認し、再チェックしてください。"));

        await Task.WhenAll(storeStatus, updateStatus, networkStatus);
        return new(await storeStatus, await updateStatus, await networkStatus);
    }

    public Task DisableStoreUpdatesAsync() => Task.Run(store.Disable);

    public Task ClearStoreUpdatePolicyAsync() => Task.Run(store.Clear);

    public Task OpenUpdateSettingsAsync() => Task.Run(updates.OpenSettings);

    public Task OpenNetworkSettingsAsync() => Task.Run(network.OpenSettings);

    private Task<T> ReadAsync<T>(Func<T> read, string checkName, T fallback) => Task.Run(() =>
    {
        try
        {
            return read();
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not read {CheckName}.", checkName);
            return fallback;
        }
    });
}

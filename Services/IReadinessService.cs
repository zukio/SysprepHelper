using System.Threading;
using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IReadinessService
{
    Task<ReadinessSnapshot> CheckReadinessAsync(CheckResult previousEfs);
    Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync(CheckResult previousEfs);
    Task<CheckResult> CheckEfsAsync(CancellationToken cancellationToken = default);
    Task<CheckResult> CheckBitLockerAsync();
    Task DisableBitLockerAsync();
    Task<CheckResult> CheckRecycleBinAsync();
    Task EmptyRecycleBinAsync();
    Task DisableStoreUpdatesAsync();
    Task ClearStoreUpdatePolicyAsync();
    Task OpenUpdateSettingsAsync();
    Task OpenNetworkSettingsAsync();
}

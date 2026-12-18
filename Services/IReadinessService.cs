using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IReadinessService
{
    Task<ReadinessSnapshot> CheckReadinessAsync(CheckResult? previousEfs = null);
    Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync(CheckResult? previousEfs = null);
    Task<CheckResult> CheckEfsAsync();
    Task<CheckResult> CheckBitLockerAsync();
    Task DisableBitLockerAsync();
    Task<CheckResult> CheckRecycleBinAsync();
    Task EmptyRecycleBinAsync();
    Task DisableStoreUpdatesAsync();
    Task ClearStoreUpdatePolicyAsync();
    Task OpenUpdateSettingsAsync();
    Task OpenNetworkSettingsAsync();
}

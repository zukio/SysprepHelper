using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IReadinessService
{
    Task<ReadinessSnapshot> CheckReadinessAsync();
    Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync();
    Task<CheckResult> CheckRecycleBinAsync();
    Task EmptyRecycleBinAsync();
    Task DisableStoreUpdatesAsync();
    Task ClearStoreUpdatePolicyAsync();
    Task OpenUpdateSettingsAsync();
    Task OpenNetworkSettingsAsync();
}

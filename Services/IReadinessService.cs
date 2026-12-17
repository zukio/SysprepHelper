using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IReadinessService
{
    Task<ReadinessSnapshot> CheckReadinessAsync();
    Task DisableStoreUpdatesAsync();
    Task ClearStoreUpdatePolicyAsync();
    Task OpenUpdateSettingsAsync();
    Task OpenNetworkSettingsAsync();
}

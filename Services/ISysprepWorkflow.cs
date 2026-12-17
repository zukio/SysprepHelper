using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface ISysprepWorkflow
{
    Task<ReadinessSnapshot> CheckReadinessAsync();
    Task DisableStoreUpdatesAsync();
    Task OpenUpdateSettingsAsync();
    Task<SysprepResult> RunSysprepAsync();
    Task<RepairResult> RemovePackageAsync(AppxPackage package);
}

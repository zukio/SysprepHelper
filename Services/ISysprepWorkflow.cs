using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface ISysprepWorkflow
{
    Task<SysprepResult> RunSysprepAsync(LocalAccountCredentials credentials);
    Task<RepairResult> RemovePackageAsync(AppxPackage package);
}

using System;
using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal sealed class DemoSysprepWorkflow : ISysprepWorkflow
{
    private static readonly AppxPackage Photos = new(
        "Microsoft.Windows.Photos", "Microsoft.Windows.Photos_2025.11090.12001.0_x64__8wekyb3d8bbwe");

    private bool _packageRemoved;

    public async Task<SysprepResult> RunSysprepAsync()
    {
        await Task.Delay(800);

        if (_packageRemoved)
        {
            return new(true, "Sysprep が完了しました。", "[デモ] Sysprep completed successfully.");
        }

        return new(false, "プロビジョニング状態の不整合が検出されました。",
            $"[デモ] SYSPRP Package {Photos.FullName} was installed for a user, but not provisioned for all users."
            + Environment.NewLine + "[デモ] SYSPRP Failed to remove apps for the current user: 0x80073CF2",
            "0x80073CF2", Photos);
    }

    public async Task<RepairResult> RemovePackageAsync(AppxPackage package)
    {
        await Task.Delay(600);

        if (package != Photos)
        {
            return new(false, "対象パッケージの削除を確認できませんでした。");
        }

        _packageRemoved = true;
        return new(true, "対象パッケージの削除を確認しました。準備を確認して Sysprep を再実行してください。");
    }
}

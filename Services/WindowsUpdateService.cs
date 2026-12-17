using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IWindowsUpdateService
{
    CheckResult GetStatus(bool includePendingUpdates);
    void OpenSettings();
}

internal sealed class WindowsUpdateService(ILogger<WindowsUpdateService> logger) : IWindowsUpdateService
{
    private const int SearchSucceeded = 2; // WUA OperationResultCode.orcSucceeded

    public CheckResult GetStatus(bool includePendingUpdates)
    {
        var busy = ReadFlag("Microsoft.Update.Installer", instance => (bool)instance.IsBusy);
        var rebootRequired = ReadFlag("Microsoft.Update.SystemInfo", instance => (bool)instance.RebootRequired);
        if (!includePendingUpdates && busy is false && rebootRequired is false)
        {
            return new(CheckState.Confirmed);
        }

        var pendingUpdates = busy is false && rebootRequired is false ? ReadPendingUpdateCount() : null;
        return Evaluate(busy, rebootRequired, pendingUpdates);
    }

    public void OpenSettings()
    {
        using var launch = Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true });
    }

    internal static CheckResult Evaluate(bool? busy, bool? rebootRequired, int? pendingUpdates) =>
        (busy, rebootRequired, pendingUpdates) switch
    {
        (true, true, _) => new(CheckState.NeedsAction, "更新処理中で、再起動も必要です。「更新設定」で状況を確認し、更新と再起動の完了後に再チェックしてください。"),
        (true, _, _) => new(CheckState.NeedsAction, "更新処理中です。「更新設定」で状況を確認し、処理完了後に再チェックしてください。"),
        (_, true, _) => new(CheckState.NeedsAction, "更新を完了するには再起動が必要です。再起動後に再チェックしてください。"),
        (false, false, 0) => new(CheckState.Confirmed),
        (false, false, > 0) => new(CheckState.Notice,
            $"未適用の更新プログラムがあります（ローカル情報で {pendingUpdates} 件）。必要に応じて「更新設定」で確認してください。"),
        (false, false, _) => new(CheckState.Unknown,
            "未適用の更新プログラムをローカル情報から確認できませんでした。必要に応じて「更新設定」で確認してください。",
            IsAdvisory: true),
        _ => new(CheckState.Unknown, "Windows Update の処理状況または再起動要求を取得できませんでした。「更新設定」で状態を確認し、再チェックしてください。")
    };

    private int? ReadPendingUpdateCount()
    {
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Searcher", throwOnError: true)!;
            return ComDispatch.Read<int?>(type, searcher =>
            {
                searcher.Online = false;
                searcher.CanAutomaticallyUpgradeService = false;
                object result = searcher.Search("IsInstalled=0 AND IsHidden=0");
                try
                {
                    var resultCode = (int)((dynamic)result).ResultCode;
                    if (resultCode != SearchSucceeded)
                    {
                        logger.LogWarning("Offline Windows Update search returned result code {ResultCode}.", resultCode);
                        return null;
                    }

                    object updates = ((dynamic)result).Updates;
                    try
                    {
                        return (int)((dynamic)updates).Count;
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(updates);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(result);
                }
            });
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not search the local Windows Update data.");
            return null;
        }
    }

    private bool? ReadFlag(string progId, Func<dynamic, bool> read)
    {
        try
        {
            return ComDispatch.Read(Type.GetTypeFromProgID(progId, throwOnError: true)!, read);
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not read Windows Update status from {ProgId}.", progId);
            return null;
        }
    }
}

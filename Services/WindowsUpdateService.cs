using SysprepHelper.Resources;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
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
    private const string CbsRebootPending = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending";
    private const string UpdateRebootRequired = @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired";
    private const string SessionManager = @"SYSTEM\CurrentControlSet\Control\Session Manager";
    private const string PendingFileRename = "PendingFileRenameOperations";

    public CheckResult GetStatus(bool includePendingUpdates)
    {
        var busy = ReadFlag("Microsoft.Update.Installer", instance => (bool)instance.IsBusy);
        var rebootRequired = ReadFlag("Microsoft.Update.SystemInfo", instance => (bool)instance.RebootRequired);
        var cbs = ReadRegistryFlag(CbsRebootPending, key => key is not null);
        var update = ReadRegistryFlag(UpdateRebootRequired, key => key is not null);
        var rename = ReadRegistryFlag(SessionManager, key => key is null ? null : EvaluatePendingFileRename(key.GetValue(PendingFileRename)));
        var pendingUpdates = includePendingUpdates && busy is false && rebootRequired is false && cbs is false
            && update is false && rename is not null
            ? ReadPendingUpdateCount()
            : null;
        return Evaluate(busy, rebootRequired, pendingUpdates, cbs, update, rename);
    }

    public void OpenSettings()
    {
        using var launch = Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true });
    }

    internal static CheckResult Evaluate(bool? busy, bool? rebootRequired, int? pendingUpdates,
        bool? cbsRebootPending = false, bool? updateRebootRequired = false, bool? pendingFileRename = false)
    {
        var causes = new List<string>();
        if (rebootRequired == true) causes.Add("Windows Update Agent (RebootRequired)");
        if (cbsRebootPending == true) causes.Add("Component Based Servicing (RebootPending)");
        if (updateRebootRequired == true) causes.Add("Windows Update (RebootRequired)");
        var renameNotice = pendingFileRename == true
            ? Strings.FileRenamePending : null;
        if (busy == true || causes.Count > 0)
        {
            var detail = new List<string>();
            if (busy == true) detail.Add(Strings.UpdateBusy);
            if (causes.Count > 0) detail.Add(Strings.Format(Strings.RestartRequired, string.Join(Strings.ListSeparator, causes)));
            if (renameNotice is not null) detail.Add(renameNotice);
            return new(CheckState.NeedsAction, string.Join(Environment.NewLine, detail));
        }

        var unknown = new List<string>();
        if (busy is null) unknown.Add(Strings.UpdateProcessing);
        if (rebootRequired is null) unknown.Add("Windows Update Agent");
        if (cbsRebootPending is null) unknown.Add("CBS RebootPending");
        if (updateRebootRequired is null) unknown.Add("Windows Update RebootRequired");
        if (pendingFileRename is null) unknown.Add(PendingFileRename);
        if (unknown.Count > 0)
        {
            var detail = Strings.Format(Strings.UpdateUnknown, string.Join(Strings.ListSeparator, unknown));
            if (renameNotice is not null) detail += Environment.NewLine + renameNotice + Strings.RestartRecommended;
            return new(CheckState.Unknown, detail);
        }

        var optionalNotice = pendingUpdates > 0
            ? Strings.Format(Strings.PendingUpdates, pendingUpdates) : null;
        var notices = new List<string>();
        if (renameNotice is not null) notices.Add(renameNotice + Strings.RestartRecommended);
        if (optionalNotice is not null) notices.Add(optionalNotice);
        return notices.Count == 0 ? new(CheckState.Confirmed)
            : new(CheckState.Notice, string.Join(Environment.NewLine, notices), OptionalNotice: optionalNotice);
    }

    internal static bool? EvaluatePendingFileRename(object? value) => value switch
    {
        null => false,
        string[] entries => entries.Any(entry => !string.IsNullOrWhiteSpace(entry)),
        _ => null
    };

    private bool? ReadRegistryFlag(string path, Func<RegistryKey?, bool?> read)
    {
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hive.OpenSubKey(path);
            return read(key);
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not read restart state from {RegistryPath}.", path);
            return null;
        }
    }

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

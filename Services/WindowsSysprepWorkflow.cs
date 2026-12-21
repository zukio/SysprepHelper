using SysprepHelper.Resources;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal sealed class WindowsSysprepWorkflow(
    SysprepPaths paths,
    IWindowsProcessRunner processes,
    IAppxRepairService repairService,
    SysprepArtifactStore artifacts,
    UnattendFileService unattend,
    ILogger<WindowsSysprepWorkflow> logger) : ISysprepWorkflow
{
    private FailedRun? _lastFailure;

    public Task<SysprepResult> RunSysprepAsync(LocalAccountCredentials credentials) => Task.Run(() => RunCoreAsync(credentials));

    public Task<RepairResult> RemovePackageAsync(AppxPackage package) => Task.Run(() => RemoveCoreAsync(package));

    private async Task<SysprepResult> RunCoreAsync(LocalAccountCredentials credentials)
    {
        _lastFailure = null;
        GeneratedUnattend prepared;
        try
        {
            prepared = unattend.Prepare(credentials);
        }
        catch (UnattendPreparationException error)
        {
            return new(false, error.Message, "", Started: false);
        }

        SysprepResult result;
        string? warning;
        try
        {
            result = await ExecuteSysprepAsync(prepared.Path);
        }
        finally
        {
            warning = prepared.Cleanup();
        }

        return warning is null ? result : result with { Message = $"{result.Message}{Environment.NewLine}{warning}" };
    }

    private async Task<SysprepResult> ExecuteSysprepAsync(string answerPath)
    {
        var start = CreateStartInfo(answerPath);
        var logReader = new SysprepLogReader(paths.PantherDirectory);
        var runId = $"{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
        var startedAt = DateTime.Now;
        var historySaved = Save(() => artifacts.AppendHistory(Entry(runId, Strings.HistorySysprep, Strings.HistoryRequested,
            Strings.SysprepRequested)));
        WindowsProcessResult process;
        var logSaved = true;
        SysprepDiagnostics? lastSaved = null;
        try
        {
            var execution = processes.RunAsync(start);
            // /shutdown can close this process before it observes the Sysprep exit code.
            while (!execution.IsCompleted)
            {
                if (await Task.WhenAny(execution, Task.Delay(TimeSpan.FromSeconds(1))) == execution)
                {
                    break;
                }

                var snapshot = logReader.Read(startedAt);
                if (snapshot != lastSaved && (snapshot.Activity.Length > 0 || snapshot.Errors.Length > 0))
                {
                    logSaved &= SaveLogs(runId, snapshot);
                    lastSaved = snapshot;
                }
            }

            process = await execution;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogWarning("Sysprep process could not be started or observed (0x{ErrorCode:X8}).", error.HResult);
            var errorMessage = Strings.SysprepStartUnknown;
            historySaved &= Save(() => artifacts.AppendHistory(Entry(runId, Strings.HistorySysprep, Strings.HistoryUnknown,
                errorMessage,
                $"0x{error.HResult:X8}")));
            return new(false, WithWarnings(errorMessage, logSaved && historySaved, false), "", $"0x{error.HResult:X8}", Started: false);
        }

        var diagnostics = logReader.Read(startedAt);
        logSaved &= SaveLogs(runId, diagnostics);
        var processExitCode = $"0x{process.ExitCode:X8}";
        var succeeded = process.ExitCode == 0 && !diagnostics.HasFailure;
        var package = succeeded ? null : diagnostics.Package;
        var code = diagnostics.ErrorCode;
        var message = succeeded ? Strings.SysprepSuccess
            : package is not null ? Strings.SysprepAppxFailure
            : diagnostics.HasFailure ? Strings.SysprepLogFailure
            : Strings.Format(Strings.SysprepExitFailure, processExitCode);
        historySaved &= Save(() => artifacts.AppendHistory(Entry(runId, Strings.HistorySysprep,
            succeeded ? Strings.HistorySucceeded : Strings.HistoryFailed, message, code, package, processExitCode: processExitCode)));
        if (package is not null)
        {
            _lastFailure = new(runId, package, code);
        }

        var log = Strings.Format(Strings.SysprepExitCode, processExitCode);
        if (code is not null)
        {
            log += Strings.Format(Strings.SysprepLogErrorCode, Environment.NewLine, code);
        }
        if (diagnostics.Activity.Length > 0)
        {
            log += $"{Environment.NewLine}{Environment.NewLine}[{SysprepLogReader.ActivityFile}]{Environment.NewLine}{diagnostics.Activity}";
        }

        if (diagnostics.Errors.Length > 0)
        {
            log += $"{Environment.NewLine}{Environment.NewLine}[{SysprepLogReader.ErrorFile}]{Environment.NewLine}{diagnostics.Errors}";
        }

        logSaved &= Save(() => artifacts.WriteLog(runId, "execution.log", log));
        return new(succeeded, WithWarnings(message, logSaved && historySaved, diagnostics.ReadIncomplete), log,
            succeeded ? null : code, package, ProcessExitCode: processExitCode);
    }

    private ProcessStartInfo CreateStartInfo(string answerPath)
    {
        var start = new ProcessStartInfo(Path.Combine(paths.SysprepDirectory, "Sysprep.exe"))
        {
            WorkingDirectory = paths.SysprepDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("/generalize");
        start.ArgumentList.Add("/oobe");
        start.ArgumentList.Add("/shutdown");
        start.ArgumentList.Add($"/unattend:{answerPath}");
        return start;
    }

    private async Task<RepairResult> RemoveCoreAsync(AppxPackage package)
    {
        if (_lastFailure is not { } run ||
            !string.Equals(run.Package.FullName, package.FullName, StringComparison.OrdinalIgnoreCase))
        {
            return new(false, Strings.RemovalTargetUnknown);
        }

        RepairResult result;
        try
        {
            result = await repairService.RemoveAsync(run.Package);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogWarning("Appx repair process could not be observed (0x{ErrorCode:X8}).", error.HResult);
            result = new(false, Strings.Format(Strings.PowerShellRemovalFailed, error.HResult));
        }

        var status = result.RemovalVerified ? (result.TargetFound ? Strings.HistorySucceeded : Strings.HistoryNotFound) : Strings.HistoryFailed;
        var saved = Save(() => artifacts.AppendHistory(Entry(run.Id, Strings.HistoryAppxRepair, status,
            result.Message, run.ErrorCode, run.Package, result.RepairMethod)));
        if (result.RemovalVerified)
        {
            _lastFailure = null;
        }

        return result with { Message = WithWarnings(result.Message, saved, false) };
    }

    private bool SaveLogs(string runId, SysprepDiagnostics diagnostics)
    {
        var activitySaved = Save(() => artifacts.WriteLog(runId, SysprepLogReader.ActivityFile, diagnostics.Activity));
        var errorsSaved = Save(() => artifacts.WriteLog(runId, SysprepLogReader.ErrorFile, diagnostics.Errors));
        return activitySaved && errorsSaved;
    }

    private bool Save(Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning("Sysprep diagnostics could not be written (0x{ErrorCode:X8}).", error.HResult);
            return false;
        }
    }

    private static SysprepHistoryEntry Entry(string id, string operation, string result, string message,
        string? code = null, AppxPackage? package = null, string? repair = null, string? processExitCode = null) =>
        new(id, DateTimeOffset.Now, Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture),
            operation, result, message, code, package?.Name, package?.FullName, repair, processExitCode);

    private static string WithWarnings(string message, bool saved, bool logIncomplete)
    {
        if (logIncomplete)
        {
            message += Strings.Format(Strings.LogReadIncomplete, Environment.NewLine);
        }

        return saved ? message : Strings.Format(Strings.HistorySaveFailed, message, Environment.NewLine);
    }

    private sealed record FailedRun(string Id, AppxPackage Package, string? ErrorCode);
}

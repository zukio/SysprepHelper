using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal sealed class WindowsSysprepWorkflow(
    SysprepPaths paths,
    IWindowsProcessRunner processes,
    AppxRepairService repairService,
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
        var baseline = SysprepLogReader.Mark(paths.PantherDirectory);
        var runId = $"{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
        var startedAt = DateTime.Now;
        var historySaved = Save(() => artifacts.AppendHistory(Entry(runId, "Sysprep", "開始要求", "Sysprep の起動を要求しました。")));
        WindowsProcessResult process;
        var logSaved = true;
        SysprepDiagnostics? previous = null;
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

                var snapshot = SysprepLogReader.Read(paths.PantherDirectory, baseline, startedAt);
                if (snapshot != previous && (snapshot.Activity.Length > 0 || snapshot.Errors.Length > 0))
                {
                    logSaved &= SaveLogs(runId, snapshot);
                    previous = snapshot;
                }
            }

            process = await execution;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogWarning("Sysprep process could not be started or observed (0x{ErrorCode:X8}).", error.HResult);
            const string errorMessage = "Sysprep の起動または終了結果を確認できませんでした。";
            historySaved &= Save(() => artifacts.AppendHistory(Entry(runId, "Sysprep", "結果不明", errorMessage,
                $"0x{error.HResult:X8}")));
            return new(false, WithWarnings(errorMessage, logSaved && historySaved, false), "", $"0x{error.HResult:X8}", Started: false);
        }

        var diagnostics = SysprepLogReader.Read(paths.PantherDirectory, baseline, startedAt);
        if (previous is not null && diagnostics.ReadIncomplete)
        {
            diagnostics = diagnostics with
            {
                Activity = diagnostics.Activity.Length > 0 ? diagnostics.Activity : previous.Activity,
                Errors = diagnostics.Errors.Length > 0 ? diagnostics.Errors : previous.Errors,
                Package = diagnostics.Package ?? previous.Package,
                ErrorCode = diagnostics.ErrorCode ?? previous.ErrorCode
            };
        }

        logSaved &= SaveLogs(runId, diagnostics);
        var succeeded = process.ExitCode == 0;
        var package = succeeded ? null : diagnostics.Package;
        var code = succeeded ? null : diagnostics.ErrorCode ?? $"0x{process.ExitCode:X8}";
        var message = succeeded ? "Sysprep が完了しました。シャットダウン後は WinPE からバックアップしてください。"
            : package is not null ? "今回の Sysprep ログから Appx パッケージの不整合を検出しました。"
            : $"Sysprep がエラーで終了しました（終了コード: 0x{process.ExitCode:X8}）。";
        historySaved &= Save(() => artifacts.AppendHistory(Entry(runId, "Sysprep", succeeded ? "成功" : "失敗",
            message, code, package)));
        if (package is not null)
        {
            _lastFailure = new(runId, package, code);
        }

        var log = $"Sysprep 終了コード: 0x{process.ExitCode:X8}";
        if (diagnostics.Activity.Length > 0)
        {
            log += $"{Environment.NewLine}{Environment.NewLine}[{SysprepLogReader.ActivityFile}]{Environment.NewLine}{diagnostics.Activity}";
        }

        if (diagnostics.Errors.Length > 0)
        {
            log += $"{Environment.NewLine}{Environment.NewLine}[{SysprepLogReader.ErrorFile}]{Environment.NewLine}{diagnostics.Errors}";
        }

        return new(succeeded, WithWarnings(message, logSaved && historySaved, diagnostics.ReadIncomplete), log, code, package);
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
            return new(false, "今回の実行ログで特定した削除対象を確認できませんでした。");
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
            result = new(false, $"PowerShell の削除結果を確認できませんでした（0x{error.HResult:X8}）。");
        }

        var status = result.RemovalVerified ? (result.TargetFound ? "成功" : "対象なし") : "失敗";
        var saved = Save(() => artifacts.AppendHistory(Entry(run.Id, "Appx 修復", status,
            result.Message, run.ErrorCode, run.Package, AppxRepairService.Method)));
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
        string? code = null, AppxPackage? package = null, string? repair = null) =>
        new(id, DateTimeOffset.Now, Environment.OSVersion.Version.Build.ToString(System.Globalization.CultureInfo.InvariantCulture),
            operation, result, message, code, package?.Name, package?.FullName, repair);

    private static string WithWarnings(string message, bool saved, bool logIncomplete)
    {
        if (logIncomplete)
        {
            message += $"{Environment.NewLine}一部の Sysprep ログを安全に抽出できませんでした。";
        }

        return saved ? message : $"{message}{Environment.NewLine}アプリと同じドライブへのログ・履歴の保存に一部失敗しました。";
    }

    private sealed record FailedRun(string Id, AppxPackage Package, string? ErrorCode);
}

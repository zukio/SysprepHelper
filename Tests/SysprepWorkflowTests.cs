using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using SysprepHelper.Models;
using SysprepHelper.Services;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class SysprepWorkflowTests : IDisposable
{
    private const string Photos = "Microsoft.Windows.Photos_2025.11090.12001.0_x64__8wekyb3d8bbwe";
    private const string OlderPhotos = "Microsoft.Windows.Photos_2024.11090.12001.0_x64__8wekyb3d8bbwe";
    private const string AppxRepairMethod =
        "Remove-AppxPackage -AllUsers / Remove-AppxProvisionedPackage -Online（完全名一致）";
    private const string EnglishAppxRepairMethod =
        "Remove-AppxPackage -AllUsers / Remove-AppxProvisionedPackage -Online (exact full-name match)";
    private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory("SysprepHelper.Tests.");
    private readonly SysprepPaths _paths;

    public SysprepWorkflowTests()
    {
        _paths = new(_temporary.FullName, Path.Combine(_temporary.FullName, "Windows system files"));
        Directory.CreateDirectory(_paths.PantherDirectory);
    }

    [Fact]
    public async Task MissingAnswerFileDoesNotStartSysprep()
    {
        var runner = new StubRunner(_ => throw new InvalidOperationException());
        using var credentials = TestCredentials.Create();
        var result = await CreateWorkflow(runner).RunSysprepAsync(credentials);

        Assert.False(result.Started);
        Assert.Contains("unattend.template.xml", result.Message);
        Assert.Empty(runner.Requests);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task WorkflowSavesOnlyCurrentDiagnosticsAndRepairsConfirmedTargetBeforeRetry(int firstExitCode)
    {
        const string failedPackage = "Microsoft.OneDrive.Photos_26.212.1029.6_neutral__8wekyb3d8bbwe";
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        var activity = Path.Combine(_paths.PantherDirectory, SysprepLogReader.ActivityFile);
        var errors = Path.Combine(_paths.PantherDirectory, SysprepLogReader.ErrorFile);
        File.WriteAllText(activity, PackageLine(DateTime.Now.AddDays(-1), OlderPhotos));
        var runs = 0;
        var runner = new StubRunner(start =>
        {
            if (start.FileName == _paths.PowerShell)
            {
                Assert.Equal(failedPackage, start.Environment["SYSPREPHELPER_PACKAGE_FULL_NAME"]);
                return Task.FromResult(new WindowsProcessResult(0, "REGISTERED:REMOVED\nPROVISIONED:NOT_FOUND"));
            }

            Assert.Equal(Path.Combine(_paths.SysprepDirectory, "Sysprep.exe"), start.FileName);
            Assert.Equal(new[] { "/generalize", "/oobe", "/shutdown" }, start.ArgumentList.Take(3));
            Assert.StartsWith("/unattend:", start.ArgumentList[3], StringComparison.Ordinal);
            var answerPath = start.ArgumentList[3]["/unattend:".Length..];
            Assert.Equal(_paths.GeneratedAnswersDirectory, Path.GetDirectoryName(answerPath));
            var answer = XDocument.Load(answerPath);
            XNamespace ns = "urn:schemas-microsoft-com:unattend";
            Assert.Equal(TestCredentials.UserName, answer.Descendants(ns + "LocalAccount").Single().Element(ns + "Name")!.Value);
            Assert.Equal(TestCredentials.Password, answer.Descendants(ns + "Password").Single().Element(ns + "Value")!.Value);
            if (++runs == 1)
            {
                File.AppendAllText(activity, PackageLine(DateTime.Now, failedPackage));
                File.AppendAllText(errors,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, Error SYSPRP Failed to remove apps for the current user: 0x80073cf2\n"
                    + $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, Error [0x0f0070] SYSPRP RunDlls:An error occurred while running registry sysprep DLLs, halting sysprep execution. dwRet = 0x3cf2\n"
                    + $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, Error [0x0f00d8] SYSPRP WinMain:Hit failure while pre-validate sysprep generalize internal providers; hr = 0x80073cf2\n"
                    + $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, Error SYSPRP Password=TEST-CREDENTIAL\n");
                return Task.FromResult(new WindowsProcessResult(firstExitCode, ""));
            }

            File.AppendAllText(errors, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, Error SYSPRP SysprepSession::Validate: hr = 0x80004005\n");
            return Task.FromResult(new WindowsProcessResult(1, ""));
        });
        var workflow = CreateWorkflow(runner);

        var failed = await workflow.RunSysprepAsync(credentials);
        Assert.Empty(Directory.GetFiles(_paths.GeneratedAnswersDirectory, "*.xml"));
        Assert.False(failed.Succeeded);
        Assert.Equal(failedPackage, failed.Package?.FullName);
        Assert.Equal("Microsoft.OneDrive.Photos", failed.Package?.Name);
        Assert.Equal("0x80073cf2", failed.ErrorCode);
        Assert.Equal($"0x{firstExitCode:X8}", failed.ProcessExitCode);
        Assert.Contains($"Sysprep 終了コード: 0x{firstExitCode:X8}", failed.Log);
        Assert.Contains("Sysprep ログ内エラーコード: 0x80073cf2", failed.Log);
        Assert.DoesNotContain(OlderPhotos, failed.Log);
        Assert.DoesNotContain("TEST-CREDENTIAL", failed.Log);
        Assert.False((await workflow.RemovePackageAsync(new("Microsoft.Windows.Photos", OlderPhotos))).RemovalVerified);
        Assert.Single(runner.Requests);

        Assert.True((await workflow.RemovePackageAsync(failed.Package!)).RemovalVerified);
        var retried = await workflow.RunSysprepAsync(credentials);
        Assert.Empty(Directory.GetFiles(_paths.GeneratedAnswersDirectory, "*.xml"));
        Assert.Null(retried.Package);
        Assert.DoesNotContain(failedPackage, retried.Log);
        Assert.Equal("0x80004005", retried.ErrorCode);
        Assert.False((await workflow.RemovePackageAsync(failed.Package!)).RemovalVerified);
        Assert.Equal(3, runner.Requests.Count);

        var history = File.ReadAllText(Path.Combine(_temporary.FullName, "history.json"));
        using var json = JsonDocument.Parse(history);
        Assert.Equal(5, json.RootElement.GetArrayLength());
        var firstFailure = json.RootElement[1];
        Assert.Equal("失敗", firstFailure.GetProperty("Result").GetString());
        Assert.Equal($"0x{firstExitCode:X8}", firstFailure.GetProperty("ProcessExitCode").GetString());
        Assert.Equal("0x80073cf2", firstFailure.GetProperty("ErrorCode").GetString());
        Assert.Equal(failedPackage, firstFailure.GetProperty("PackageFullName").GetString());
        var runId = firstFailure.GetProperty("RunId").GetString()!;
        Assert.Equal(failed.Log, File.ReadAllText(Path.Combine(_temporary.FullName, "logs", runId, "execution.log")));
        Assert.Contains(failedPackage, history);
        Assert.DoesNotContain(OlderPhotos, history);
        Assert.DoesNotContain("TEST-CREDENTIAL", history);
        var logs = Directory.GetFiles(Path.Combine(_temporary.FullName, "logs"), "*.log", SearchOption.AllDirectories);
        Assert.Equal(6, logs.Length);
        Assert.All(logs, path => Assert.DoesNotContain("TEST-CREDENTIAL", File.ReadAllText(path)));
    }

    [Theory]
    [InlineData(0, "Error [0x0f00d8] SYSPRP WinMain:Hit failure while pre-validate sysprep generalize internal providers; hr = 0x80073cf2", false, "0x80073cf2")]
    [InlineData(0, "Error [0x0f0070] SYSPRP RunDlls:An error occurred while running registry sysprep DLLs, halting sysprep execution. dwRet = 0x3cf2", false, "0x3cf2")]
    [InlineData(0, "Error SYSPRP SysprepSession::Validate: hr = 0x80004005", false, "0x80004005")]
    [InlineData(0, "Error SYSPRP SysprepSession::Execute: hr = 0x00000000, HResult: 0xC0040001", false, "0xC0040001")]
    [InlineData(0, "Warning SYSPRP SysprepSession::Validate: hr = 0x80004005", true, null)]
    [InlineData(0, "Error SYSPRP BCD: BiUpdateEfiEntry failed c000000d", true, null)]
    [InlineData(0, "Warning SYSPRP WinMain:Hit failure while validating; hr = 0x80073cf2", true, null)]
    [InlineData(1, "Info SYSPRP SysprepSession::CreateSession: Begin", false, null)]
    public async Task WorkflowDistinguishesExplicitLogFailureFromOtherDiagnosticsAndProcessExit(
        int exitCode, string line, bool succeeded, string? errorCode)
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        var errors = Path.Combine(_paths.PantherDirectory, SysprepLogReader.ErrorFile);
        // An already present fatal error in Panther must not affect this run.
        File.WriteAllText(errors, PackageLine(DateTime.Now, OlderPhotos));
        var runner = new StubRunner(_ =>
        {
            File.AppendAllText(errors, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, {line}\n");
            return Task.FromResult(new WindowsProcessResult(exitCode, ""));
        });

        var result = await CreateWorkflow(runner).RunSysprepAsync(credentials);

        Assert.Equal(succeeded, result.Succeeded);
        Assert.Null(result.Package);
        Assert.Equal(errorCode, result.ErrorCode);
        Assert.Equal($"0x{exitCode:X8}", result.ProcessExitCode);
        Assert.DoesNotContain(OlderPhotos, result.Log);
        using var history = JsonDocument.Parse(File.ReadAllText(Path.Combine(_temporary.FullName, "history.json")));
        var entry = history.RootElement[1];
        Assert.Equal(succeeded ? "成功" : "失敗", entry.GetProperty("Result").GetString());
        var expectedMessage = succeeded ? "Sysprep が完了しました。シャットダウン後は WinPE からバックアップしてください。"
            : errorCode is not null ? "今回の Sysprep ログから実行失敗を検出しました。"
            : $"Sysprep がエラーで終了しました（終了コード: 0x{exitCode:X8}）。";
        Assert.Equal(expectedMessage, entry.GetProperty("Message").GetString());
        Assert.Equal(errorCode, entry.GetProperty("ErrorCode").GetString());
        Assert.Equal(result.ProcessExitCode, entry.GetProperty("ProcessExitCode").GetString());
    }

    [Theory]
    [InlineData("0x00000000")]
    [InlineData("0x00000001")]
    [InlineData("0x7fffffff")]
    public void SuccessfulHResultDoesNotIndicateExecutionFailure(string code)
    {
        var reader = new SysprepLogReader(_paths.PantherDirectory);
        var startedAt = DateTime.Now;
        File.WriteAllText(Path.Combine(_paths.PantherDirectory, SysprepLogReader.ErrorFile),
            $"{startedAt:yyyy-MM-dd HH:mm:ss}, Error SYSPRP SysprepSession::Validate: hr = {code}\n");

        Assert.False(reader.Read(startedAt).HasFailure);
    }

    [Fact]
    public async Task WorkflowKeepsActivityDiagnosticsWhenOnlyTheErrorLogRemainsReadable()
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        var activity = Path.Combine(_paths.PantherDirectory, SysprepLogReader.ActivityFile);
        var errors = Path.Combine(_paths.PantherDirectory, SysprepLogReader.ErrorFile);
        FileStream? lockedActivity = null;
        var runner = new StubRunner(async _ =>
        {
            File.WriteAllText(activity, PackageLine(DateTime.Now, Photos));
            await WaitForSavedLogAsync(SysprepLogReader.ActivityFile);

            lockedActivity = File.Open(activity, FileMode.Open, FileAccess.Read, FileShare.None);
            File.WriteAllText(errors,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, Error SYSPRP Failed to remove apps for the current user: 0x80073CF2\n");
            await WaitForSavedLogAsync(SysprepLogReader.ErrorFile);
            return new WindowsProcessResult(1, "");
        });

        SysprepResult failed;
        try
        {
            failed = await CreateWorkflow(runner).RunSysprepAsync(credentials);
        }
        finally
        {
            lockedActivity?.Dispose();
        }

        var logs = Path.Combine(_temporary.FullName, "logs");
        var savedActivity = Directory.GetFiles(logs, SysprepLogReader.ActivityFile, SearchOption.AllDirectories).Single();
        var savedErrors = Directory.GetFiles(logs, SysprepLogReader.ErrorFile, SearchOption.AllDirectories).Single();
        Assert.Equal(Photos, failed.Package?.FullName);
        Assert.Equal("0x80073CF2", failed.ErrorCode);
        Assert.Contains(Photos, failed.Log);
        Assert.Contains(Photos, File.ReadAllText(savedActivity));
        Assert.Contains("0x80073CF2", File.ReadAllText(savedErrors));
    }

    [Fact]
    public void RewrittenLogImportsOnlyNewTimestampedEntries()
    {
        var path = Path.Combine(_paths.PantherDirectory, SysprepLogReader.ActivityFile);
        var startedAt = new DateTime(2026, 12, 17, 10, 0, 0, 500);
        File.WriteAllText(path, PackageLine(startedAt.AddDays(-1), OlderPhotos));
        var reader = new SysprepLogReader(_paths.PantherDirectory);
        File.WriteAllText(path, PackageLine(startedAt, OlderPhotos) + PackageLine(startedAt.AddSeconds(1), Photos));

        var logs = reader.Read(startedAt);
        Assert.Equal(Photos, logs.Package?.FullName);
        Assert.DoesNotContain(OlderPhotos, logs.Activity);
    }

    [Fact]
    public void StartupCleanupOnlyDeletesGeneratedAnswersAndSkipsAnActiveLease()
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        var service = new UnattendFileService(_paths);
        var prepared = service.Prepare(credentials);
        try
        {
            Assert.True(File.Exists(prepared.Path));
            Assert.NotNull(service.CleanupStaleFiles());
            Assert.True(File.Exists(prepared.Path));
        }
        finally
        {
            prepared.Cleanup();
        }

        var stale = Path.Combine(_paths.GeneratedAnswersDirectory, $"unattend-{Guid.NewGuid():N}.xml");
        var unrelated = Path.Combine(_paths.GeneratedAnswersDirectory, "manual.xml");
        var legacy = Path.Combine(_temporary.FullName, "unattend.xml");
        File.WriteAllText(stale, "<unattend/>");
        File.WriteAllText(unrelated, "<manual/>");
        File.WriteAllText(legacy, "<legacy/>");

        Assert.Null(service.CleanupStaleFiles());
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(unrelated));
        Assert.True(File.Exists(legacy));
        Assert.True(File.Exists(_paths.AnswerTemplate));
    }

    [Fact]
    public async Task GeneratedAnswerIsRemovedAfterSysprepLaunchFails()
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        var runner = new StubRunner(_ => throw new System.ComponentModel.Win32Exception(2));

        var result = await CreateWorkflow(runner).RunSysprepAsync(credentials);

        Assert.False(result.Succeeded);
        Assert.Empty(Directory.GetFiles(_paths.GeneratedAnswersDirectory, "*.xml"));
        using var history = JsonDocument.Parse(File.ReadAllText(Path.Combine(_temporary.FullName, "history.json")));
        Assert.Equal("開始要求", history.RootElement[0].GetProperty("Result").GetString());
        Assert.Equal("結果不明", history.RootElement[1].GetProperty("Result").GetString());
        Assert.Equal("Sysprep の起動または終了結果を確認できませんでした。", history.RootElement[1].GetProperty("Message").GetString());
    }

    [Fact]
    public async Task LockedAnswerIsReportedForManualDeletionAndRecoveredOnStartup()
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        FileStream? inUse = null;
        var runner = new StubRunner(start =>
        {
            var path = start.ArgumentList[3]["/unattend:".Length..];
            inUse = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Task.FromResult(new WindowsProcessResult(1, ""));
        });
        try
        {
            var result = await CreateWorkflow(runner).RunSysprepAsync(credentials);
            Assert.Contains("手動で削除", result.Message);
            Assert.Single(Directory.GetFiles(_paths.GeneratedAnswersDirectory, "*.xml"));
        }
        finally
        {
            inUse?.Dispose();
        }

        Assert.Null(new UnattendFileService(_paths).CleanupStaleFiles());
        Assert.Empty(Directory.GetFiles(_paths.GeneratedAnswersDirectory, "*.xml"));
    }

    [Fact]
    public async Task HistoryFailureDoesNotPreventExecutionOrReplaceExistingHistory()
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        var path = Path.Combine(_temporary.FullName, "history.json");
        File.WriteAllText(path, "invalid history");
        var runner = new StubRunner(_ => Task.FromResult(new WindowsProcessResult(0, "")));

        var result = await CreateWorkflow(runner).RunSysprepAsync(credentials);

        Assert.True(result.Succeeded);
        Assert.Contains("保存に一部失敗", result.Message);
        Assert.Equal("invalid history", File.ReadAllText(path));
        Assert.Single(runner.Requests);
        Assert.Empty(Directory.GetFiles(_paths.GeneratedAnswersDirectory, "*.xml"));
    }

    [Fact]
    public async Task HistoryUsesRepairMethodReturnedByTheSelectedService()
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        const string repairMethod = "replacement repair method";
        var runner = new StubRunner(_ =>
        {
            File.WriteAllText(Path.Combine(_paths.PantherDirectory, SysprepLogReader.ActivityFile),
                PackageLine(DateTime.Now.AddSeconds(1), Photos));
            return Task.FromResult(new WindowsProcessResult(1, ""));
        });
        var workflow = new WindowsSysprepWorkflow(
            _paths, runner, new StubRepairService(repairMethod), new SysprepArtifactStore(_paths),
            new UnattendFileService(_paths), NullLogger<WindowsSysprepWorkflow>.Instance);

        var failed = await workflow.RunSysprepAsync(credentials);
        Assert.Equal(Photos, failed.Package?.FullName);
        Assert.True((await workflow.RemovePackageAsync(failed.Package!)).RemovalVerified);

        using var history = JsonDocument.Parse(File.ReadAllText(Path.Combine(_temporary.FullName, "history.json")));
        Assert.Equal(repairMethod, history.RootElement.EnumerateArray().Last().GetProperty("RepairMethod").GetString());
        Assert.Equal("削除を確認しました。", history.RootElement.EnumerateArray().Last().GetProperty("Message").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PowerShellProcessFailureStillSavesRepairMethodToHistory(bool waitFailure)
    {
        CopyTemplate();
        using var credentials = TestCredentials.Create();
        var runner = new StubRunner(start =>
        {
            if (start.FileName == _paths.PowerShell)
            {
                if (waitFailure)
                {
                    throw new IOException("Synthetic process wait failure.");
                }

                throw new System.ComponentModel.Win32Exception(2);
            }

            File.WriteAllText(Path.Combine(_paths.PantherDirectory, SysprepLogReader.ActivityFile),
                PackageLine(DateTime.Now.AddSeconds(1), Photos));
            return Task.FromResult(new WindowsProcessResult(1, ""));
        });
        var workflow = CreateWorkflow(runner);

        var failed = await workflow.RunSysprepAsync(credentials);
        var repair = await workflow.RemovePackageAsync(failed.Package!);
        Assert.False(repair.RemovalVerified);
        Assert.Equal(AppxRepairMethod, repair.RepairMethod);

        using var history = JsonDocument.Parse(File.ReadAllText(Path.Combine(_temporary.FullName, "history.json")));
        Assert.Equal(AppxRepairMethod, history.RootElement.EnumerateArray().Last().GetProperty("RepairMethod").GetString());
        Assert.StartsWith("PowerShell の削除結果を確認できませんでした（0x",
            history.RootElement.EnumerateArray().Last().GetProperty("Message").GetString());
    }

    [Theory]
    [InlineData("ja-JP", 0, "REMOVED", "NOT_FOUND", "成功", "削除済み", "対象なし")]
    [InlineData("en-US", 0, "REMOVED", "NOT_FOUND", "Succeeded", "Removed", "No matching target")]
    [InlineData("ja-JP", 0, "NOT_FOUND", "NOT_FOUND", "対象なし", "対象なし", "対象なし")]
    [InlineData("en-US", 0, "NOT_FOUND", "NOT_FOUND", "Not found", "No matching target", "No matching target")]
    [InlineData("ja-JP", 1, "REMOVE_FAILED:80004005", "REMOVED", "失敗", "操作に失敗しました（0x80004005）", "解除済み")]
    [InlineData("en-US", 1, "REMOVE_FAILED:80004005", "REMOVED", "Failed", "Operation failed (0x80004005)", "Deprovisioned")]
    [InlineData("zh-CN", 0, "REMOVED", "NOT_FOUND", "Succeeded", "Removed", "No matching target")]
    [InlineData("ko-KR", 0, "REMOVED", "NOT_FOUND", "Succeeded", "Removed", "No matching target")]
    public async Task HistoryUsesDisplayLanguageAndPreservesExistingEntries(
        string language, int exitCode, string registration, string provisioning, string status,
        string registrationReport, string provisioningReport)
    {
        var previousCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        try
        {
            CopyTemplate();
            using var credentials = TestCredentials.Create();
            var historyPath = Path.Combine(_temporary.FullName, "history.json");
            const string legacy = """[{"Operation":"Appx 修復","Result":"成功","Message":"以前の履歴"}]""";
            File.WriteAllText(historyPath, legacy);
            var runner = new StubRunner(start =>
            {
                if (start.FileName == _paths.PowerShell)
                    return Task.FromResult(new WindowsProcessResult(exitCode, $"REGISTERED:{registration}\nPROVISIONED:{provisioning}"));

                File.WriteAllText(Path.Combine(_paths.PantherDirectory, SysprepLogReader.ActivityFile),
                    PackageLine(DateTime.Now.AddSeconds(1), Photos));
                return Task.FromResult(new WindowsProcessResult(1, ""));
            });

            var workflow = CreateWorkflow(runner);
            var failed = await workflow.RunSysprepAsync(credentials);
            Assert.Equal(Photos, failed.Package?.FullName);
            var repair = await workflow.RemovePackageAsync(failed.Package!);

            using var history = JsonDocument.Parse(File.ReadAllText(historyPath));
            using var oldHistory = JsonDocument.Parse(legacy);
            Assert.Equal(4, history.RootElement.GetArrayLength());
            Assert.True(JsonElement.DeepEquals(oldHistory.RootElement[0], history.RootElement[0]));
            var japanese = language == "ja-JP";
            var requested = history.RootElement[1];
            Assert.Equal("Sysprep", requested.GetProperty("Operation").GetString());
            Assert.Equal(japanese ? "開始要求" : "Requested", requested.GetProperty("Result").GetString());
            Assert.Equal(japanese ? "Sysprep の起動を要求しました。" : "Sysprep start was requested.", requested.GetProperty("Message").GetString());
            var failure = history.RootElement[2];
            Assert.Equal("Sysprep", failure.GetProperty("Operation").GetString());
            Assert.Equal(japanese ? "失敗" : "Failed", failure.GetProperty("Result").GetString());
            Assert.Equal(japanese ? "今回の Sysprep ログから Appx パッケージの不整合を検出しました。"
                : "An Appx package inconsistency was detected in this run's Sysprep logs.", failure.GetProperty("Message").GetString());
            var removal = history.RootElement[3];
            Assert.Equal(japanese ? "Appx 修復" : "Appx repair", removal.GetProperty("Operation").GetString());
            Assert.Equal(status, removal.GetProperty("Result").GetString());
            Assert.Equal(japanese ? AppxRepairMethod : EnglishAppxRepairMethod, removal.GetProperty("RepairMethod").GetString());
            var expectedReport = japanese
                ? $"全ユーザーの登録: {registrationReport}{Environment.NewLine}プロビジョニング: {provisioningReport}"
                : $"All user registrations: {registrationReport}{Environment.NewLine}Provisioning: {provisioningReport}";
            Assert.Equal(expectedReport, removal.GetProperty("Message").GetString());
            Assert.Equal(failure.GetProperty("Message").GetString(), failed.Message);
            Assert.Equal(expectedReport, repair.Message);
            Assert.Equal(2, runner.Requests.Count);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("remove", "remove", true, true, "削除済み", "解除済み")]
    [InlineData("remove", "remain", false, true, "削除済み", "対象が残っています")]
    [InlineData("fail", "remove", false, true, "操作に失敗しました", "解除済み")]
    [InlineData("absent", "absent", true, false, "対象なし", "対象なし")]
    public async Task PowerShellRepairReportsBothExactMatches(
        string registeredMode, string provisionedMode, bool verified, bool targetFound,
        string registeredReport, string provisionedReport)
    {
        var runner = new StubRunner(start =>
        {
            var script = Encoding.Unicode.GetString(Convert.FromBase64String(start.ArgumentList[^1]));
            // These functions override all Appx/DISM commands for this process only.
            var simulation = $$"""
                $target = $env:SYSPREPHELPER_PACKAGE_FULL_NAME
                $other = '{{OlderPhotos}}'
                $script:registered = @([pscustomobject]@{ PackageFullName = $other })
                $script:provisioned = @([pscustomobject]@{ PackageName = $other })
                if ('{{registeredMode}}' -ne 'absent') { $script:registered += [pscustomobject]@{ PackageFullName = $target } }
                if ('{{provisionedMode}}' -ne 'absent') { $script:provisioned += [pscustomobject]@{ PackageName = $target } }
                function Get-AppxPackage([switch]$AllUsers, $PackageTypeFilter) {
                    if (!$AllUsers) { throw 'AllUsers missing' }
                    $script:registered
                }
                function Get-AppxProvisionedPackage([switch]$Online) {
                    if (!$Online) { throw 'Online missing' }
                    $script:provisioned
                }
                function Remove-AppxPackage([string]$Package, [switch]$AllUsers, [switch]$Confirm) {
                    if (!$AllUsers -or $Package -cne $target) { throw 'Wrong registered package' }
                    if ('{{registeredMode}}' -eq 'fail') { throw 'Synthetic removal failure' }
                    $script:registered = @($script:registered | Where-Object PackageFullName -CNE $Package)
                }
                function Remove-AppxProvisionedPackage([string]$PackageName, [switch]$Online) {
                    if (!$Online -or $PackageName -cne $target) { throw 'Wrong provisioned package' }
                    if ('{{provisionedMode}}' -ne 'remain') {
                        $script:provisioned = @($script:provisioned | Where-Object PackageName -CNE $PackageName)
                    }
                }
                """;
            start.ArgumentList[^1] = Convert.ToBase64String(Encoding.Unicode.GetBytes(simulation + Environment.NewLine + script));
            return new WindowsProcessRunner().RunAsync(start);
        });
        var repair = new AppxRepairService(_paths with { SystemDirectory = Environment.SystemDirectory }, runner,
            NullLogger<AppxRepairService>.Instance);

        var result = await repair.RemoveAsync(new("Microsoft.Windows.Photos", Photos));

        Assert.Equal(verified, result.RemovalVerified);
        Assert.Equal(targetFound, result.TargetFound);
        Assert.Equal(AppxRepairMethod, result.RepairMethod);
        Assert.Contains($"全ユーザーの登録: {registeredReport}", result.Message);
        Assert.Contains($"プロビジョニング: {provisionedReport}", result.Message);
    }

    private void CopyTemplate() => File.Copy(Path.Combine(AppContext.BaseDirectory, "unattend.template.xml"), _paths.AnswerTemplate);

    private async Task WaitForSavedLogAsync(string fileName)
    {
        var logs = Path.Combine(_temporary.FullName, "logs");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!Directory.EnumerateFiles(logs, fileName, SearchOption.AllDirectories).Any(path => new FileInfo(path).Length > 0))
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    private WindowsSysprepWorkflow CreateWorkflow(IWindowsProcessRunner runner) =>
        new(_paths, runner, new AppxRepairService(_paths, runner, NullLogger<AppxRepairService>.Instance),
            new SysprepArtifactStore(_paths),
            new UnattendFileService(_paths), NullLogger<WindowsSysprepWorkflow>.Instance);

    private static string PackageLine(DateTime timestamp, string package) =>
        $"{timestamp:yyyy-MM-dd HH:mm:ss}, Error SYSPRP Package {package} was installed for a user, but not provisioned for all users.\n";

    public void Dispose() => _temporary.Delete(recursive: true);

    private sealed class StubRunner(Func<ProcessStartInfo, Task<WindowsProcessResult>> run) : IWindowsProcessRunner
    {
        public List<ProcessStartInfo> Requests { get; } = [];

        public Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken = default)
        {
            Requests.Add(startInfo);
            return run(startInfo);
        }
    }

    private sealed class StubRepairService(string repairMethod) : IAppxRepairService
    {
        public Task<RepairResult> RemoveAsync(AppxPackage package) =>
            Task.FromResult(new RepairResult(true, "削除を確認しました。", RepairMethod: repairMethod));
    }
}

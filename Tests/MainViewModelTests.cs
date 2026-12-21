using Microsoft.Extensions.Logging.Abstractions;
using SysprepHelper.Models;
using SysprepHelper.Services;
using SysprepHelper.ViewModels;
using Xunit;

namespace SysprepHelper.Tests;

public sealed partial class MainViewModelTests
{
    private static readonly AppxPackage Sample = new("Sample", "Sample_1.0.0.0_x64__sample");

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task UnidentifiedPackageBlocksOnlyRemovalAndClearsPreviousTarget(string? fullName)
    {
        var workflow = new FakeWorkflow();
        var vm = await CreateReadyViewModelAsync(workflow);
        await vm.RunCommand.ExecuteAsync(null);
        vm.ReviewRemovalCommand.Execute(null);
        Assert.True(vm.IsConfirmingRemoval);
        Assert.True(vm.RunCommand.CanExecute(null));

        workflow.Run = () => Task.FromResult(Failure(fullName is null ? null : new AppxPackage(Sample.Name, fullName)));
        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(WorkflowOutcome.SysprepFailed, vm.Outcome);
        Assert.Contains("原因パッケージを特定できませんでした", vm.ResultMessage);
        Assert.True(vm.HasLog);
        Assert.True(vm.RunCommand.CanExecute(null));
        Assert.True(vm.RecheckCommand.CanExecute(null));
        Assert.True(vm.OpenUpdateSettingsCommand.CanExecute(null));
        Assert.False(vm.CanReviewRemoval);
        Assert.False(vm.IsConfirmingRemoval);
        Assert.False(vm.ConfirmRemovalCommand.CanExecute(null));
        await vm.ConfirmRemovalCommand.ExecuteAsync(null);
        Assert.Empty(workflow.RemovedPackages);

        await SucceedOnRetryAsync(vm, workflow);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepairFailureReportsReasonAndAllowsRetryInTheSameSession(bool throws)
    {
        var workflow = new FakeWorkflow
        {
            Repair = throws
                ? () => Task.FromException<RepairResult>(new InvalidOperationException())
                : () => Task.FromResult(new RepairResult(false, "削除を確認できませんでした。"))
        };
        var vm = await CreateReadyViewModelAsync(workflow);
        await vm.RunCommand.ExecuteAsync(null);
        vm.ReviewRemovalCommand.Execute(null);
        await vm.ConfirmRemovalCommand.ExecuteAsync(null);

        Assert.Equal(WorkflowOutcome.RepairFailed, vm.Outcome);
        Assert.Contains("確認できませんでした", vm.ResultMessage);
        Assert.Same(Sample, Assert.Single(workflow.RemovedPackages));
        Assert.True(vm.CanReviewRemoval);
        Assert.True(vm.HasLog);

        await SucceedOnRetryAsync(vm, workflow);
    }

    [Fact]
    public async Task RepeatedCauseIsReportedButCanBeReviewedAndRetried()
    {
        var workflow = new FakeWorkflow();
        var vm = await CreateReadyViewModelAsync(workflow);
        await vm.RunCommand.ExecuteAsync(null);
        vm.ReviewRemovalCommand.Execute(null);
        await vm.ConfirmRemovalCommand.ExecuteAsync(null);
        Assert.Equal(WorkflowOutcome.PackageRemoved, vm.Outcome);
        Assert.False(vm.CanReviewRemoval);
        Assert.True(vm.RunCommand.CanExecute(null));

        var currentPackage = new AppxPackage(Sample.Name, Sample.FullName.ToUpperInvariant());
        workflow.Run = () => Task.FromResult(Failure(currentPackage));
        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(WorkflowOutcome.SysprepFailed, vm.Outcome);
        Assert.Contains("同じ問題が再発しました", vm.ResultMessage);
        Assert.Same(currentPackage, vm.RemovalTarget);
        Assert.True(vm.ReviewRemovalCommand.CanExecute(null));
        Assert.Single(workflow.RemovedPackages);

        await SucceedOnRetryAsync(vm, workflow);
    }

    [Fact]
    public async Task LatestReadinessAndBackupControlRetryAfterAnExecutionError()
    {
        var workflow = new FakeWorkflow
        {
            Run = () => Task.FromException<SysprepResult>(new InvalidOperationException())
        };
        var vm = await CreateReadyViewModelAsync(workflow);
        await vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(WorkflowOutcome.SysprepFailed, vm.Outcome);
        Assert.Contains("実行結果を取得できませんでした", vm.ResultMessage);
        Assert.True(vm.RunCommand.CanExecute(null));

        workflow.Network = CheckState.Unknown;
        await vm.RecheckCommand.ExecuteAsync(null);
        Assert.False(vm.RunCommand.CanExecute(null));
        workflow.Network = CheckState.Confirmed;
        await vm.RecheckCommand.ExecuteAsync(null);
        Assert.True(vm.RunCommand.CanExecute(null));

        vm.BackupConfirmed = false;
        Assert.False(vm.RunCommand.CanExecute(null));
        vm.BackupConfirmed = true;
        Assert.Equal(WorkflowOutcome.SysprepFailed, vm.Outcome);
        await SucceedOnRetryAsync(vm, workflow);
        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task ActiveExecutionAndRepairBlockConcurrentOperations()
    {
        var pendingRun = new TaskCompletionSource<SysprepResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pendingRepair = new TaskCompletionSource<RepairResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var workflow = new FakeWorkflow { Run = () => pendingRun.Task, Repair = () => pendingRepair.Task };
        var vm = await CreateReadyViewModelAsync(workflow);

        var running = vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(WorkflowOperation.RunningSysprep, vm.Operation);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.False(vm.RecheckCommand.CanExecute(null));
        await vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(1, workflow.RunCount);
        pendingRun.SetResult(Failure(Sample));
        await running;
        Assert.True(vm.RunCommand.CanExecute(null));

        vm.ReviewRemovalCommand.Execute(null);
        var repairing = vm.ConfirmRemovalCommand.ExecuteAsync(null);
        Assert.Equal(WorkflowOperation.RemovingPackage, vm.Operation);
        Assert.False(vm.RunCommand.CanExecute(null));
        await vm.ConfirmRemovalCommand.ExecuteAsync(null);
        Assert.Single(workflow.RemovedPackages);
        pendingRepair.SetResult(new RepairResult(true, "削除を確認しました。"));
        await repairing;
        Assert.Equal(WorkflowOperation.Idle, vm.Operation);
        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task ChecklistRowsFollowPreparationOrder()
    {
        var vm = await CreateReadyViewModelAsync(new FakeWorkflow());

        Assert.Equal(new[]
        {
            "BitLocker・デバイスの暗号化を解除する",
            "Store アプリの自動更新を無効化する",
            "Windows Update を完了する",
            "インターネットから切断する",
            "EFS 暗号化ファイルの確認",
            "ゴミ箱を確認する"
        }, vm.CheckRows.Select(row => row.Title));
    }

    [Fact]
    public async Task StoreActionsRereadPolicyAndSwitchTheAvailableButton()
    {
        var workflow = new FakeWorkflow { Store = CheckState.NeedsAction };
        var vm = await CreateReadyViewModelAsync(workflow);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal("無効化", vm.CheckRows[1].ActionLabel);
        Assert.False(vm.CheckRows[1].IsSatisfied);
        Assert.Same(vm.DisableStoreUpdatesCommand, vm.CheckRows[1].Action);
        Assert.False(vm.ClearStoreUpdatePolicyCommand.CanExecute(null));

        await vm.DisableStoreUpdatesCommand.ExecuteAsync(null);

        Assert.Equal(CheckState.Confirmed, vm.Readiness.Store.State);
        Assert.True(vm.CheckRows[1].IsSatisfied);
        Assert.Equal(2, workflow.ReadinessCount);
        Assert.Equal("設定解除", vm.CheckRows[1].ActionLabel);
        Assert.Same(vm.ClearStoreUpdatePolicyCommand, vm.CheckRows[1].Action);
        Assert.False(vm.DisableStoreUpdatesCommand.CanExecute(null));
        Assert.True(vm.RunCommand.CanExecute(null));

        await vm.ClearStoreUpdatePolicyCommand.ExecuteAsync(null);

        Assert.Equal(CheckState.NeedsAction, vm.Readiness.Store.State);
        Assert.Equal(3, workflow.ReadinessCount);
        Assert.Equal("無効化", vm.CheckRows[1].ActionLabel);
        Assert.False(vm.CheckRows[1].IsSatisfied);
        Assert.True(vm.DisableStoreUpdatesCommand.CanExecute(null));
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal(CheckState.Confirmed, vm.Readiness.WindowsUpdate.State);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.Network.State);
    }

    [Fact]
    public async Task UnknownStorePolicyDoesNotOfferEitherChange()
    {
        var vm = await CreateReadyViewModelAsync(new FakeWorkflow { Store = CheckState.Unknown });

        Assert.Null(vm.CheckRows[1].ActionLabel);
        Assert.Null(vm.CheckRows[1].Action);
        Assert.False(vm.CheckRows[1].IsSatisfied);
        Assert.False(vm.DisableStoreUpdatesCommand.CanExecute(null));
        Assert.False(vm.ClearStoreUpdatePolicyCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(nameof(CheckState.Confirmed))]
    [InlineData(nameof(CheckState.Notice))]
    [InlineData(nameof(CheckState.Unknown))]
    public async Task RecycleBinStateNeverGatesSysprep(string state)
    {
        var binState = Enum.Parse<CheckState>(state);
        var workflow = new FakeWorkflow { RecycleBin = new(binState) };
        var vm = await CreateReadyViewModelAsync(workflow);
        var row = Assert.Single(vm.CheckRows, item => item.Title == "ゴミ箱を確認する");
        Assert.False(row.IsRequired);

        Assert.Equal(binState, row.Result.State);
        Assert.Equal(binState == CheckState.Confirmed, row.IsSatisfied);
        Assert.Equal(binState == CheckState.Notice ? "ゴミ箱を空にする" : null, row.ActionLabel);
        Assert.Equal(binState == CheckState.Notice, vm.EmptyRecycleBinCommand.CanExecute(null));
        Assert.True(vm.RunCommand.CanExecute(null));

        await vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(1, workflow.RunCount);
        Assert.Equal(0, workflow.EmptyRecycleBinCount);
        Assert.Equal(binState, vm.Readiness.RecycleBin.State);
    }

    [Theory]
    [InlineData(nameof(CheckState.Confirmed), true)]
    [InlineData(nameof(CheckState.NeedsAction), false)]
    [InlineData(nameof(CheckState.Unknown), false)]
    public async Task BitLockerIsARequiredCheck(string state, bool canRun)
    {
        var workflow = new FakeWorkflow { BitLocker = new(Enum.Parse<CheckState>(state)) };
        var vm = await CreateReadyViewModelAsync(workflow);
        var row = Assert.Single(vm.CheckRows, item => item.Title == "BitLocker・デバイスの暗号化を解除する");

        Assert.True(row.IsRequired);
        Assert.Equal(canRun, row.IsSatisfied);
        Assert.Equal(canRun, vm.RunCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BitLockerIsRecheckedBeforeAndAfterCredentialConfirmation(bool changesDuringConfirmation)
    {
        var workflow = new FakeWorkflow();
        var confirmations = 0;
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, () =>
        {
            confirmations++;
            if (changesDuringConfirmation)
            {
                workflow.BitLocker = new(CheckState.NeedsAction);
            }

            return TestCredentials.Create();
        }) { BackupConfirmed = true };
        await vm.RecheckCommand.ExecuteAsync(null);
        if (!changesDuringConfirmation)
        {
            workflow.BitLocker = new(CheckState.NeedsAction);
        }

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(changesDuringConfirmation ? 1 : 0, confirmations);
        Assert.Equal(changesDuringConfirmation ? 2 : 1, workflow.RequiredReadinessCount);
        Assert.Equal(0, workflow.RunCount);
        Assert.Equal(CheckState.NeedsAction, vm.Readiness.BitLocker.State);
        Assert.False(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task BitLockerDisableRequiresExplicitConfirmationAndPollsUntilDecrypted()
    {
        var workflow = new FakeWorkflow { BitLocker = BitLockerService.Evaluate("FullyEncrypted", 100) };
        var confirmation = false;
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, TestCredentials.Create,
            () => confirmation) { BackupConfirmed = true };
        await vm.RecheckCommand.ExecuteAsync(null);
        Assert.True(vm.DisableBitLockerCommand.CanExecute(null));

        await vm.DisableBitLockerCommand.ExecuteAsync(null);
        Assert.Equal(0, workflow.DisableBitLockerCount);

        confirmation = true;
        workflow.ReadBitLocker = () => workflow.BitLockerReadCount == 1
            ? workflow.BitLocker : BitLockerService.Evaluate("FullyDecrypted", 0);
        await vm.DisableBitLockerCommand.ExecuteAsync(null);
        Assert.Equal(1, workflow.DisableBitLockerCount);
        Assert.Equal(30, vm.Readiness.BitLocker.Progress);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.False(vm.DisableBitLockerCommand.CanExecute(null));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (vm.Readiness.BitLocker.State != CheckState.Confirmed)
        {
            await Task.Delay(30, timeout.Token);
        }

        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task EfsIsNeverSearchedAutomaticallyAndUnsearchedStateAllowsSysprep()
    {
        var workflow = new FakeWorkflow { Efs = new(CheckState.NeedsAction, "EFS test") };
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, TestCredentials.Create)
        { BackupConfirmed = true };
        await vm.InitializeAsync(() => Task.FromResult<string?>(null));
        var row = Assert.Single(vm.CheckRows, item => item.Title == "EFS 暗号化ファイルの確認");
        Assert.False(row.IsRequired);
        Assert.False(row.IsSatisfied);
        Assert.Equal(CheckState.NotChecked, row.Result.State);
        Assert.Contains("未検索", row.Result.Detail);
        Assert.Equal("検索", row.ActionLabel);
        Assert.Same(vm.SearchEfsCommand, row.Action);
        Assert.True(vm.SearchEfsCommand.CanExecute(null));

        await vm.RecheckCommand.ExecuteAsync(null);
        await vm.OpenNetworkSettingsCommand.ExecuteAsync(null);
        Assert.Equal(0, workflow.EfsReadCount);
        Assert.True(vm.RunCommand.CanExecute(null));

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(1, workflow.RunCount);
        Assert.Equal(2, workflow.RequiredReadinessCount);
        Assert.Equal(0, workflow.EfsReadCount);
        Assert.Equal(CheckState.NotChecked, vm.Readiness.Efs.State);
    }

    [Theory]
    [InlineData(nameof(CheckState.Confirmed), true)]
    [InlineData(nameof(CheckState.Unknown), true)]
    [InlineData(nameof(CheckState.NeedsAction), false)]
    public async Task ManualEfsSearchOnlyBlocksSysprepWhenEncryptedFilesAreDetected(string state, bool canRun)
    {
        var workflow = new FakeWorkflow { Efs = new(Enum.Parse<CheckState>(state), "EFS test") };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.SearchEfsCommand.ExecuteAsync(null);
        var result = vm.Readiness.Efs;
        Assert.Equal(state, result.State.ToString());
        Assert.Equal(canRun, vm.RunCommand.CanExecute(null));
        Assert.Equal(state == nameof(CheckState.Confirmed), Assert.Single(vm.CheckRows, row => row.Action == vm.SearchEfsCommand).IsSatisfied);

        await vm.RecheckCommand.ExecuteAsync(null);
        await vm.OpenNetworkSettingsCommand.ExecuteAsync(null);
        await vm.RunCommand.ExecuteAsync(null);
        Assert.Same(result, vm.Readiness.Efs);
        Assert.Equal(1, workflow.EfsReadCount);
        Assert.Equal(canRun ? 1 : 0, workflow.RunCount);
        Assert.Equal(canRun, vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task FailedRescanDoesNotClearPreviousDetectionButSuccessfulRescanDoes()
    {
        var workflow = new FakeWorkflow { Efs = new(CheckState.NeedsAction, @"D:\Encrypted.txt") };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.SearchEfsCommand.ExecuteAsync(null);
        Assert.False(vm.RunCommand.CanExecute(null));
        workflow.Efs = new(CheckState.Unknown, "検索失敗");
        await vm.SearchEfsCommand.ExecuteAsync(null);
        Assert.Equal(CheckState.Unknown, vm.Readiness.Efs.State);
        Assert.Contains(@"D:\Encrypted.txt", vm.Readiness.Efs.Detail);
        Assert.False(vm.RunCommand.CanExecute(null));
        await vm.RecheckCommand.ExecuteAsync(null);
        Assert.False(vm.RunCommand.CanExecute(null));

        workflow.Efs = new(CheckState.Confirmed);
        await vm.SearchEfsCommand.ExecuteAsync(null);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.Efs.State);
        Assert.True(vm.RunCommand.CanExecute(null));
        Assert.Equal(3, workflow.EfsReadCount);
    }

    [Fact]
    public async Task OtherPreparationsRemainAvailableWhileEfsSearchIsStillRunning()
    {
        var pending = new TaskCompletionSource<CheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var workflow = new FakeWorkflow
        {
            ReadEfs = _ => pending.Task,
            Store = CheckState.NeedsAction,
            BitLocker = BitLockerService.Evaluate("FullyEncrypted", 100),
            RecycleBin = RecycleBinService.Evaluate(2)
        };
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, TestCredentials.Create, () => true)
        { BackupConfirmed = true };

        await vm.RecheckCommand.ExecuteAsync(null);
        var checking = vm.SearchEfsCommand.ExecuteAsync(null);
        Assert.False(checking.IsCompleted);
        Assert.Equal(CheckState.NeedsAction, vm.Readiness.BitLocker.State);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.WindowsUpdate.State);
        Assert.Contains("検索しています", vm.Readiness.Efs.Detail);
        Assert.True(vm.CanEditReadiness);
        Assert.True(vm.DisableStoreUpdatesCommand.CanExecute(null));
        Assert.True(vm.DisableBitLockerCommand.CanExecute(null));
        Assert.True(vm.EmptyRecycleBinCommand.CanExecute(null));
        Assert.True(vm.OpenUpdateSettingsCommand.CanExecute(null));
        Assert.True(vm.OpenNetworkSettingsCommand.CanExecute(null));
        Assert.True(vm.RecheckCommand.CanExecute(null));
        Assert.False(vm.SearchEfsCommand.CanExecute(null));
        Assert.True(vm.CancelEfsSearchCommand.CanExecute(null));
        var efsRow = Assert.Single(vm.CheckRows, row => row.Title == "EFS 暗号化ファイルの確認");
        Assert.Equal("中断", efsRow.ActionLabel);
        Assert.Same(vm.CancelEfsSearchCommand, efsRow.Action);
        await vm.SearchEfsCommand.ExecuteAsync(null);
        Assert.False(vm.RunCommand.CanExecute(null));

        await vm.DisableStoreUpdatesCommand.ExecuteAsync(null);
        await vm.OpenUpdateSettingsCommand.ExecuteAsync(null);
        await vm.OpenNetworkSettingsCommand.ExecuteAsync(null);
        await vm.EmptyRecycleBinCommand.ExecuteAsync(null);
        await vm.DisableBitLockerCommand.ExecuteAsync(null);
        Assert.Equal(1, workflow.DisableBitLockerCount);
        Assert.Equal(30, vm.Readiness.BitLocker.Progress);
        Assert.False(vm.DisableBitLockerCommand.CanExecute(null));
        workflow.BitLocker = BitLockerService.Evaluate("FullyDecrypted", 0);
        await vm.RecheckCommand.ExecuteAsync(null);
        Assert.Equal(1, workflow.EfsReadCount);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.Store.State);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.BitLocker.State);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.RecycleBin.State);
        Assert.Contains("検索しています", vm.Readiness.Efs.Detail);
        Assert.False(vm.RunCommand.CanExecute(null));
        await vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(0, workflow.RunCount);

        pending.SetResult(new(CheckState.Confirmed));
        await checking;
        Assert.True(vm.RunCommand.CanExecute(null));
        Assert.False(vm.CancelEfsSearchCommand.CanExecute(null));
    }

    [Fact]
    public async Task CancelingEfsKeepsOtherPreparationsAvailableWhileWaitingForProcessCleanup()
    {
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var workflow = new FakeWorkflow
        {
            ReadEfs = async token =>
            {
                using var registration = token.Register(() => canceled.TrySetResult());
                await cleanup.Task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return new CheckResult(CheckState.Confirmed);
            }
        };
        var vm = await CreateReadyViewModelAsync(workflow);
        var checking = vm.SearchEfsCommand.ExecuteAsync(null);

        vm.CancelEfsSearchCommand.Execute(null);
        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(vm.IsSearchingEfs);
        Assert.False(vm.CancelEfsSearchCommand.CanExecute(null));
        Assert.False(vm.SearchEfsCommand.CanExecute(null));
        Assert.Contains("中断しています", vm.Readiness.Efs.Detail);
        Assert.True(vm.RecheckCommand.CanExecute(null));
        Assert.True(vm.OpenNetworkSettingsCommand.CanExecute(null));
        await vm.RecheckCommand.ExecuteAsync(null);
        await vm.OpenNetworkSettingsCommand.ExecuteAsync(null);
        Assert.False(vm.RunCommand.CanExecute(null));

        cleanup.SetResult();
        await checking.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(CheckState.Unknown, vm.Readiness.Efs.State);
        Assert.Contains("中断しました", vm.Readiness.Efs.Detail);
        Assert.True(vm.SearchEfsCommand.CanExecute(null));
        Assert.True(vm.RunCommand.CanExecute(null));
        Assert.False(vm.IsSearchingEfs);
    }

    [Fact]
    public async Task ShutdownCancelsAndWaitsForEfsProcessCleanup()
    {
        var cleanedUp = false;
        var workflow = new FakeWorkflow
        {
            ReadEfs = async token =>
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    cleanedUp = true;
                    return new CheckResult(CheckState.Unknown, "中断しました。");
                }

                throw new InvalidOperationException();
            }
        };
        var vm = await CreateReadyViewModelAsync(workflow);
        var checking = vm.SearchEfsCommand.ExecuteAsync(null);

        vm.StopEfsSearch();
        Assert.True(cleanedUp);
        await checking.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(CheckState.Unknown, vm.Readiness.Efs.State);
        Assert.False(vm.IsSearchingEfs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EfsCompletionDuringAnotherRefreshPreservesItsResultAndOperation(bool fails)
    {
        var pendingEfs = new TaskCompletionSource<CheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pendingReadiness = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var workflow = new FakeWorkflow { ReadEfs = _ => pendingEfs.Task };
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, TestCredentials.Create)
        { BackupConfirmed = true };

        await vm.RecheckCommand.ExecuteAsync(null);
        var checking = vm.SearchEfsCommand.ExecuteAsync(null);
        workflow.ReadReadiness = async snapshot =>
        {
            await pendingReadiness.Task;
            return snapshot;
        };
        var settings = vm.OpenNetworkSettingsCommand.ExecuteAsync(null);
        Assert.Equal(WorkflowOperation.CheckingReadiness, vm.Operation);

        if (fails)
        {
            pendingEfs.SetException(new OperationCanceledException());
        }
        else
        {
            pendingEfs.SetResult(new(CheckState.NeedsAction, "EFS test"));
        }

        await checking;
        var efsResult = vm.Readiness.Efs;
        Assert.Equal(fails ? CheckState.Unknown : CheckState.NeedsAction, efsResult.State);
        Assert.False(vm.IsSearchingEfs);
        Assert.Equal(WorkflowOperation.CheckingReadiness, vm.Operation);
        Assert.False(vm.RunCommand.CanExecute(null));

        pendingReadiness.SetResult();
        await settings;
        Assert.Equal(WorkflowOperation.Idle, vm.Operation);
        Assert.Same(efsResult, vm.Readiness.Efs);
        Assert.Equal(fails, vm.RunCommand.CanExecute(null));
        Assert.True(vm.OpenNetworkSettingsCommand.CanExecute(null));
    }

    [Fact]
    public async Task ClearedPendingFileRenameNoticeDoesNotPersistButOptionalUpdatesDo()
    {
        var workflow = new FakeWorkflow
        {
            WindowsUpdate = WindowsUpdateService.Evaluate(false, false, 3, false, false, true)
        };
        var vm = await CreateReadyViewModelAsync(workflow);
        Assert.Contains("PendingFileRenameOperations", vm.Readiness.WindowsUpdate.Detail);

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(CheckState.Notice, vm.Readiness.WindowsUpdate.State);
        Assert.Contains("3 件", vm.Readiness.WindowsUpdate.Detail);
        Assert.DoesNotContain("PendingFileRenameOperations", vm.Readiness.WindowsUpdate.Detail);
        Assert.Equal(1, workflow.RunCount);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task EmptyRecycleBinRefreshesOnlyItsStateAndKeepsSysprepAvailable(bool fails, bool cancelled)
    {
        var workflow = new FakeWorkflow
        {
            RecycleBin = RecycleBinService.Evaluate(2), FailEmptyRecycleBin = fails, CancelEmptyRecycleBin = cancelled
        };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.EmptyRecycleBinCommand.ExecuteAsync(null);

        var expected = fails || cancelled ? CheckState.Notice : CheckState.Confirmed;
        Assert.Equal(expected, vm.Readiness.RecycleBin.State);
        Assert.Equal(1, workflow.EmptyRecycleBinCount);
        Assert.Equal(1, workflow.RecycleBinReadCount);
        Assert.Equal(1, workflow.ReadinessCount);
        Assert.Equal(expected == CheckState.Notice, vm.EmptyRecycleBinCommand.CanExecute(null));
        Assert.Equal(fails, vm.ReadinessActionError is not null);
        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task SettingsLaunchFailureLeavesTheCheckResultsUsable()
    {
        var workflow = new FakeWorkflow { FailSettingsLaunch = true };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.OpenUpdateSettingsCommand.ExecuteAsync(null);

        Assert.Contains("更新設定を開けませんでした", vm.StatusMessage);
        Assert.Equal(2, workflow.ReadinessCount);
        Assert.All(vm.CheckRows.Where(row => row.Title != "EFS 暗号化ファイルの確認"), row => Assert.Equal(CheckState.Confirmed, row.Result.State));
        Assert.Equal(CheckState.NotChecked, vm.Readiness.Efs.State);
        Assert.True(vm.RunCommand.CanExecute(null));

        await vm.RecheckCommand.ExecuteAsync(null);
        Assert.Null(vm.ReadinessActionError);
    }

    [Theory]
    [InlineData(nameof(CheckState.Confirmed))]
    [InlineData(nameof(CheckState.NeedsAction))]
    [InlineData(nameof(CheckState.Unknown))]
    public async Task NetworkSettingsAreAvailableInEveryConnectionState(string state)
    {
        var network = Enum.Parse<CheckState>(state);
        var workflow = new FakeWorkflow { Network = network };
        var vm = await CreateReadyViewModelAsync(workflow);

        var row = Assert.Single(vm.CheckRows, item => item.Title == "インターネットから切断する");
        Assert.Equal("接続設定", row.ActionLabel);
        Assert.Equal(network == CheckState.Confirmed, row.IsSatisfied);
        Assert.Same(vm.OpenNetworkSettingsCommand, row.Action);
        Assert.True(vm.OpenNetworkSettingsCommand.CanExecute(null));

        await vm.OpenNetworkSettingsCommand.ExecuteAsync(null);

        Assert.Equal(1, workflow.NetworkSettingsLaunchCount);
        Assert.Equal(network, vm.Readiness.Network.State);
        Assert.Equal(network == CheckState.Confirmed, vm.RunCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false, false, 2, true)]
    [InlineData(false, false, null, true)]
    [InlineData(true, false, null, false)]
    [InlineData(false, true, null, false)]
    [InlineData(null, false, null, false)]
    public async Task WindowsUpdateGatesExecutionUsingRequiredChecks(
        bool? busy, bool? reboot, int? pendingUpdates, bool canRun)
    {
        var workflow = new FakeWorkflow { WindowsUpdate = WindowsUpdateService.Evaluate(busy, reboot, pendingUpdates) };
        var vm = await CreateReadyViewModelAsync(workflow);

        var row = Assert.Single(vm.CheckRows, item => item.ActionLabel == "更新設定");
        Assert.Equal(workflow.WindowsUpdate, row.Result);
        Assert.Equal(canRun, row.IsSatisfied);
        Assert.Equal(canRun, vm.RunCommand.CanExecute(null));

        vm.BackupConfirmed = false;
        Assert.False(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task MissingRepairTargetsAreReportedSeparatelyFromRemoval()
    {
        var workflow = new FakeWorkflow
        {
            Repair = () => Task.FromResult(new RepairResult(true, "全ユーザーの登録: 対象なし", TargetFound: false))
        };
        var vm = await CreateReadyViewModelAsync(workflow);
        await vm.RunCommand.ExecuteAsync(null);
        vm.ReviewRemovalCommand.Execute(null);
        await vm.ConfirmRemovalCommand.ExecuteAsync(null);

        Assert.Equal(WorkflowOutcome.PackageNotFound, vm.Outcome);
        Assert.Null(vm.RemovalTarget);
        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task DecliningSysprepConfirmationLeavesTheWorkflowIdle()
    {
        var workflow = new FakeWorkflow();
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, () => null)
        {
            BackupConfirmed = true
        };
        await vm.RecheckCommand.ExecuteAsync(null);

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(0, workflow.RunCount);
        Assert.Equal(1, workflow.RequiredReadinessCount);
        Assert.Equal(0, workflow.EfsReadCount);
        Assert.Equal(WorkflowOperation.Idle, vm.Operation);
        Assert.False(vm.HasResult);
    }

    [Fact]
    public async Task ReconnectingAfterOpeningSettingsBlocksLaunchAndRefreshesTheChecklist()
    {
        var workflow = new FakeWorkflow();
        var confirmations = 0;
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, () =>
        {
            confirmations++;
            return TestCredentials.Create();
        }) { BackupConfirmed = true };
        await vm.RecheckCommand.ExecuteAsync(null);
        await vm.OpenNetworkSettingsCommand.ExecuteAsync(null);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.Network.State);

        workflow.Network = CheckState.NeedsAction;
        Assert.True(vm.RunCommand.CanExecute(null));
        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(1, workflow.RequiredReadinessCount);
        Assert.Equal(2, workflow.ReadinessCount);
        Assert.Equal(0, workflow.RunCount);
        Assert.Equal(0, confirmations);
        Assert.Equal(CheckState.NeedsAction, vm.Readiness.Network.State);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.False(vm.HasResult);

        workflow.Network = CheckState.Confirmed;
        await vm.RecheckCommand.ExecuteAsync(null);
        await vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(3, workflow.RequiredReadinessCount);
        Assert.Equal(1, workflow.RunCount);
        Assert.Equal(1, confirmations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangedStoreOrUpdateStatePreventsOpeningConfirmation(bool storeChanged)
    {
        var workflow = new FakeWorkflow();
        var confirmations = 0;
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, () =>
        {
            confirmations++;
            return TestCredentials.Create();
        }) { BackupConfirmed = true };
        await vm.RecheckCommand.ExecuteAsync(null);

        if (storeChanged)
        {
            workflow.Store = CheckState.NeedsAction;
        }
        else
        {
            workflow.WindowsUpdate = WindowsUpdateService.Evaluate(true, false, null);
        }

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(1, workflow.RequiredReadinessCount);
        Assert.Equal(0, confirmations);
        Assert.Equal(0, workflow.RunCount);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal(WorkflowOperation.Idle, vm.Operation);
    }

    [Fact]
    public async Task ReconnectingWhileEnteringCredentialsPreventsSysprepLaunch()
    {
        var workflow = new FakeWorkflow();
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, () =>
        {
            workflow.Network = CheckState.NeedsAction;
            return TestCredentials.Create();
        }) { BackupConfirmed = true };
        await vm.RecheckCommand.ExecuteAsync(null);

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(2, workflow.RequiredReadinessCount);
        Assert.Equal(0, workflow.RunCount);
        Assert.Equal(CheckState.NeedsAction, vm.Readiness.Network.State);
        Assert.False(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task PreflightReadsUpdatedConditionsAfterConfirmationAndPreservesThePreviousResult()
    {
        var workflow = new FakeWorkflow();
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, () =>
        {
            if (workflow.RunCount > 0)
            {
                workflow.WindowsUpdate = WindowsUpdateService.Evaluate(false, true, null);
            }

            return TestCredentials.Create();
        }) { BackupConfirmed = true };
        await vm.RecheckCommand.ExecuteAsync(null);
        await vm.RunCommand.ExecuteAsync(null);
        var previous = vm.LastRun;

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(4, workflow.RequiredReadinessCount);
        Assert.Equal(1, workflow.RunCount);
        Assert.Equal(CheckState.NeedsAction, vm.Readiness.WindowsUpdate.State);
        Assert.Same(previous, vm.LastRun);
        Assert.Same(Sample, vm.RemovalTarget);
        Assert.Equal(WorkflowOperation.Idle, vm.Operation);
    }

    [Fact]
    public async Task SuccessfulPreflightPreservesThePreviousOptionalUpdateNotice()
    {
        var notice = WindowsUpdateService.Evaluate(false, false, 2);
        var workflow = new FakeWorkflow { WindowsUpdate = notice };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(2, workflow.RequiredReadinessCount);
        Assert.Equal(0, workflow.EfsReadCount);
        Assert.Equal(1, workflow.ReadinessCount);
        Assert.Equal(1, workflow.RunCount);
        Assert.Equal(notice, vm.Readiness.WindowsUpdate);
    }

    [Fact]
    public async Task FailedPreflightMarksRequiredConditionsUnknownAndDoesNotLaunch()
    {
        var workflow = new FakeWorkflow { FailRequiredReadiness = true };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(0, workflow.RunCount);
        Assert.All(vm.CheckRows.Where(row => row.IsRequired), row => Assert.Equal(CheckState.Unknown, row.Result.State));
        Assert.Equal(CheckState.NotChecked, vm.Readiness.Efs.State);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.RecycleBin.State);
        Assert.Equal("Windows 11", vm.Readiness.SystemInfo);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal(WorkflowOperation.Idle, vm.Operation);
    }

    private static async Task<MainViewModel> CreateReadyViewModelAsync(FakeWorkflow workflow)
    {
        var vm = new MainViewModel(workflow, workflow, NullLogger<MainViewModel>.Instance, TestCredentials.Create) { BackupConfirmed = true };
        await vm.RecheckCommand.ExecuteAsync(null);
        return vm;
    }

    private static async Task SucceedOnRetryAsync(MainViewModel vm, FakeWorkflow workflow)
    {
        Assert.True(vm.RunCommand.CanExecute(null));
        workflow.Run = () => Task.FromResult(new SysprepResult(true, "完了しました。", "Success log"));
        await vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(WorkflowOutcome.SysprepSucceeded, vm.Outcome);
        Assert.Null(vm.RemovalTarget);
    }

    private static SysprepResult Failure(AppxPackage? package) =>
        new(false, "模擬エラー", "Failure log", "0x80073CF2", package);

    private sealed class FakeWorkflow : ISysprepWorkflow, IReadinessService
    {
        public CheckState Store { get; set; } = CheckState.Confirmed;
        public CheckResult WindowsUpdate { get; set; } = new(CheckState.Confirmed);
        public bool FailRequiredReadiness { get; init; }
        public CheckState Network { get; set; } = CheckState.Confirmed;
        public CheckResult BitLocker { get; set; } = new(CheckState.Confirmed);
        public CheckResult Efs { get; set; } = new(CheckState.Confirmed);
        public int DisableBitLockerCount { get; private set; }
        public int BitLockerReadCount { get; private set; }
        public Func<CheckResult>? ReadBitLocker { get; set; }
        public Func<CancellationToken, Task<CheckResult>>? ReadEfs { get; set; }
        public Func<ReadinessSnapshot, Task<ReadinessSnapshot>>? ReadReadiness { get; set; }
        public CheckResult RecycleBin { get; set; } = new(CheckState.Confirmed);
        public bool FailEmptyRecycleBin { get; init; }
        public bool CancelEmptyRecycleBin { get; init; }
        public bool FailSettingsLaunch { get; init; }
        public Func<Task<SysprepResult>> Run { get; set; } = () => Task.FromResult(Failure(Sample));
        public Func<Task<RepairResult>> Repair { get; set; } = () => Task.FromResult(new RepairResult(true, "削除を確認しました。"));
        public int RunCount { get; private set; }
        public int ReadinessCount { get; private set; }
        public int RequiredReadinessCount { get; private set; }
        public int NetworkSettingsLaunchCount { get; private set; }
        public int EmptyRecycleBinCount { get; private set; }
        public int RecycleBinReadCount { get; private set; }
        public int EfsReadCount { get; private set; }
        public List<AppxPackage> RemovedPackages { get; } = [];

        public Task<ReadinessSnapshot> CheckReadinessAsync(CheckResult previousEfs)
        {
            ReadinessCount++;
            var snapshot = new ReadinessSnapshot("Windows 11", new(Store), WindowsUpdate, new(Network), BitLocker, previousEfs, RecycleBin);
            return ReadReadiness?.Invoke(snapshot) ?? Task.FromResult(snapshot);
        }

        public Task<CheckResult> CheckRecycleBinAsync()
        {
            RecycleBinReadCount++;
            return Task.FromResult(RecycleBin);
        }

        public Task EmptyRecycleBinAsync()
        {
            EmptyRecycleBinCount++;
            if (FailEmptyRecycleBin)
            {
                return Task.FromException(new InvalidOperationException());
            }

            if (!CancelEmptyRecycleBin)
            {
                RecycleBin = new(CheckState.Confirmed);
            }

            return Task.CompletedTask;
        }

        public Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync(CheckResult previousEfs)
        {
            RequiredReadinessCount++;
            if (FailRequiredReadiness)
            {
                throw new InvalidOperationException();
            }

            var update = WindowsUpdate.AllowsExecution ? new CheckResult(CheckState.Confirmed) : WindowsUpdate;
            return Task.FromResult(new RequiredReadinessSnapshot(new(Store), update, new(Network), BitLocker, previousEfs));
        }

        public Task<CheckResult> CheckBitLockerAsync()
        {
            BitLockerReadCount++;
            return Task.FromResult(ReadBitLocker?.Invoke() ?? BitLocker);
        }

        public Task<CheckResult> CheckEfsAsync(CancellationToken cancellationToken = default)
        {
            EfsReadCount++;
            return ReadEfs?.Invoke(cancellationToken) ?? Task.FromResult(Efs);
        }

        public Task DisableBitLockerAsync()
        {
            DisableBitLockerCount++;
            BitLocker = BitLockerService.Evaluate("DecryptionInProgress", 70);
            return Task.CompletedTask;
        }

        public Task DisableStoreUpdatesAsync()
        {
            Store = CheckState.Confirmed;
            return Task.CompletedTask;
        }

        public Task ClearStoreUpdatePolicyAsync()
        {
            Store = CheckState.NeedsAction;
            return Task.CompletedTask;
        }

        public Task OpenUpdateSettingsAsync() => FailSettingsLaunch
            ? Task.FromException(new InvalidOperationException())
            : Task.CompletedTask;

        public Task OpenNetworkSettingsAsync()
        {
            NetworkSettingsLaunchCount++;
            return Task.CompletedTask;
        }

        public Task<SysprepResult> RunSysprepAsync(LocalAccountCredentials credentials)
        {
            RunCount++;
            return Run();
        }

        public Task<RepairResult> RemovePackageAsync(AppxPackage package)
        {
            RemovedPackages.Add(package);
            return Repair();
        }
    }
}

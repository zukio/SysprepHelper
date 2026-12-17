using Microsoft.Extensions.Logging.Abstractions;
using SysprepHelper.Models;
using SysprepHelper.Services;
using SysprepHelper.ViewModels;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class MainViewModelTests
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
    public async Task StoreActionsRereadPolicyAndSwitchTheAvailableButton()
    {
        var workflow = new FakeWorkflow { Store = CheckState.NeedsAction };
        var vm = await CreateReadyViewModelAsync(workflow);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal("無効化", vm.CheckRows[0].ActionLabel);
        Assert.False(vm.CheckRows[0].IsSatisfied);
        Assert.Same(vm.DisableStoreUpdatesCommand, vm.CheckRows[0].Action);
        Assert.False(vm.ClearStoreUpdatePolicyCommand.CanExecute(null));

        await vm.DisableStoreUpdatesCommand.ExecuteAsync(null);

        Assert.Equal(CheckState.Confirmed, vm.Readiness.Store.State);
        Assert.True(vm.CheckRows[0].IsSatisfied);
        Assert.Equal(2, workflow.ReadinessCount);
        Assert.Equal("設定解除", vm.CheckRows[0].ActionLabel);
        Assert.Same(vm.ClearStoreUpdatePolicyCommand, vm.CheckRows[0].Action);
        Assert.False(vm.DisableStoreUpdatesCommand.CanExecute(null));
        Assert.True(vm.RunCommand.CanExecute(null));

        await vm.ClearStoreUpdatePolicyCommand.ExecuteAsync(null);

        Assert.Equal(CheckState.NeedsAction, vm.Readiness.Store.State);
        Assert.Equal(3, workflow.ReadinessCount);
        Assert.Equal("無効化", vm.CheckRows[0].ActionLabel);
        Assert.False(vm.CheckRows[0].IsSatisfied);
        Assert.True(vm.DisableStoreUpdatesCommand.CanExecute(null));
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal(CheckState.Confirmed, vm.Readiness.WindowsUpdate.State);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.Network.State);
    }

    [Fact]
    public async Task UnknownStorePolicyDoesNotOfferEitherChange()
    {
        var vm = await CreateReadyViewModelAsync(new FakeWorkflow { Store = CheckState.Unknown });

        Assert.Null(vm.CheckRows[0].ActionLabel);
        Assert.Null(vm.CheckRows[0].Action);
        Assert.False(vm.CheckRows[0].IsSatisfied);
        Assert.False(vm.DisableStoreUpdatesCommand.CanExecute(null));
        Assert.False(vm.ClearStoreUpdatePolicyCommand.CanExecute(null));
    }

    [Fact]
    public async Task SettingsLaunchFailureLeavesTheCheckResultsUsable()
    {
        var workflow = new FakeWorkflow { FailSettingsLaunch = true };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.OpenUpdateSettingsCommand.ExecuteAsync(null);

        Assert.Contains("更新設定を開けませんでした", vm.StatusMessage);
        Assert.Equal(2, workflow.ReadinessCount);
        Assert.All(vm.CheckRows, row => Assert.Equal(CheckState.Confirmed, row.Result.State));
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
        Assert.Equal(0, workflow.RequiredReadinessCount);
        Assert.Equal(WorkflowOperation.Idle, vm.Operation);
        Assert.False(vm.HasResult);
    }

    [Fact]
    public async Task ReconnectingAfterOpeningSettingsBlocksLaunchAndRefreshesTheChecklist()
    {
        var workflow = new FakeWorkflow();
        var vm = await CreateReadyViewModelAsync(workflow);
        await vm.OpenNetworkSettingsCommand.ExecuteAsync(null);
        Assert.Equal(CheckState.Confirmed, vm.Readiness.Network.State);

        workflow.Network = CheckState.NeedsAction;
        Assert.True(vm.RunCommand.CanExecute(null));
        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(1, workflow.RequiredReadinessCount);
        Assert.Equal(2, workflow.ReadinessCount);
        Assert.Equal(0, workflow.RunCount);
        Assert.Equal(CheckState.NeedsAction, vm.Readiness.Network.State);
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.False(vm.HasResult);

        workflow.Network = CheckState.Confirmed;
        await vm.RecheckCommand.ExecuteAsync(null);
        await vm.RunCommand.ExecuteAsync(null);
        Assert.Equal(2, workflow.RequiredReadinessCount);
        Assert.Equal(1, workflow.RunCount);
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

        Assert.Equal(2, workflow.RequiredReadinessCount);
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

        Assert.Equal(1, workflow.RequiredReadinessCount);
        Assert.Equal(1, workflow.ReadinessCount);
        Assert.Equal(1, workflow.RunCount);
        Assert.Same(notice, vm.Readiness.WindowsUpdate);
    }

    [Fact]
    public async Task FailedPreflightMarksRequiredConditionsUnknownAndDoesNotLaunch()
    {
        var workflow = new FakeWorkflow { FailRequiredReadiness = true };
        var vm = await CreateReadyViewModelAsync(workflow);

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(0, workflow.RunCount);
        Assert.All(vm.CheckRows, row => Assert.Equal(CheckState.Unknown, row.Result.State));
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
        public bool FailSettingsLaunch { get; init; }
        public Func<Task<SysprepResult>> Run { get; set; } = () => Task.FromResult(Failure(Sample));
        public Func<Task<RepairResult>> Repair { get; set; } = () => Task.FromResult(new RepairResult(true, "削除を確認しました。"));
        public int RunCount { get; private set; }
        public int ReadinessCount { get; private set; }
        public int RequiredReadinessCount { get; private set; }
        public int NetworkSettingsLaunchCount { get; private set; }
        public List<AppxPackage> RemovedPackages { get; } = [];

        public Task<ReadinessSnapshot> CheckReadinessAsync()
        {
            ReadinessCount++;
            return Task.FromResult(new ReadinessSnapshot("Windows 11", new(Store), WindowsUpdate, new(Network)));
        }

        public Task<RequiredReadinessSnapshot> CheckRequiredReadinessAsync()
        {
            RequiredReadinessCount++;
            if (FailRequiredReadiness)
            {
                return Task.FromException<RequiredReadinessSnapshot>(new InvalidOperationException());
            }

            var update = WindowsUpdate.AllowsExecution ? new CheckResult(CheckState.Confirmed) : WindowsUpdate;
            return Task.FromResult(new RequiredReadinessSnapshot(new(Store), update, new(Network)));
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

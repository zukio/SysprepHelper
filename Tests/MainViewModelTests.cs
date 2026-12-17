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

    private static async Task<MainViewModel> CreateReadyViewModelAsync(FakeWorkflow workflow)
    {
        var vm = new MainViewModel(workflow) { BackupConfirmed = true };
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

    private sealed class FakeWorkflow : ISysprepWorkflow
    {
        public CheckState Network { get; set; } = CheckState.Confirmed;
        public Func<Task<SysprepResult>> Run { get; set; } = () => Task.FromResult(Failure(Sample));
        public Func<Task<RepairResult>> Repair { get; set; } = () => Task.FromResult(new RepairResult(true, "削除を確認しました。"));
        public int RunCount { get; private set; }
        public List<AppxPackage> RemovedPackages { get; } = [];

        public Task<ReadinessSnapshot> CheckReadinessAsync() =>
            Task.FromResult(new ReadinessSnapshot("Windows 11", new(CheckState.Confirmed), new(CheckState.Confirmed), new(Network)));

        public Task DisableStoreUpdatesAsync() => Task.CompletedTask;
        public Task OpenUpdateSettingsAsync() => Task.CompletedTask;

        public Task<SysprepResult> RunSysprepAsync()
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

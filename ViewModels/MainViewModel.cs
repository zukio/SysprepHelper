using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SysprepHelper.Models;
using SysprepHelper.Services;

namespace SysprepHelper.ViewModels;

internal partial class MainViewModel(ISysprepWorkflow workflow) : ViewModelBase
{
    private readonly HashSet<string> _repairedPackages = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckRows), nameof(StatusMessage))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(DisableStoreUpdatesCommand))]
    private ReadinessSnapshot _readiness = Unavailable("チェック結果を取得しています。", "システム情報を取得しています。");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusMessage))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _backupConfirmed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditReadiness), nameof(HasResult), nameof(ResultTitle), nameof(StatusMessage))]
    [NotifyCanExecuteChangedFor(nameof(RecheckCommand), nameof(RunCommand), nameof(DisableStoreUpdatesCommand),
        nameof(OpenUpdateSettingsCommand), nameof(ReviewRemovalCommand), nameof(ConfirmRemovalCommand))]
    private WorkflowOperation _operation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult), nameof(ResultTitle), nameof(StatusMessage))]
    private WorkflowOutcome _outcome;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLog))]
    private SysprepResult? _lastRun;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReviewRemoval))]
    [NotifyCanExecuteChangedFor(nameof(ReviewRemovalCommand), nameof(ConfirmRemovalCommand))]
    private AppxPackage? _removalTarget;

    [ObservableProperty]
    private string _resultMessage = "";

    [ObservableProperty]
    private bool _isLogOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReviewRemoval), nameof(StatusMessage))]
    [NotifyCanExecuteChangedFor(nameof(ReviewRemovalCommand), nameof(CancelRemovalCommand), nameof(ConfirmRemovalCommand))]
    private bool _isConfirmingRemoval;

    public IReadOnlyList<CheckRow> CheckRows =>
    [
        new("Store アプリの自動更新を無効化する", Readiness.Store,
            Readiness.Store.State == CheckState.NeedsAction ? "無効化" : null, DisableStoreUpdatesCommand),
        new("Windows Update を完了する", Readiness.WindowsUpdate, "更新設定", OpenUpdateSettingsCommand),
        new("インターネットから切断する", Readiness.Network)
    ];

    public bool HasResult => Outcome != WorkflowOutcome.None
        || Operation is WorkflowOperation.RunningSysprep or WorkflowOperation.RemovingPackage;
    public bool HasLog => !string.IsNullOrEmpty(LastRun?.Log);
    public bool CanEditReadiness => Operation == WorkflowOperation.Idle;
    public bool CanReviewRemoval => RemovalTarget is not null && !IsConfirmingRemoval;

    public string ResultTitle => Operation switch
    {
        WorkflowOperation.RunningSysprep => "Sysprep を実行しています",
        WorkflowOperation.RemovingPackage => "パッケージを修復しています",
        _ => Outcome switch
        {
            WorkflowOutcome.SysprepFailed => "Sysprep に失敗しました",
            WorkflowOutcome.SysprepSucceeded => "Sysprep が完了しました",
            WorkflowOutcome.PackageRemoved => "パッケージを修復しました",
            WorkflowOutcome.RepairFailed => "パッケージの修復に失敗しました",
            _ => ""
        }
    };

    public string StatusMessage => Operation switch
    {
        WorkflowOperation.RunningSysprep => "Sysprep の実行結果を待っています。",
        WorkflowOperation.RemovingPackage => "対象パッケージの削除結果を確認しています。",
        WorkflowOperation.CheckingReadiness => "事前チェックを実行しています。",
        _ when !ChecksConfirmed => "事前チェックの結果を確認してください。",
        _ when !BackupConfirmed => "バックアップイメージの保存を確認してください。",
        _ when IsConfirmingRemoval => "削除する場合は、対象パッケージの完全名を確認してください。",
        _ when HasResult => "Sysprep を再実行できます。",
        _ => "Sysprep を実行できます。"
    };

    private bool ChecksConfirmed =>
        Readiness.Store.State == CheckState.Confirmed
        && Readiness.WindowsUpdate.State == CheckState.Confirmed
        && Readiness.Network.State == CheckState.Confirmed;

    private bool CanRun() => CanEditReadiness && ChecksConfirmed && BackupConfirmed;

    private bool CanDisableStoreUpdates() => CanEditReadiness && Readiness.Store.State == CheckState.NeedsAction;
    private bool CanChangeReadiness() => CanEditReadiness;
    private bool CanStartRemovalReview() => CanEditReadiness && CanReviewRemoval;
    private bool CanCancelRemoval() => IsConfirmingRemoval;
    private bool CanConfirmRemoval() => CanEditReadiness && IsConfirmingRemoval && RemovalTarget is not null;

    [RelayCommand(CanExecute = nameof(CanChangeReadiness))]
    private Task RecheckAsync() => RefreshReadinessAsync();

    [RelayCommand(CanExecute = nameof(CanDisableStoreUpdates))]
    private Task DisableStoreUpdatesAsync() => RefreshReadinessAsync(workflow.DisableStoreUpdatesAsync);

    [RelayCommand(CanExecute = nameof(CanChangeReadiness))]
    private Task OpenUpdateSettingsAsync() => RefreshReadinessAsync(workflow.OpenUpdateSettingsAsync);

    private async Task RefreshReadinessAsync(Func<Task>? beforeCheck = null)
    {
        if (!CanEditReadiness)
        {
            return;
        }

        Operation = WorkflowOperation.CheckingReadiness;
        try
        {
            if (beforeCheck is not null)
            {
                await beforeCheck();
            }

            Readiness = await workflow.CheckReadinessAsync();
        }
        catch (Exception)
        {
            Readiness = Unavailable("状態を確認できませんでした。「再チェック」を選択してください。", "システム情報を取得できませんでした。");
        }
        finally
        {
            Operation = WorkflowOperation.Idle;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (!CanRun())
        {
            return;
        }

        Operation = WorkflowOperation.RunningSysprep;
        Outcome = WorkflowOutcome.None;
        RemovalTarget = null;
        IsConfirmingRemoval = false;
        IsLogOpen = false;
        LastRun = null;
        ResultMessage = "";

        try
        {
            var result = await workflow.RunSysprepAsync();
            LastRun = result;
            ResultMessage = result.Message;

            if (result.Succeeded)
            {
                Outcome = WorkflowOutcome.SysprepSucceeded;
            }
            else
            {
                ShowSysprepFailure(result);
            }
        }
        catch (Exception)
        {
            ResultMessage = "Sysprep の実行結果を取得できませんでした。";
            Outcome = WorkflowOutcome.SysprepFailed;
        }
        finally
        {
            Operation = WorkflowOperation.Idle;
        }
    }

    private void ShowSysprepFailure(SysprepResult result)
    {
        if (result.Package is not { } package || string.IsNullOrWhiteSpace(package.FullName))
        {
            ResultMessage = "今回の実行ログから原因パッケージを特定できませんでした。";
        }
        else
        {
            RemovalTarget = package;
            if (_repairedPackages.Contains(package.FullName))
            {
                ResultMessage = "修復済みのパッケージで同じ問題が再発しました。";
            }
        }

        Outcome = WorkflowOutcome.SysprepFailed;
    }

    [RelayCommand(CanExecute = nameof(CanStartRemovalReview))]
    private void ReviewRemoval()
    {
        if (CanStartRemovalReview())
        {
            IsConfirmingRemoval = true;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelRemoval))]
    private void CancelRemoval() => IsConfirmingRemoval = false;

    [RelayCommand(CanExecute = nameof(CanConfirmRemoval))]
    private async Task ConfirmRemovalAsync()
    {
        if (!CanConfirmRemoval() || RemovalTarget is not { } package)
        {
            return;
        }

        Operation = WorkflowOperation.RemovingPackage;
        Outcome = WorkflowOutcome.None;
        IsConfirmingRemoval = false;
        ResultMessage = "";

        try
        {
            var repair = await workflow.RemovePackageAsync(package);
            ResultMessage = repair.Message;
            if (repair.RemovalVerified)
            {
                _repairedPackages.Add(package.FullName);
                RemovalTarget = null;
                Outcome = WorkflowOutcome.PackageRemoved;
            }
            else
            {
                Outcome = WorkflowOutcome.RepairFailed;
            }
        }
        catch (Exception)
        {
            ResultMessage = "対象パッケージの削除結果を確認できませんでした。";
            Outcome = WorkflowOutcome.RepairFailed;
        }
        finally
        {
            Operation = WorkflowOperation.Idle;
        }
    }

    private static ReadinessSnapshot Unavailable(string message, string systemInfo)
    {
        var unknown = new CheckResult(CheckState.Unknown, message);
        return new(systemInfo, unknown, unknown, unknown);
    }
}

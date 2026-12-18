using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SysprepHelper.Models;
using SysprepHelper.Services;

namespace SysprepHelper.ViewModels;

internal partial class MainViewModel(
		IReadinessService readinessService, ISysprepWorkflow workflow, ILogger<MainViewModel> logger,
		Func<LocalAccountCredentials?> confirmSysprep, Func<bool>? confirmBitLockerDecryption = null) : ViewModelBase
{
	private readonly HashSet<string> _repairedPackages = new(StringComparer.OrdinalIgnoreCase);
	private Task? _bitLockerMonitor;
	private CheckResult? _lastDetectedEfs;
	private CancellationTokenSource? _efsSearchCancellation;
	private Task<CheckResult>? _efsSearchTask;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CheckRows), nameof(StatusMessage))]
	[NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(DisableStoreUpdatesCommand), nameof(ClearStoreUpdatePolicyCommand),
			nameof(DisableBitLockerCommand), nameof(EmptyRecycleBinCommand))]
	private ReadinessSnapshot _readiness = Unavailable("チェック結果を取得しています。", "システム情報を取得しています。");

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StatusMessage))]
	private string? _readinessActionError;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StatusMessage))]
	private string? _answerCleanupWarning;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StatusMessage), nameof(CheckRows))]
	[NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(SearchEfsCommand), nameof(CancelEfsSearchCommand))]
	private bool _isSearchingEfs;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StatusMessage))]
	[NotifyCanExecuteChangedFor(nameof(RunCommand))]
	private bool _backupConfirmed;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CanEditReadiness), nameof(HasResult), nameof(ResultTitle), nameof(StatusMessage))]
	[NotifyCanExecuteChangedFor(nameof(RecheckCommand), nameof(RunCommand), nameof(DisableStoreUpdatesCommand),
			nameof(ClearStoreUpdatePolicyCommand), nameof(OpenUpdateSettingsCommand), nameof(OpenNetworkSettingsCommand),
			nameof(DisableBitLockerCommand), nameof(EmptyRecycleBinCommand), nameof(SearchEfsCommand), nameof(ReviewRemovalCommand), nameof(ConfirmRemovalCommand))]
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
		BitLockerCheckRow,
		StoreCheckRow,
		new("Windows Update を完了する", Readiness.WindowsUpdate, Readiness.WindowsUpdate.AllowsExecution,
				"更新設定", OpenUpdateSettingsCommand),
		new("インターネットから切断する", Readiness.Network,
				Readiness.Network.State == CheckState.Confirmed, "接続設定", OpenNetworkSettingsCommand),
		new("EFS 暗号化ファイルの確認", Readiness.Efs, Readiness.Efs.State == CheckState.Confirmed,
				IsSearchingEfs ? "中断" : "検索", IsSearchingEfs ? CancelEfsSearchCommand : SearchEfsCommand, IsRequired: false),
		RecycleBinCheckRow
	];

	private CheckRow BitLockerCheckRow => Readiness.BitLocker.State == CheckState.NeedsAction && Readiness.BitLocker.Progress is null
			? new("BitLocker・デバイスの暗号化を解除する", Readiness.BitLocker, false, "暗号化解除", DisableBitLockerCommand)
			: new("BitLocker・デバイスの暗号化を解除する", Readiness.BitLocker, Readiness.BitLocker.State == CheckState.Confirmed);

	private CheckRow RecycleBinCheckRow => Readiness.RecycleBin.State == CheckState.Notice
			? new("ゴミ箱を確認する", Readiness.RecycleBin, false, "ゴミ箱を空にする", EmptyRecycleBinCommand, IsRequired: false)
			: new("ゴミ箱を確認する", Readiness.RecycleBin, Readiness.RecycleBin.State == CheckState.Confirmed, IsRequired: false);

	private CheckRow StoreCheckRow
	{
		get
		{
			const string title = "Store アプリの自動更新を無効化する";
			var store = Readiness.Store;
			return store.State switch
			{
				CheckState.NeedsAction => new(title, store, false, "無効化", DisableStoreUpdatesCommand),
				CheckState.Confirmed => new(title, store, true, "設定解除", ClearStoreUpdatePolicyCommand),
				_ => new(title, store, false)
			};
		}
	}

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
			WorkflowOutcome.PackageNotFound => "削除対象なし",
			WorkflowOutcome.RepairFailed => "パッケージの修復に失敗しました",
			_ => ""
		}
	};

	public string StatusMessage => Operation switch
	{
		WorkflowOperation.RunningSysprep => "Sysprep の実行結果を待っています。",
		WorkflowOperation.RemovingPackage => "対象パッケージの削除結果を確認しています。",
		WorkflowOperation.CheckingReadiness => "事前チェックを実行しています。",
		_ when ReadinessActionError is { } error => error,
		_ when AnswerCleanupWarning is { } warning => warning,
		_ when IsSearchingEfs && _efsSearchCancellation?.IsCancellationRequested == true => "EFS 暗号化ファイルの検索を中断しています。",
		_ when IsSearchingEfs => "EFS 暗号化ファイルを検索しています。ほかの準備作業を進められます。",
		_ when _lastDetectedEfs is not null => "EFS 暗号化ファイルを解除し、再検索してください。",
		_ when !ChecksConfirmed => "すべての準備が完了すると実行できます。",
		_ when !BackupConfirmed => "バックアップイメージの保存を確認してください。",
		_ when IsConfirmingRemoval => "削除する場合は、対象パッケージの完全名を確認してください。",
		_ when HasResult => "Sysprep を再実行できます。",
		_ => "Sysprep を実行できます。"
	};

	private bool ChecksConfirmed => _lastDetectedEfs is null && CheckRows.All(row => !row.IsRequired || row.IsSatisfied);

	private bool CanRun() => CanEditReadiness && !IsSearchingEfs && ChecksConfirmed && BackupConfirmed;

	private bool CanDisableStoreUpdates() => CanEditReadiness && Readiness.Store.State == CheckState.NeedsAction;
	private bool CanClearStoreUpdatePolicy() => CanEditReadiness && Readiness.Store.State == CheckState.Confirmed;
	private bool CanEmptyRecycleBin() => CanEditReadiness && Readiness.RecycleBin.State == CheckState.Notice;
	private bool CanSearchEfs() => CanEditReadiness && !IsSearchingEfs;
	private bool CanCancelEfsSearch() => IsSearchingEfs && _efsSearchCancellation is { IsCancellationRequested: false };
	private bool CanDisableBitLocker() => CanEditReadiness && Readiness.BitLocker.State == CheckState.NeedsAction && Readiness.BitLocker.Progress is null;
	private bool CanPollBitLocker => Operation is WorkflowOperation.Idle or WorkflowOperation.CheckingReadiness;
	private bool CanChangeReadiness() => CanEditReadiness;
	private bool CanStartRemovalReview() => CanEditReadiness && CanReviewRemoval;
	private bool CanCancelRemoval() => IsConfirmingRemoval;
	private bool CanConfirmRemoval() => CanEditReadiness && IsConfirmingRemoval && RemovalTarget is not null;

	[RelayCommand(CanExecute = nameof(CanChangeReadiness))]
	private Task RecheckAsync() => RefreshReadinessAsync();

	internal Task InitializeAsync(Func<Task<string?>> cleanup) =>
			RefreshReadinessAsync(async () => AnswerCleanupWarning = await cleanup());

	[RelayCommand(CanExecute = nameof(CanDisableStoreUpdates))]
	private Task DisableStoreUpdatesAsync() => CanDisableStoreUpdates()
			? RefreshReadinessAsync(() => RunReadinessActionAsync(
					readinessService.DisableStoreUpdatesAsync,
					"Store の自動更新ポリシーを変更できませんでした。管理者権限とポリシーを確認してください。"))
			: Task.CompletedTask;

	[RelayCommand(CanExecute = nameof(CanClearStoreUpdatePolicy))]
	private Task ClearStoreUpdatePolicyAsync() => CanClearStoreUpdatePolicy()
			? RefreshReadinessAsync(() => RunReadinessActionAsync(
					readinessService.ClearStoreUpdatePolicyAsync,
					"Store の自動更新設定を解除できませんでした。管理者権限とポリシーを確認してください。"))
			: Task.CompletedTask;

	[RelayCommand(CanExecute = nameof(CanChangeReadiness))]
	private Task OpenUpdateSettingsAsync() => RefreshReadinessAsync(() => RunReadinessActionAsync(
			readinessService.OpenUpdateSettingsAsync,
			"更新設定を開けませんでした。Windows の設定から「Windows Update」を開いてください。"));

	[RelayCommand(CanExecute = nameof(CanChangeReadiness))]
	private Task OpenNetworkSettingsAsync() => RefreshReadinessAsync(() => RunReadinessActionAsync(
			readinessService.OpenNetworkSettingsAsync,
			"接続設定を開けませんでした。Windows の設定から「ネットワークとインターネット」を開いてください。"));

	[RelayCommand(CanExecute = nameof(CanDisableBitLocker))]
	private async Task DisableBitLockerAsync()
	{
		if (!CanDisableBitLocker() || confirmBitLockerDecryption?.Invoke() != true)
		{
			return;
		}

		Operation = WorkflowOperation.CheckingReadiness;
		ReadinessActionError = null;
		try
		{
			await RunReadinessActionAsync(readinessService.DisableBitLockerAsync,
					"暗号化解除を開始できませんでした。Windows の BitLocker 設定を確認してください。");
			Readiness = Readiness with { BitLocker = await readinessService.CheckBitLockerAsync() };
		}
		catch (Exception error)
		{
			logger.LogWarning(error, "Could not refresh the BitLocker status.");
			Readiness = Readiness with { BitLocker = new(CheckState.Unknown, "BitLocker の状態を確認できませんでした。再チェックしてください。") };
		}
		finally
		{
			Operation = WorkflowOperation.Idle;
		}
	}

	partial void OnReadinessChanged(ReadinessSnapshot value)
	{
		if (value.BitLocker.Progress is not null && _bitLockerMonitor is null)
		{
			_bitLockerMonitor = MonitorBitLockerAsync();
		}
	}

	private async Task MonitorBitLockerAsync()
	{
		try
		{
			while (Readiness.BitLocker.Progress is not null)
			{
				await Task.Delay(TimeSpan.FromSeconds(3));
				if (!CanPollBitLocker || Readiness.BitLocker.Progress is null)
				{
					continue;
				}

				var previous = Readiness.BitLocker;
				var status = await readinessService.CheckBitLockerAsync();
				if (CanPollBitLocker && ReferenceEquals(previous, Readiness.BitLocker))
				{
					Readiness = Readiness with { BitLocker = status };
				}
			}
		}
		catch (Exception error)
		{
			logger.LogWarning(error, "Could not monitor BitLocker decryption.");
			if (Readiness.BitLocker.Progress is not null)
			{
				Readiness = Readiness with { BitLocker = new(CheckState.Unknown, "BitLocker の復号進捗を取得できませんでした。再チェックしてください。") };
			}
		}
		finally
		{
			_bitLockerMonitor = null;
		}
	}

	[RelayCommand(CanExecute = nameof(CanEmptyRecycleBin))]
	private async Task EmptyRecycleBinAsync()
	{
		if (!CanEmptyRecycleBin())
		{
			return;
		}

		Operation = WorkflowOperation.CheckingReadiness;
		ReadinessActionError = null;
		try
		{
			await RunReadinessActionAsync(readinessService.EmptyRecycleBinAsync,
					"ゴミ箱を空にできませんでした。エクスプローラーでゴミ箱を確認してください。");
			Readiness = Readiness with { RecycleBin = await readinessService.CheckRecycleBinAsync() };
		}
		catch (Exception error)
		{
			logger.LogWarning(error, "Could not refresh the Recycle Bin status.");
			Readiness = Readiness with { RecycleBin = new(CheckState.Unknown, "ゴミ箱の状態を確認できませんでした。再チェックしてください。") };
		}
		finally
		{
			Operation = WorkflowOperation.Idle;
		}
	}

	private async Task RunReadinessActionAsync(Func<Task> action, string errorMessage)
	{
		try
		{
			await action();
		}
		catch (Exception error)
		{
			logger.LogWarning(error, "{ActionError}", errorMessage);
			ReadinessActionError = errorMessage;
		}
	}

	private async Task RefreshReadinessAsync(Func<Task>? beforeCheck = null)
	{
		if (!CanEditReadiness)
		{
			return;
		}

		Operation = WorkflowOperation.CheckingReadiness;
		ReadinessActionError = null;
		try
		{
			if (beforeCheck is not null)
			{
				await beforeCheck();
			}

			var latest = await readinessService.CheckReadinessAsync(Readiness.Efs);
			// EFS may have finished while the other checks were running.
			Readiness = latest with { Efs = Readiness.Efs };
		}
		catch (Exception error)
		{
			logger.LogWarning(error, "Could not refresh the readiness snapshot.");
			Readiness = Unavailable("状態を確認できませんでした。「再チェック」を選択してください。", "システム情報を取得できませんでした。")
				with { Efs = Readiness.Efs };
		}
		finally
		{
			Operation = WorkflowOperation.Idle;
		}
	}

	[RelayCommand(CanExecute = nameof(CanSearchEfs))]
	private async Task SearchEfsAsync()
	{
		if (!CanSearchEfs())
		{
			return;
		}

		using var cancellation = new CancellationTokenSource();
		_efsSearchCancellation = cancellation;
		IsSearchingEfs = true;
		Readiness = Readiness with { Efs = new(CheckState.Unknown, "EFS 暗号化ファイルを検索しています。") };
		try
		{
			_efsSearchTask = readinessService.CheckEfsAsync(cancellation.Token);
			ApplyEfsSearchResult(await _efsSearchTask);
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			ApplyEfsSearchResult(new(CheckState.Unknown, "EFS 暗号化ファイルの検索を中断しました。検索結果は確認不能です。"));
		}
		catch (Exception error)
		{
			logger.LogWarning(error, "Could not refresh the EFS status.");
			ApplyEfsSearchResult(new(CheckState.Unknown, "EFS 暗号化ファイルの状態を確認できませんでした。再検索してください。"));
		}
		finally
		{
			_efsSearchTask = null;
			_efsSearchCancellation = null;
			IsSearchingEfs = false;
		}
	}

	[RelayCommand(CanExecute = nameof(CanCancelEfsSearch))]
	private void CancelEfsSearch()
	{
		if (!CanCancelEfsSearch() || _efsSearchCancellation is not { } cancellation)
		{
			return;
		}

		Readiness = Readiness with { Efs = new(CheckState.Unknown, "EFS 暗号化ファイルの検索を中断しています。") };
		cancellation.Cancel();
		OnPropertyChanged(nameof(StatusMessage));
		CancelEfsSearchCommand.NotifyCanExecuteChanged();
	}

	internal void StopEfsSearch()
	{
		try
		{
			_efsSearchCancellation?.Cancel();
			// Wait for process cleanup, without waiting for a continuation on the closing UI thread.
			_efsSearchTask?.GetAwaiter().GetResult();
		}
		catch (OperationCanceledException) { }
		catch (Exception error)
		{
			logger.LogWarning(error, "Could not stop the EFS search during shutdown.");
		}
	}

	private void ApplyEfsSearchResult(CheckResult status)
	{
		if (status.State == CheckState.Confirmed)
		{
			_lastDetectedEfs = null;
		}
		else if (status.State == CheckState.NeedsAction)
		{
			_lastDetectedEfs = status;
		}
		else if (_lastDetectedEfs is { } detected)
		{
			// An incomplete rescan cannot establish that previously detected files are decrypted.
			status = status with { Detail = $"{status.Detail}{Environment.NewLine}前回の検索結果:{Environment.NewLine}{detected.Detail}" };
		}

		Readiness = Readiness with { Efs = status };
	}

	[RelayCommand(CanExecute = nameof(CanRun))]
	private async Task RunAsync()
	{
		if (!CanRun())
		{
			return;
		}

		Operation = WorkflowOperation.CheckingReadiness;
		ReadinessActionError = null;
		try
		{
			await RefreshRequiredReadinessAsync();
			if (!ChecksConfirmed || !BackupConfirmed)
			{
				return;
			}

			using var credentials = confirmSysprep();
			if (credentials is null)
			{
				return;
			}

			// The operator may change Windows settings while the confirmation dialog is open.
			await RefreshRequiredReadinessAsync();
			if (!ChecksConfirmed || !BackupConfirmed)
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

			var result = await workflow.RunSysprepAsync(credentials);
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
		catch (Exception error)
		{
			logger.LogError(error, "Sysprep execution failed before a result could be returned.");
			ResultMessage = "Sysprep の実行結果を取得できませんでした。";
			Outcome = WorkflowOutcome.SysprepFailed;
		}
		finally
		{
			Operation = WorkflowOperation.Idle;
		}
	}

	private async Task RefreshRequiredReadinessAsync()
	{
		var previousEfs = Readiness.Efs;
		try
		{
			var latest = await readinessService.CheckRequiredReadinessAsync(previousEfs);
			var update = latest.WindowsUpdate;
			// Preserve the previous optional update search, but use the newly read reboot indicators.
			if (update.AllowsExecution && Readiness.WindowsUpdate.OptionalNotice is { } optionalNotice)
			{
				update = update with
				{
					State = CheckState.Notice,
					Detail = string.IsNullOrEmpty(update.Detail) ? optionalNotice : $"{update.Detail}{Environment.NewLine}{optionalNotice}",
					OptionalNotice = optionalNotice
				};
			}
			Readiness = Readiness with { Store = latest.Store, WindowsUpdate = update, Network = latest.Network, BitLocker = latest.BitLocker, Efs = latest.Efs };
		}
		catch (Exception error)
		{
			logger.LogWarning(error, "Could not refresh the required checks before starting Sysprep.");
			var unavailable = Unavailable("実行直前の状態を確認できませんでした。「再チェック」を選択してください。", Readiness.SystemInfo);
			Readiness = unavailable with { RecycleBin = Readiness.RecycleBin, Efs = previousEfs };
		}
	}

	private void ShowSysprepFailure(SysprepResult result)
	{
		if (result.Package is not { } package || string.IsNullOrWhiteSpace(package.FullName))
		{
			if (result.Started)
			{
				ResultMessage += $"{Environment.NewLine}今回の実行ログから原因パッケージを特定できませんでした。";
			}
		}
		else
		{
			RemovalTarget = package;
			if (_repairedPackages.Contains(package.FullName))
			{
				ResultMessage += $"{Environment.NewLine}修復済みのパッケージで同じ問題が再発しました。";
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
				if (repair.TargetFound)
				{
					_repairedPackages.Add(package.FullName);
				}

				RemovalTarget = null;
				Outcome = repair.TargetFound ? WorkflowOutcome.PackageRemoved : WorkflowOutcome.PackageNotFound;
			}
			else
			{
				Outcome = WorkflowOutcome.RepairFailed;
			}
		}
		catch (Exception error)
		{
			logger.LogError(error, "Appx package removal failed before a result could be returned.");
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
		return new(systemInfo, unknown, unknown, unknown, unknown,
				new(CheckState.NotChecked, "未検索（任意）。「検索」で確認できます。"), unknown);
	}
}

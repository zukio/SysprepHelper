using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using System.Security.Principal;
using SysprepHelper.Models;
using SysprepHelper.Services;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class WindowsReadinessTests
{
    [Fact]
    public async Task UpdateFailureDoesNotAffectOtherReadinessChecks()
    {
        var components = new FailingUpdateReadinessComponents();
        var service = new WindowsReadinessService(
            components, components, components, components, components, components, components, NullLogger<WindowsReadinessService>.Instance);

        var result = await service.CheckReadinessAsync(new(CheckState.NotChecked));

        Assert.Equal("Test Windows", result.SystemInfo);
        Assert.Equal(CheckState.Confirmed, result.Store.State);
        Assert.Equal(CheckState.Unknown, result.WindowsUpdate.State);
        Assert.Contains("Windows Update", result.WindowsUpdate.Detail);
        Assert.Equal(CheckState.Confirmed, result.Network.State);
        Assert.Equal(CheckState.Confirmed, result.BitLocker.State);
        Assert.Equal(CheckState.Confirmed, result.RecycleBin.State);
    }

    [Fact]
    public async Task RecycleBinReadFailureDoesNotAffectRequiredChecksOrPreflight()
    {
        var components = new FailingUpdateReadinessComponents { FailUpdates = false, FailRecycleBin = true };
        var service = new WindowsReadinessService(components, components, components, components, components, components, components,
            NullLogger<WindowsReadinessService>.Instance);

        var result = await service.CheckReadinessAsync(new(CheckState.NotChecked));
        Assert.Equal(CheckState.Unknown, result.RecycleBin.State);
        Assert.Contains("ゴミ箱", result.RecycleBin.Detail);
        Assert.Equal(CheckState.Confirmed, result.Store.State);
        Assert.Equal(CheckState.Confirmed, result.WindowsUpdate.State);
        Assert.Equal(CheckState.Confirmed, result.Network.State);

        var required = await service.CheckRequiredReadinessAsync(new(CheckState.NotChecked));
        Assert.Equal(CheckState.Confirmed, required.Store.State);
        Assert.Equal(CheckState.Confirmed, required.WindowsUpdate.State);
        Assert.Equal(CheckState.Confirmed, required.Network.State);
        Assert.Equal(CheckState.Confirmed, required.BitLocker.State);
        Assert.Equal(1, components.RecycleBinReadCount);
    }

    [Fact]
    public async Task BitLockerReadFailureIsUnknownWithoutAffectingOtherChecksAndIsRecheckedBeforeExecution()
    {
        var components = new FailingUpdateReadinessComponents { FailUpdates = false, FailBitLocker = true };
        var service = new WindowsReadinessService(components, components, components, components, components, components, components,
            NullLogger<WindowsReadinessService>.Instance);

        var result = await service.CheckReadinessAsync(new(CheckState.NotChecked));
        Assert.Equal(CheckState.Unknown, result.BitLocker.State);
        Assert.Equal(CheckState.Confirmed, result.Store.State);
        Assert.Equal(CheckState.Confirmed, result.WindowsUpdate.State);
        Assert.Equal(CheckState.Confirmed, result.Network.State);
        Assert.Equal(CheckState.Confirmed, result.RecycleBin.State);

        var required = await service.CheckRequiredReadinessAsync(new(CheckState.NotChecked));
        Assert.Equal(CheckState.Unknown, required.BitLocker.State);
        Assert.Equal(2, components.BitLockerReadCount);
    }

    [Fact]
    public async Task ReadinessChecksDoNotStartOrWaitForEfsSearch()
    {
        var pending = new TaskCompletionSource<CheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var components = new FailingUpdateReadinessComponents { FailUpdates = false, ReadEfs = () => pending.Task };
        var service = new WindowsReadinessService(components, components, components, components, components, components, components,
            NullLogger<WindowsReadinessService>.Instance);

        var unsearched = new CheckResult(CheckState.NotChecked);
        var full = await service.CheckReadinessAsync(unsearched);
        Assert.Same(unsearched, full.Efs);
        Assert.Equal(0, components.EfsReadCount);
        Assert.Equal(1, components.BitLockerReadCount);

        var required = await service.CheckRequiredReadinessAsync(unsearched);
        Assert.Same(unsearched, required.Efs);
        Assert.Equal(0, components.EfsReadCount);
        Assert.Equal(2, components.BitLockerReadCount);

        using var cancellation = new CancellationTokenSource();
        var manual = service.CheckEfsAsync(cancellation.Token);
        Assert.False(manual.IsCompleted);
        Assert.Equal(1, components.EfsReadCount);
        Assert.Equal(cancellation.Token, components.EfsCancellationToken);
        pending.SetResult(new(CheckState.Confirmed));
        Assert.Equal(CheckState.Confirmed, (await manual).State);
    }

    [Fact]
    public async Task RequiredChecksBeforeConfirmationAndLaunchPreserveEfsResult()
    {
        var components = new FailingUpdateReadinessComponents { FailUpdates = false };
        var service = new WindowsReadinessService(components, components, components, components, components, components, components,
            NullLogger<WindowsReadinessService>.Instance);
        var previous = new CheckResult(CheckState.NeedsAction, "EFS test");

        var beforeConfirmation = await service.CheckRequiredReadinessAsync(previous);
        Assert.Same(previous, beforeConfirmation.Efs);
        Assert.Equal(0, components.EfsReadCount);
        Assert.Equal(1, components.BitLockerReadCount);

        var beforeLaunch = await service.CheckRequiredReadinessAsync(previous);
        Assert.Same(previous, beforeLaunch.Efs);
        Assert.Equal(0, components.EfsReadCount);
        Assert.Equal(2, components.BitLockerReadCount);
    }

    [Fact]
    public async Task InterruptedEfsSearchIsUnknown()
    {
        var components = new FailingUpdateReadinessComponents
        {
            ReadEfs = () => Task.FromCanceled<CheckResult>(new CancellationToken(canceled: true))
        };
        var service = new WindowsReadinessService(components, components, components, components, components, components, components,
            NullLogger<WindowsReadinessService>.Instance);

        Assert.Equal(CheckState.Unknown, (await service.CheckEfsAsync()).State);
    }

    [Theory]
    [InlineData(0L, nameof(CheckState.Confirmed))]
    [InlineData(3L, nameof(CheckState.Notice))]
    [InlineData(-1L, nameof(CheckState.Unknown))]
    public void RecycleBinItemCountDeterminesItsDisplayState(long count, string state)
    {
        var result = RecycleBinService.Evaluate(count);
        Assert.Equal(state, result.State.ToString());
        if (count > 0)
        {
            Assert.Contains($"{count} 件", result.Detail);
        }
    }

    [Theory]
    [InlineData("S-1-5-21-100-200-300-1001", "S-1-5-21-100-200-300-1001", true)]
    [InlineData("S-1-5-21-100-200-300-1001", "S-1-5-21-100-200-300-1002", false)]
    [InlineData("S-1-5-21-100-200-300-1001", "S-1-5-21-400-500-600-1001", false)]
    [InlineData(null, "S-1-5-21-100-200-300-1001", false)]
    [InlineData("S-1-5-21-100-200-300-1001", null, false)]
    [InlineData(null, null, false)]
    public void RecycleBinOperationsRequireMatchingSessionAndExecutionSids(string? sessionSid, string? executionSid, bool allowed)
    {
        var queries = 0;
        var deletions = 0;
        var service = new RecycleBinService(
            () => (sessionSid is null ? null : new SecurityIdentifier(sessionSid),
                   executionSid is null ? null : new SecurityIdentifier(executionSid)),
            () => { queries++; return 2; }, () => deletions++);

        var status = service.GetStatus();

        if (allowed)
        {
            Assert.Equal(CheckState.Notice, status.State);
            service.Empty();
        }
        else
        {
            Assert.Equal(CheckState.Unknown, status.State);
            Assert.Contains("ユーザー", status.Detail);
            var error = Assert.Throws<InvalidOperationException>(service.Empty);
            Assert.Equal(status.Detail, error.Message);
        }

        Assert.Equal(allowed ? 1 : 0, queries);
        Assert.Equal(allowed ? 1 : 0, deletions);
    }

    [Fact]
    public void RecycleBinRechecksOwnershipImmediatelyBeforeEmptying()
    {
        var session = new SecurityIdentifier("S-1-5-21-100-200-300-1001");
        var execution = session;
        var service = new RecycleBinService(() => (session, execution), () => 2,
            () => throw new InvalidOperationException("Native deletion should not be reached."));
        Assert.Equal(CheckState.Notice, service.GetStatus().State);

        execution = new SecurityIdentifier("S-1-5-21-100-200-300-1002");
        var result = Assert.Throws<InvalidOperationException>(service.Empty);

        Assert.Contains("異なります", result.Message);
        Assert.Equal(CheckState.Unknown, service.GetStatus().State);
    }

    [Fact]
    public void UnresolvableRecycleBinUserCannotQueryOrDelete()
    {
        var service = new RecycleBinService(() => throw new IdentityNotMappedException(),
            () => throw new InvalidOperationException("Native query should not be reached."),
            () => throw new InvalidOperationException("Native deletion should not be reached."));

        Assert.Equal(CheckState.Unknown, service.GetStatus().State);
        Assert.Contains("照合できませんでした", Assert.Throws<InvalidOperationException>(service.Empty).Message);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(4, false)]
    [InlineData("2", false)]
    [InlineData(2, true)]
    public void StoreRequiresTheConfiguredDword(object? value, bool confirmed)
    {
        var result = StoreAutoUpdateService.Evaluate(value);
        Assert.Equal(confirmed ? CheckState.Confirmed : CheckState.NeedsAction, result.State);
    }

    [Fact]
    public void StoreWritesAndClearsOnlyAutoDownloadInAnIsolatedRegistryKey()
    {
        var path = $@"Software\SysprepHelper.Tests.{Guid.NewGuid():N}";
        using var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        var service = new StoreAutoUpdateService(RegistryHive.CurrentUser, path);
        try
        {
            service.Clear();
            Assert.Null(user.OpenSubKey(path));
            Assert.Equal(CheckState.NeedsAction, service.GetStatus().State);
            service.Disable();
            Assert.Equal(CheckState.Confirmed, service.GetStatus().State);
            using var key = Assert.IsType<RegistryKey>(user.OpenSubKey(path, writable: true));
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("AutoDownload"));
            Assert.Equal(2, key.GetValue("AutoDownload"));
            key.SetValue("OtherSetting", 17, RegistryValueKind.DWord);

            service.Clear();
            service.Clear();

            Assert.Equal(CheckState.NeedsAction, service.GetStatus().State);
            using var remainingKey = Assert.IsType<RegistryKey>(user.OpenSubKey(path));
            Assert.Null(remainingKey.GetValue("AutoDownload"));
            Assert.Equal(17, remainingKey.GetValue("OtherSetting"));
        }
        finally
        {
            user.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(false, false, 0, nameof(CheckState.Confirmed), true)]
    [InlineData(false, false, 3, nameof(CheckState.Notice), true)]
    [InlineData(false, false, null, nameof(CheckState.Confirmed), true)]
    [InlineData(true, false, 3, nameof(CheckState.NeedsAction), false)]
    [InlineData(false, true, 3, nameof(CheckState.NeedsAction), false)]
    [InlineData(true, true, null, nameof(CheckState.NeedsAction), false)]
    [InlineData(null, false, null, nameof(CheckState.Unknown), false)]
    [InlineData(false, null, null, nameof(CheckState.Unknown), false)]
    [InlineData(null, true, null, nameof(CheckState.NeedsAction), false)]
    [InlineData(true, null, null, nameof(CheckState.NeedsAction), false)]
    public void WindowsUpdateSeparatesReadinessFromAdvisorySearch(
        bool? busy, bool? reboot, int? pendingUpdates, string expected, bool allowsExecution)
    {
        var result = WindowsUpdateService.Evaluate(busy, reboot, pendingUpdates);
        Assert.Equal(expected, result.State.ToString());
        Assert.Equal(allowsExecution, result.AllowsExecution);
        if (result.State == CheckState.Confirmed)
        {
            Assert.Empty(result.Detail);
        }
    }

    [Theory]
    [InlineData(true, false, false, false, nameof(CheckState.NeedsAction), "Windows Update Agent")]
    [InlineData(false, true, false, false, nameof(CheckState.NeedsAction), "RebootPending")]
    [InlineData(false, false, true, false, nameof(CheckState.NeedsAction), "Windows Update (RebootRequired)")]
    [InlineData(false, false, false, true, nameof(CheckState.Notice), "再起動を推奨")]
    [InlineData(false, null, false, true, nameof(CheckState.Unknown), "CBS RebootPending")]
    [InlineData(null, true, null, null, nameof(CheckState.NeedsAction), "RebootPending")]
    [InlineData(false, false, false, null, nameof(CheckState.Unknown), "PendingFileRenameOperations")]
    public void RebootIndicatorsAreEvaluatedIndependently(bool? wua, bool? cbs, bool? update, bool? rename, string state, string detail)
    {
        var result = WindowsUpdateService.Evaluate(false, wua, null, cbs, update, rename);
        Assert.Equal(state, result.State.ToString());
        Assert.Contains(detail, result.Detail);
    }

    [Fact]
    public void PendingRenameRegistryValueRequiresANonemptyMultiString()
    {
        Assert.False(WindowsUpdateService.EvaluatePendingFileRename(null));
        Assert.False(WindowsUpdateService.EvaluatePendingFileRename(Array.Empty<string>()));
        Assert.True(WindowsUpdateService.EvaluatePendingFileRename(new[] { @"\??\C:\file.tmp", "" }));
        Assert.Null(WindowsUpdateService.EvaluatePendingFileRename("invalid type"));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0x20 | 0x200, false)]
    [InlineData(0x40, true)]
    [InlineData(0x20 | 0x400, true)]
    public void NetworkChecksInternetFlagsForBothProtocols(int connectivity, bool internet)
    {
        var result = NetworkConnectivityService.Evaluate(connectivity);
        Assert.Equal(internet ? CheckState.NeedsAction : CheckState.Confirmed, result.State);
    }

    [Fact]
    public void Windows11DescriptionPreservesEditionAndActualBuild()
    {
        var description = WindowsSystemInfoService.FormatDescription("Windows 10 Pro", "25H2", 26200, 1234);
        Assert.Equal("Windows 11 Pro 25H2（ビルド 26200.1234）", description);
    }

    private sealed class FailingUpdateReadinessComponents :
        IWindowsSystemInfoService, IStoreAutoUpdateService, IWindowsUpdateService, INetworkConnectivityService,
        IBitLockerService, IEfsService, IRecycleBinService
    {
        public bool FailUpdates { get; init; } = true;
        public bool FailRecycleBin { get; init; }
        public bool FailBitLocker { get; init; }
        public int RecycleBinReadCount { get; private set; }
        public int BitLockerReadCount { get; private set; }
        public int EfsReadCount { get; private set; }
        public CancellationToken EfsCancellationToken { get; private set; }
        public Func<Task<CheckResult>>? ReadEfs { get; init; }

        public string GetDescription() => "Test Windows";

        public CheckResult GetStatus() => new(CheckState.Confirmed);

        public CheckResult GetStatus(bool includePendingUpdates) => FailUpdates
            ? throw new InvalidOperationException() : new(CheckState.Confirmed);

        public Task<CheckResult> GetStatusAsync()
        {
            BitLockerReadCount++;
            return FailBitLocker ? Task.FromException<CheckResult>(new InvalidOperationException())
                : Task.FromResult(new CheckResult(CheckState.Confirmed));
        }

        Task<CheckResult> IEfsService.GetStatusAsync(CancellationToken cancellationToken)
        {
            EfsReadCount++;
            EfsCancellationToken = cancellationToken;
            return ReadEfs?.Invoke() ?? Task.FromResult(new CheckResult(CheckState.Confirmed));
        }

        public Task DisableAsync() => Task.CompletedTask;

        CheckResult IRecycleBinService.GetStatus()
        {
            RecycleBinReadCount++;
            return FailRecycleBin ? throw new InvalidOperationException() : new(CheckState.Confirmed);
        }

        public void Empty() { }

        public void Disable()
        {
        }

        public void Clear()
        {
        }

        public void OpenSettings()
        {
        }
    }
}

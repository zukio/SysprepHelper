namespace SysprepHelper.Models;

internal enum CheckState
{
    Unknown,
    NeedsAction,
    Confirmed,
    Notice,
    NotChecked
}

internal sealed record CheckResult(CheckState State, string Detail = "", int? Progress = null, string? OptionalNotice = null)
{
    public bool AllowsExecution => State is CheckState.Confirmed or CheckState.Notice;
}

internal sealed record ReadinessSnapshot(
    string SystemInfo, CheckResult Store, CheckResult WindowsUpdate, CheckResult Network, CheckResult BitLocker, CheckResult Efs, CheckResult RecycleBin);

internal sealed record RequiredReadinessSnapshot(CheckResult Store, CheckResult WindowsUpdate, CheckResult Network, CheckResult BitLocker, CheckResult Efs);

internal sealed record AppxPackage(string Name, string FullName);

internal sealed record SysprepResult(
    bool Succeeded, string Message, string Log, string? ErrorCode = null, AppxPackage? Package = null,
    bool Started = true, string? ProcessExitCode = null);

internal sealed record RepairResult(
    bool RemovalVerified,
    string Message,
    bool TargetFound = true,
    string? RepairMethod = null);

internal enum WorkflowOperation
{
    Idle,
    CheckingReadiness,
    RunningSysprep,
    RemovingPackage
}

internal enum WorkflowOutcome
{
    None,
    SysprepSucceeded,
    SysprepFailed,
    PackageRemoved,
    PackageNotFound,
    RepairFailed
}

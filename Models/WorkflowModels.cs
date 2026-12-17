namespace SysprepHelper.Models;

internal enum CheckState
{
    Unknown,
    NeedsAction,
    Confirmed,
    Notice
}

internal sealed record CheckResult(CheckState State, string Detail = "", bool IsAdvisory = false)
{
    public bool AllowsExecution => State is CheckState.Confirmed or CheckState.Notice
        || (State == CheckState.Unknown && IsAdvisory);
}

internal sealed record ReadinessSnapshot(
    string SystemInfo, CheckResult Store, CheckResult WindowsUpdate, CheckResult Network);

internal sealed record AppxPackage(string Name, string FullName);

internal sealed record SysprepResult(
    bool Succeeded, string Message, string Log, string? ErrorCode = null, AppxPackage? Package = null);

internal sealed record RepairResult(bool RemovalVerified, string Message);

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
    RepairFailed
}

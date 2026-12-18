using System.Diagnostics;
using System.Threading.Tasks;

namespace SysprepHelper.Services;

internal sealed record WindowsProcessResult(int ExitCode, string Output, string ErrorOutput = "");

internal interface IWindowsProcessRunner
{
    Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo);
}

internal sealed class WindowsProcessRunner : IWindowsProcessRunner
{
    public async Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo)
            ?? throw new System.InvalidOperationException("Windows did not start the requested process.");
        var output = startInfo.RedirectStandardOutput
            ? process.StandardOutput.ReadToEndAsync()
            : Task.FromResult("");
        var errors = startInfo.RedirectStandardError
            ? process.StandardError.ReadToEndAsync()
            : Task.FromResult("");
        await process.WaitForExitAsync();
        return new(process.ExitCode, await output, await errors);
    }
}

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace SysprepHelper.Services;

internal sealed record WindowsProcessResult(int ExitCode, string Output, string ErrorOutput = "", bool WasCanceled = false);

internal interface IWindowsProcessRunner
{
    Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken = default);
}

internal sealed class WindowsProcessRunner : IWindowsProcessRunner
{
    public async Task<WindowsProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Windows did not start the requested process.");
        var output = startInfo.RedirectStandardOutput
            ? process.StandardOutput.ReadToEndAsync()
            : Task.FromResult("");
        var errors = startInfo.RedirectStandardError
            ? process.StandardError.ReadToEndAsync()
            : Task.FromResult("");
        var canceled = false;
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            canceled = true;
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException) when (process.HasExited) { }
            catch (Win32Exception) when (process.HasExited) { }

            await process.WaitForExitAsync().ConfigureAwait(false);
        }

        return new(process.ExitCode, await output.ConfigureAwait(false), await errors.ConfigureAwait(false), canceled);
    }
}

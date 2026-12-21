using SysprepHelper.Resources;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IBitLockerService
{
    Task<CheckResult> GetStatusAsync();
    Task DisableAsync();
}

internal sealed class BitLockerService(SysprepPaths paths, IWindowsProcessRunner processes) : IBitLockerService
{
    private const string StatusScript = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        $volumes = @(Get-BitLockerVolume -MountPoint $env:SYSPREPHELPER_OS_VOLUME -ErrorAction Stop -WarningAction SilentlyContinue)
        if ($volumes.Count -ne 1) { exit 1 }
        $volume = $volumes[0]
        [pscustomobject]@{
            MountPoint = [string]$volume.MountPoint
            VolumeStatus = [string]$volume.VolumeStatus
            EncryptionPercentage = $volume.EncryptionPercentage
        } | ConvertTo-Json -Compress
        """;

    private const string DisableScript = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        Disable-BitLocker -MountPoint $env:SYSPREPHELPER_OS_VOLUME -Confirm:$false -ErrorAction Stop | Out-Null
        """;

    public async Task<CheckResult> GetStatusAsync()
    {
        var mountPoint = Path.GetPathRoot(paths.SystemDirectory)?.TrimEnd('\\', '/');
        if (string.IsNullOrEmpty(mountPoint))
        {
            return Unknown();
        }

        var process = await processes.RunAsync(CreateStartInfo(mountPoint, StatusScript));
        if (process.ExitCode != 0 || !string.IsNullOrWhiteSpace(process.ErrorOutput))
        {
            return new(CheckState.Unknown, Strings.Format(Strings.BitLockerExitError, process.ExitCode));
        }

        try
        {
            var volume = JsonSerializer.Deserialize<VolumeInfo>(process.Output);
            if (volume is null || !string.Equals(volume.MountPoint?.TrimEnd('\\', '/'), mountPoint, StringComparison.OrdinalIgnoreCase))
            {
                return Unknown();
            }

            return Evaluate(volume.VolumeStatus, volume.EncryptionPercentage);
        }
        catch (JsonException)
        {
            return Unknown();
        }
    }

    public async Task DisableAsync()
    {
        var mountPoint = Path.GetPathRoot(paths.SystemDirectory)?.TrimEnd('\\', '/');
        if (string.IsNullOrEmpty(mountPoint))
        {
            throw new InvalidOperationException(Strings.OsVolumeUnknown);
        }

        var process = await processes.RunAsync(CreateStartInfo(mountPoint, DisableScript));
        if (process.ExitCode != 0 || !string.IsNullOrWhiteSpace(process.ErrorOutput))
        {
            throw new InvalidOperationException(Strings.Format(Strings.BitLockerDisableExitError, process.ExitCode));
        }
    }

    private ProcessStartInfo CreateStartInfo(string mountPoint, string script)
    {
        var start = new ProcessStartInfo(paths.PowerShell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand",
                     Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["SYSPREPHELPER_OS_VOLUME"] = mountPoint;
        return start;
    }

    internal static CheckResult Evaluate(string? volumeStatus, int? encryptionPercentage)
    {
        if (string.IsNullOrWhiteSpace(volumeStatus) || string.Equals(volumeStatus, "Unknown", StringComparison.OrdinalIgnoreCase)
            || encryptionPercentage is null or < 0 or > 100)
        {
            return Unknown();
        }

        if (string.Equals(volumeStatus, "DecryptionInProgress", StringComparison.OrdinalIgnoreCase))
        {
            return new(CheckState.NeedsAction, Strings.Format(Strings.DecryptionProgress, 100 - encryptionPercentage.Value),
                Progress: 100 - encryptionPercentage.Value);
        }

        return string.Equals(volumeStatus, "FullyDecrypted", StringComparison.OrdinalIgnoreCase) && encryptionPercentage == 0
            ? new(CheckState.Confirmed)
            : new(CheckState.NeedsAction, Strings.Format(Strings.VolumeEncrypted, volumeStatus, encryptionPercentage));
    }

    private static CheckResult Unknown() => new(CheckState.Unknown,
        Strings.BitLockerUnknown);

    private sealed record VolumeInfo(string? MountPoint, string? VolumeStatus, int? EncryptionPercentage);
}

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
            return new(CheckState.Unknown, $"BitLocker の状態を取得できませんでした（終了コード: 0x{process.ExitCode:X8}）。Windows の暗号化設定を確認し、再チェックしてください。");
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
            throw new InvalidOperationException("Windows のボリュームを特定できませんでした。");
        }

        var process = await processes.RunAsync(CreateStartInfo(mountPoint, DisableScript));
        if (process.ExitCode != 0 || !string.IsNullOrWhiteSpace(process.ErrorOutput))
        {
            throw new InvalidOperationException($"BitLocker の暗号化解除を開始できませんでした（終了コード: 0x{process.ExitCode:X8}）。");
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
            return new(CheckState.NeedsAction, $"Windows のボリュームを復号しています（復号進捗 {100 - encryptionPercentage.Value}%）。",
                Progress: 100 - encryptionPercentage.Value);
        }

        return string.Equals(volumeStatus, "FullyDecrypted", StringComparison.OrdinalIgnoreCase) && encryptionPercentage == 0
            ? new(CheckState.Confirmed)
            : new(CheckState.NeedsAction, $"Windows のボリュームが完全に復号されていません（{volumeStatus}、暗号化率 {encryptionPercentage}%）。BitLocker またはデバイスの暗号化を解除し、復号完了後に再チェックしてください。");
    }

    private static CheckResult Unknown() => new(CheckState.Unknown,
        "BitLocker の状態を確認できませんでした。Windows の暗号化設定を確認し、再チェックしてください。");

    private sealed record VolumeInfo(string? MountPoint, string? VolumeStatus, int? EncryptionPercentage);
}

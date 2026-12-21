using SysprepHelper.Resources;
using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IAppxRepairService
{
    Task<RepairResult> RemoveAsync(AppxPackage package);
}

internal sealed class AppxRepairService(
    SysprepPaths paths,
    IWindowsProcessRunner processes,
    ILogger<AppxRepairService> logger) : IAppxRepairService
{
    private const string Method = "Remove-AppxPackage -AllUsers / Remove-AppxProvisionedPackage -Online（完全名一致）";

    // The log-derived identity is passed as data. Never substitute a family name or a bundle parent.
    private const string Script = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        $target = $env:SYSPREPHELPER_PACKAGE_FULL_NAME

        function Get-RegisteredTarget {
            Get-AppxPackage -AllUsers -PackageTypeFilter Main,Framework,Resource,Bundle,Optional |
                Where-Object { [string]::Equals($_.PackageFullName, $target, [StringComparison]::OrdinalIgnoreCase) }
        }

        function Get-ProvisionedTarget {
            Get-AppxProvisionedPackage -Online |
                Where-Object { [string]::Equals($_.PackageName, $target, [StringComparison]::OrdinalIgnoreCase) }
        }

        function Repair-Target([scriptblock]$inventory, [scriptblock]$remove) {
            $step = 'INVENTORY_FAILED'
            try {
                if (@(& $inventory).Count -eq 0) { return 'NOT_FOUND' }
                $step = 'REMOVE_FAILED'
                & $remove | Out-Null
                $step = 'VERIFY_FAILED'
                if (@(& $inventory).Count -gt 0) { return 'REMAINS' }
                return 'REMOVED'
            } catch {
                return $step + ':' + $_.Exception.HResult.ToString('X8')
            }
        }

        $registered = Repair-Target { Get-RegisteredTarget } {
            Remove-AppxPackage -Package $target -AllUsers -Confirm:$false
        }
        $provisioned = Repair-Target { Get-ProvisionedTarget } {
            Remove-AppxProvisionedPackage -Online -PackageName $target
        }
        [Console]::WriteLine('REGISTERED:' + $registered)
        [Console]::WriteLine('PROVISIONED:' + $provisioned)
        if ($registered -in 'NOT_FOUND','REMOVED' -and $provisioned -in 'NOT_FOUND','REMOVED') { exit 0 }
        exit 1
        """;

    public async Task<RepairResult> RemoveAsync(AppxPackage package)
    {
        var start = new ProcessStartInfo(paths.PowerShell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand",
                     Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)) })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["SYSPREPHELPER_PACKAGE_FULL_NAME"] = package.FullName;
        WindowsProcessResult result;
        try
        {
            result = await processes.RunAsync(start);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or System.IO.IOException
            or System.UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogWarning(error, "Appx repair process could not be started or observed (0x{ErrorCode:X8}).",
                error.HResult);
            return new(false, Strings.Format(Strings.PowerShellRemovalFailed, error.HResult),
                RepairMethod: Method);
        }

        var registered = ReadOutcome(result.Output, "REGISTERED:", Strings.RegistrationRemoved);
        var provisioned = ReadOutcome(result.Output, "PROVISIONED:", Strings.ProvisioningRemoved);
        return new(result.ExitCode == 0 && registered.Verified && provisioned.Verified,
            Strings.Format(Strings.RemovalReport, registered.Message, Environment.NewLine, provisioned.Message),
            TargetFound: registered.Status != "NOT_FOUND" || provisioned.Status != "NOT_FOUND",
            RepairMethod: Method);
    }

    private static (string Status, bool Verified, string Message) ReadOutcome(string output, string prefix, string completed)
    {
        var lines = output.Split('\n', StringSplitOptions.TrimEntries);
        var response = Array.Find(lines, line => line.StartsWith(prefix, StringComparison.Ordinal));
        var parts = (response is null ? "" : response[prefix.Length..]).Split(':');
        var status = parts[0];
        var message = status switch
        {
            "NOT_FOUND" => Strings.TargetNotFound,
            "REMOVED" => completed,
            "INVENTORY_FAILED" => Strings.InventoryFailed,
            "REMOVE_FAILED" => Strings.RemoveFailed,
            "VERIFY_FAILED" => Strings.VerifyFailed,
            "REMAINS" => Strings.TargetRemains,
            _ => Strings.UnknownRemovalResult
        };
        if (parts.Length == 2 && parts[1].Length == 8 && uint.TryParse(parts[1],
            System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var code))
        {
            message += Strings.Format(Strings.HexErrorSuffix, code);
        }

        return (status, status is "NOT_FOUND" or "REMOVED", message);
    }
}

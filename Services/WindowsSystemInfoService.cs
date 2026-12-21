using SysprepHelper.Resources;
using System;
using Microsoft.Win32;

namespace SysprepHelper.Services;

internal interface IWindowsSystemInfoService
{
    string GetDescription();
}

internal sealed class WindowsSystemInfoService : IWindowsSystemInfoService
{
    public string GetDescription()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var version = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return FormatDescription(
            version?.GetValue("ProductName") as string,
            version?.GetValue("DisplayVersion") as string,
            Environment.OSVersion.Version.Build,
            version?.GetValue("UBR") as int?);
    }

    internal static string FormatDescription(string? productName, string? displayVersion, int build, int? revision)
    {
        var edition = string.IsNullOrWhiteSpace(productName) ? Strings.EditionUnknown : productName;
        // The Windows 11 registry may still report a Windows 10 product name.
        const string windows10 = "Windows 10";
        if (build >= 22000 && edition.StartsWith(windows10, StringComparison.OrdinalIgnoreCase))
        {
            edition = "Windows 11" + edition[windows10.Length..];
        }

        var version = string.IsNullOrWhiteSpace(displayVersion) ? Strings.VersionUnknown : displayVersion;
        var buildNumber = revision is int value ? $"{build}.{value}" : $"{build}";
        return Strings.Format(Strings.SystemDescription, edition, version, buildNumber);
    }
}

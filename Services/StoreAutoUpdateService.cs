using SysprepHelper.Resources;
using System;
using Microsoft.Win32;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IStoreAutoUpdateService
{
    CheckResult GetStatus();
    void Disable();
    void Clear();
}

internal sealed class StoreAutoUpdateService : IStoreAutoUpdateService
{
    private const string PolicyPath = @"SOFTWARE\Policies\Microsoft\WindowsStore";
    private const string PolicyName = "AutoDownload";
    private const int Disabled = 2;
    private readonly RegistryHive _hive;
    private readonly string _policyPath;

    public StoreAutoUpdateService() : this(RegistryHive.LocalMachine, PolicyPath)
    {
    }

    internal StoreAutoUpdateService(RegistryHive hive, string policyPath)
    {
        _hive = hive;
        _policyPath = policyPath;
    }

    public CheckResult GetStatus()
    {
        using var hive = RegistryKey.OpenBaseKey(_hive, RegistryView.Registry64);
        using var policy = hive.OpenSubKey(_policyPath);
        return Evaluate(policy?.GetValue(PolicyName));
    }

    public void Disable()
    {
        using var hive = RegistryKey.OpenBaseKey(_hive, RegistryView.Registry64);
        using var policy = hive.CreateSubKey(_policyPath)
            ?? throw new InvalidOperationException("The Store policy key could not be opened.");
        policy.SetValue(PolicyName, Disabled, RegistryValueKind.DWord);
    }

    public void Clear()
    {
        using var hive = RegistryKey.OpenBaseKey(_hive, RegistryView.Registry64);
        using var policy = hive.OpenSubKey(_policyPath, writable: true);
        policy?.DeleteValue(PolicyName, throwOnMissingValue: false);
    }

    internal static CheckResult Evaluate(object? value) => value switch
    {
        Disabled => new(CheckState.Confirmed),
        null => new(CheckState.NeedsAction, Strings.StorePolicyMissing),
        _ => new(CheckState.NeedsAction, Strings.StorePolicyNotApplied)
    };
}

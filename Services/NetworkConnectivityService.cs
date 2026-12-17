using System;
using System.Diagnostics;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface INetworkConnectivityService
{
    CheckResult GetStatus();
    void OpenSettings();
}

internal sealed class NetworkConnectivityService : INetworkConnectivityService
{
    private static readonly Guid NetworkListManagerClass = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
    private const int Ipv4Internet = 0x40;
    private const int Ipv6Internet = 0x400;

    public CheckResult GetStatus()
    {
        var type = Type.GetTypeFromCLSID(NetworkListManagerClass, throwOnError: true)!;
        var connectivity = ComDispatch.Read<int>(type, instance => (int)instance.GetConnectivity());
        return Evaluate(connectivity);
    }

    public void OpenSettings()
    {
        using var launch = Process.Start(new ProcessStartInfo("ms-settings:network-status") { UseShellExecute = true });
    }

    internal static CheckResult Evaluate(int connectivity) => (connectivity & (Ipv4Internet | Ipv6Internet)) != 0
        ? new(CheckState.NeedsAction, "インターネットに接続しています。「接続設定」で有線 LAN・Wi-Fi の状態を確認し、切断後に再チェックしてください。")
        : new(CheckState.Confirmed);
}

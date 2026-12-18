using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IRecycleBinService
{
    CheckResult GetStatus();
    void Empty();
}

internal sealed class RecycleBinService(
    Func<(SecurityIdentifier? Session, SecurityIdentifier? Execution)> getUserSids,
    Func<long> queryItemCount,
    Action emptyRecycleBin) : IRecycleBinService
{
    private const int Abort = unchecked((int)0x80004004);
    private const int Cancelled = unchecked((int)0x800704C7);

    public RecycleBinService() : this(GetUserSids, QueryItemCount, EmptyNative) { }

    public CheckResult GetStatus()
    {
        var warning = GetOwnershipWarning();
        return warning is null ? Evaluate(queryItemCount()) : new(CheckState.Unknown, warning);
    }

    public void Empty()
    {
        // Recheck immediately before the Shell call, even if the previous UI check succeeded.
        var warning = GetOwnershipWarning();
        if (warning is not null)
        {
            throw new InvalidOperationException(warning);
        }

        emptyRecycleBin();
    }

    private string? GetOwnershipWarning()
    {
        const string unknown = "サインイン中のユーザーと実行ユーザーを照合できませんでした。エクスプローラーでゴミ箱を確認してください。";
        try
        {
            var (session, execution) = getUserSids();
            if (session is null || execution is null)
            {
                return unknown;
            }

            return session.Equals(execution) ? null
                : "サインイン中のユーザーと実行ユーザーが異なります。サインイン中のユーザーでエクスプローラーからゴミ箱を確認してください。";
        }
        catch (SystemException)
        {
            return unknown;
        }
    }

    private static (SecurityIdentifier? Session, SecurityIdentifier? Execution) GetUserSids()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return (WindowsSessionUser.GetUserSid(), identity.User);
    }

    private static long QueryItemCount()
    {
        var info = new RecycleBinInfo { Size = (uint)Marshal.SizeOf<RecycleBinInfo>() };
        var result = SHQueryRecycleBinW(null, ref info);
        if (result != 0)
        {
            throw new COMException("Could not query the Recycle Bin.", result);
        }

        return info.ItemCount;
    }

    private static void EmptyNative()
    {
        // Preserve the Windows Shell's standard deletion confirmation and progress UI.
        var result = SHEmptyRecycleBinW(IntPtr.Zero, null, 0);
        if (result != 0 && result != Abort && result != Cancelled)
        {
            throw new COMException("Could not empty the Recycle Bin.", result);
        }
    }

    internal static CheckResult Evaluate(long itemCount) => itemCount switch
    {
        0 => new(CheckState.Confirmed),
        > 0 => new(CheckState.Notice, $"ゴミ箱に {itemCount} 件の項目があります。"),
        _ => new(CheckState.Unknown, "ゴミ箱の状態を確認できませんでした。再チェックしてください。")
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleBinInfo
    {
        public uint Size;
        public long TotalBytes;
        public long ItemCount;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHQueryRecycleBinW(string? rootPath, ref RecycleBinInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHEmptyRecycleBinW(IntPtr owner, string? rootPath, uint flags);
}

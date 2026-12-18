using System;
using System.Runtime.InteropServices;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IRecycleBinService
{
    CheckResult GetStatus();
    void Empty();
}

internal sealed class RecycleBinService : IRecycleBinService
{
    private const int Abort = unchecked((int)0x80004004);
    private const int Cancelled = unchecked((int)0x800704C7);

    public CheckResult GetStatus()
    {
        var info = new RecycleBinInfo { Size = (uint)Marshal.SizeOf<RecycleBinInfo>() };
        var result = SHQueryRecycleBinW(null, ref info);
        if (result != 0)
        {
            throw new COMException("Could not query the Recycle Bin.", result);
        }

        return Evaluate(info.ItemCount);
    }

    public void Empty()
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

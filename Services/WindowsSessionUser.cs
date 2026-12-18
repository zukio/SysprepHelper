using System;
using System.Runtime.InteropServices;

namespace SysprepHelper.Services;

internal static class WindowsSessionUser
{
    private const int WtsCurrentSession = -1;
    private const int WtsUserName = 5;

    public static string GetUserName()
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, WtsCurrentSession, WtsUserName, out var buffer, out _))
        {
            return "";
        }

        try
        {
            return Marshal.PtrToStringUni(buffer) ?? "";
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    public static string? GetConfirmationMessage(string currentUserName, string userName)
    {
        if (string.IsNullOrWhiteSpace(currentUserName))
        {
            return "現在 Windows にサインインしているユーザーを確認できませんでした。";
        }

        return string.Equals(userName, currentUserName, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"現在のユーザー名「{currentUserName}」と、展開先のユーザー名「{userName}」が異なります。";
    }

    [DllImport("wtsapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int informationClass,
        out IntPtr buffer, out uint bytesReturned);

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    private static extern void WTSFreeMemory(IntPtr memory);
}

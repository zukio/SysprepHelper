using SysprepHelper.Resources;
using System;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace SysprepHelper.Services;

internal static class WindowsSessionUser
{
    private const int WtsCurrentSession = -1;
    private const int WtsUserName = 5;
    private const int WtsDomainName = 7;

    public static string GetUserName() => ReadSessionInformation(WtsUserName) ?? "";

    public static SecurityIdentifier? GetUserSid()
    {
        var userName = GetUserName();
        var domain = ReadSessionInformation(WtsDomainName);
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(domain))
        {
            return null;
        }

        return (SecurityIdentifier)new NTAccount(domain, userName).Translate(typeof(SecurityIdentifier));
    }

    private static string? ReadSessionInformation(int informationClass)
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, WtsCurrentSession, informationClass, out var buffer, out _))
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(buffer);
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
            return Strings.SessionUserUnknown;
        }

        return string.Equals(userName, currentUserName, StringComparison.OrdinalIgnoreCase)
            ? null
            : Strings.Format(Strings.SessionUserDifferent, currentUserName, userName);
    }

    [DllImport("wtsapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int informationClass,
        out IntPtr buffer, out uint bytesReturned);

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    private static extern void WTSFreeMemory(IntPtr memory);
}

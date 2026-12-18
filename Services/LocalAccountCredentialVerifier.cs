using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32.SafeHandles;

namespace SysprepHelper.Services;

internal sealed record CurrentAccount(string UserName, string? Domain);

internal sealed class LocalAccountCredentialVerifier(Func<string, SecureString, int?> authenticate)
{
    private const int WtsCurrentSession = -1;
    private const int WtsUserName = 5;
    private const int WtsDomainName = 7;
    private const int Logon32LogonNetwork = 3;
    private const int Logon32ProviderDefault = 0;

    public LocalAccountCredentialVerifier() : this(AuthenticateLocalAccount) { }

    public static CurrentAccount GetCurrentAccount() =>
        new(ReadSessionInformation(WtsUserName) ?? "", ReadSessionInformation(WtsDomainName));

    public string? GetConfirmationMessage(CurrentAccount current, string userName, SecureString password)
    {
        if (string.IsNullOrWhiteSpace(current.UserName))
        {
            return "現在 Windows にサインインしているユーザーを確認できませんでした。";
        }

        if (!string.Equals(userName, current.UserName, StringComparison.OrdinalIgnoreCase))
        {
            return $"現在のユーザー名「{current.UserName}」と、展開先のユーザー名「{userName}」が異なります。";
        }

        if (!string.Equals(current.Domain, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
        {
            return "現在のユーザーがこの PC のローカルアカウントであることを確認できませんでした。";
        }

        var errorCode = authenticate(userName, password);
        return errorCode is int code
            ? $"入力された認証情報を Windows で確認できませんでした。\n{new Win32Exception(code).Message}（エラーコード: {code}）"
            : null;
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

    private static int? AuthenticateLocalAccount(string userName, SecureString password)
    {
        var buffer = Marshal.SecureStringToBSTR(password);
        try
        {
            // A dot selects the local account database. Network logon does not cache the credentials.
            var authenticated = LogonUserW(userName, ".", buffer, Logon32LogonNetwork, Logon32ProviderDefault, out var token);
            var errorCode = authenticated ? (int?)null : Marshal.GetLastWin32Error();
            token?.Dispose();
            return errorCode;
        }
        finally
        {
            Marshal.ZeroFreeBSTR(buffer);
        }
    }

    [DllImport("wtsapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int informationClass,
        out IntPtr buffer, out uint bytesReturned);

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LogonUserW(string userName, string domain, IntPtr password,
        int logonType, int logonProvider, out SafeAccessTokenHandle token);
}

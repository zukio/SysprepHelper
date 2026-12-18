using System;
using System.Runtime.InteropServices;
using System.Security;

namespace SysprepHelper.Models;

internal sealed class LocalAccountCredentials(string userName, SecureString password) : IDisposable
{
    public string UserName { get; } = userName;
    public SecureString Password { get; } = password;

    internal static bool PasswordsMatch(SecureString password, SecureString confirmation)
    {
        if (password.Length != confirmation.Length)
        {
            return false;
        }

        var first = Marshal.SecureStringToBSTR(password);
        var second = IntPtr.Zero;
        try
        {
            second = Marshal.SecureStringToBSTR(confirmation);
            for (var index = 0; index < password.Length; index++)
            {
                var offset = index * sizeof(char);
                if (Marshal.ReadInt16(first, offset) != Marshal.ReadInt16(second, offset))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            Marshal.ZeroFreeBSTR(first);
            if (second != IntPtr.Zero)
            {
                Marshal.ZeroFreeBSTR(second);
            }
        }
    }

    public void Dispose() => Password.Dispose();
}

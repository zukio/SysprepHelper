using System;
using System.Security;

namespace SysprepHelper.Models;

internal sealed class LocalAccountCredentials(string userName, SecureString password) : IDisposable
{
    public string UserName { get; } = userName;
    public SecureString Password { get; } = password;

    public void Dispose() => Password.Dispose();
}

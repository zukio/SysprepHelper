using System.Security;
using SysprepHelper.Models;

namespace SysprepHelper.Tests;

internal static class TestCredentials
{
    public const string UserName = "test-admin";
    public const string Password = "TEST-CREDENTIAL<&>";

    public static LocalAccountCredentials Create()
    {
        var secret = new SecureString();
        foreach (var character in Password)
        {
            secret.AppendChar(character);
        }

        secret.MakeReadOnly();
        return new(UserName, secret);
    }
}

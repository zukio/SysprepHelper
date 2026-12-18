using System.Security;
using SysprepHelper.Models;
using SysprepHelper.Services;
using Xunit;

namespace SysprepHelper.Tests;

public sealed class LocalAccountCredentialTests
{
    [Theory]
    [InlineData("Päss<&>漢字", "Päss<&>漢字", true)]
    [InlineData("Päss<&>漢字", "päss<&>漢字", false)]
    [InlineData("password", "password ", false)]
    [InlineData("password", "", false)]
    public void PasswordConfirmationComparesExactCharacters(string first, string second, bool matches)
    {
        using var password = Secure(first);
        using var confirmation = Secure(second);
        Assert.Equal(matches, LocalAccountCredentials.PasswordsMatch(password, confirmation));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("AnotherUser", true)]
    [InlineData(TestCredentials.UserName, false)]
    [InlineData("TEST-ADMIN", false)]
    public void CurrentUserNameComparisonRequiresConfirmationOnlyWhenDifferentOrUnknown(string currentName, bool warning)
    {
        Assert.Equal(warning, WindowsSessionUser.GetConfirmationMessage(currentName, TestCredentials.UserName) is not null);
    }

    private static SecureString Secure(string text)
    {
        var password = new SecureString();
        foreach (var character in text)
        {
            password.AppendChar(character);
        }

        return password;
    }
}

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
    [InlineData(null)]
    [InlineData(1326)] // Logon failure
    [InlineData(1385)] // Logon type not granted
    [InlineData(1909)] // Account locked out
    public void MatchingLocalUserIsAuthenticatedOnceAndUnverifiedCredentialsRequireConfirmation(int? error)
    {
        using var credentials = TestCredentials.Create();
        var attempts = 0;
        var verifier = new LocalAccountCredentialVerifier((name, password) =>
        {
            attempts++;
            Assert.Equal(credentials.UserName, name);
            Assert.Same(credentials.Password, password);
            return error;
        });
        var current = new CurrentAccount(credentials.UserName.ToUpperInvariant(), Environment.MachineName);

        var message = verifier.GetConfirmationMessage(current, credentials.UserName, credentials.Password);

        Assert.Equal(1, attempts);
        if (error is null)
        {
            Assert.Null(message);
        }
        else
        {
            Assert.Contains("確認できませんでした", message);
            Assert.Contains($"エラーコード: {error}", message);
            Assert.DoesNotContain(TestCredentials.Password, message);
        }
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("AnotherUser", null)]
    [InlineData(TestCredentials.UserName, null)]
    [InlineData(TestCredentials.UserName, "NonLocalDomain")]
    public void DifferentOrUnconfirmedCurrentAccountRequiresConfirmationWithoutLogon(string currentName, string? domain)
    {
        using var credentials = TestCredentials.Create();
        var verifier = new LocalAccountCredentialVerifier((_, _) => throw new InvalidOperationException());

        var message = verifier.GetConfirmationMessage(new CurrentAccount(currentName, domain),
            credentials.UserName, credentials.Password);

        Assert.NotNull(message);
    }

    [Fact]
    public void ChangingLocalUserNameDoesNotAttemptAuthentication()
    {
        using var credentials = TestCredentials.Create();
        var verifier = new LocalAccountCredentialVerifier((_, _) => throw new InvalidOperationException());

        var message = verifier.GetConfirmationMessage(new CurrentAccount("CurrentUser", Environment.MachineName),
            credentials.UserName, credentials.Password);

        Assert.Contains("異なります", message);
        Assert.Contains(credentials.UserName, message);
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

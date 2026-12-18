using System.Windows;
using SysprepHelper.Models;
using SysprepHelper.Services;

namespace SysprepHelper.Views;

public partial class SysprepConfirmationWindow : Window
{
    private readonly LocalAccountCredentialVerifier _verifier = new();
    private readonly CurrentAccount _currentAccount;

    public SysprepConfirmationWindow()
    {
        InitializeComponent();
        _currentAccount = LocalAccountCredentialVerifier.GetCurrentAccount();
        UserNameInput.Text = _currentAccount.UserName;
        Loaded += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(UserNameInput.Text))
            {
                UserNameInput.Focus();
            }
            else
            {
                PasswordInput.Focus();
            }
        };
    }

    internal LocalAccountCredentials? Credentials { get; private set; }

    private void OnInputChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || RunButton is null)
        {
            return;
        }

        using var password = PasswordInput.SecurePassword;
        using var confirmation = PasswordConfirmationInput.SecurePassword;
        var matches = LocalAccountCredentials.PasswordsMatch(password, confirmation);
        PasswordMismatchMessage.Visibility = confirmation.Length > 0 && !matches ? Visibility.Visible : Visibility.Collapsed;
        RunButton.IsEnabled = !string.IsNullOrWhiteSpace(UserNameInput.Text) && password.Length > 0 && matches;
    }

    private void OnRun(object sender, RoutedEventArgs e)
    {
        var userName = UserNameInput.Text.Trim();
        using var password = PasswordInput.SecurePassword;
        using var confirmation = PasswordConfirmationInput.SecurePassword;
        if (userName.Length == 0 || password.Length == 0 || !LocalAccountCredentials.PasswordsMatch(password, confirmation))
        {
            return;
        }

        var warning = _verifier.GetConfirmationMessage(_currentAccount, userName, password);
        if (warning is not null && MessageBox.Show(this,
            $"{warning}\n\n入力したユーザー名とパスワードで Sysprep を実行しますか？",
            "展開先の認証情報の確認", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        var captured = password.Copy();
        captured.MakeReadOnly();
        Credentials = new(userName, captured);
        DialogResult = true;
    }

    protected override void OnClosed(System.EventArgs e)
    {
        PasswordInput.Clear();
        PasswordConfirmationInput.Clear();
        base.OnClosed(e);
    }
}

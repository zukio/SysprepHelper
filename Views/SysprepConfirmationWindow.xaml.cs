using System.Windows;
using SysprepHelper.Models;
using SysprepHelper.Services;

namespace SysprepHelper.Views;

public partial class SysprepConfirmationWindow : Window
{
    private readonly WindowsPasswordPolicyService _passwordPolicy = new(new WindowsProcessRunner());
    private readonly string _currentUserName;
    private bool _checkingPolicy;
    private bool _closed;

    public SysprepConfirmationWindow()
    {
        InitializeComponent();
        _currentUserName = WindowsSessionUser.GetUserName();
        UserNameInput.Text = _currentUserName;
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
        if (!IsInitialized || RunButton is null || _checkingPolicy || _closed)
        {
            return;
        }

        using var password = PasswordInput.SecurePassword;
        using var confirmation = PasswordConfirmationInput.SecurePassword;
        var matches = LocalAccountCredentials.PasswordsMatch(password, confirmation);
        PasswordMismatchMessage.Visibility = confirmation.Length > 0 && !matches ? Visibility.Visible : Visibility.Collapsed;
        RunButton.IsEnabled = !string.IsNullOrWhiteSpace(UserNameInput.Text) && password.Length > 0 && matches;
    }

    private async void OnRun(object sender, RoutedEventArgs e)
    {
        var userName = UserNameInput.Text.Trim();
        using var password = PasswordInput.SecurePassword;
        using var confirmation = PasswordConfirmationInput.SecurePassword;
        if (_checkingPolicy || userName.Length == 0 || password.Length == 0 || !LocalAccountCredentials.PasswordsMatch(password, confirmation))
        {
            return;
        }

        _checkingPolicy = true;
        UserNameInput.IsEnabled = PasswordInput.IsEnabled = PasswordConfirmationInput.IsEnabled = RunButton.IsEnabled = false;
        RunButton.Content = "確認中…";
        WindowsPasswordPolicy policy;
        try
        {
            policy = await _passwordPolicy.ReadAsync();
        }
        finally
        {
            _checkingPolicy = false;
            if (!_closed)
            {
                UserNameInput.IsEnabled = PasswordInput.IsEnabled = PasswordConfirmationInput.IsEnabled = true;
                RunButton.Content = "実行";
                OnInputChanged(this, new RoutedEventArgs());
            }
        }

        if (_closed)
        {
            return;
        }

        var warning = policy.GetConfirmationMessage(userName, password);
        var userWarning = WindowsSessionUser.GetConfirmationMessage(_currentUserName, userName);
        if (userWarning is not null)
        {
            warning = warning is null ? userWarning : $"{userWarning}\n\n{warning}";
        }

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
        _closed = true;
        PasswordInput.Clear();
        PasswordConfirmationInput.Clear();
        base.OnClosed(e);
    }
}

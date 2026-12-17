using System.Windows;
using SysprepHelper.Models;

namespace SysprepHelper.Views;

public partial class SysprepConfirmationWindow : Window
{
    public SysprepConfirmationWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => UserNameInput.Focus();
    }

    internal LocalAccountCredentials? Credentials { get; private set; }

    private void OnInputChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || RunButton is null)
        {
            return;
        }

        using var password = PasswordInput.SecurePassword;
        RunButton.IsEnabled = !string.IsNullOrWhiteSpace(UserNameInput.Text) && password.Length > 0;
    }

    private void OnRun(object sender, RoutedEventArgs e)
    {
        var userName = UserNameInput.Text.Trim();
        using var password = PasswordInput.SecurePassword;
        if (userName.Length == 0 || password.Length == 0)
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
        base.OnClosed(e);
    }
}

using System.Windows;

namespace SysprepHelper.Views;

public partial class WarningConfirmationWindow : Window
{
    public WarningConfirmationWindow(string title, string message)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        Loaded += (_, _) => NoButton.Focus();
    }

    internal static bool Confirm(Window owner, string title, string message) =>
        new WarningConfirmationWindow(title, message) { Owner = owner }.ShowDialog() == true;

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}

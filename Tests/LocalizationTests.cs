using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using SysprepHelper.Models;
using SysprepHelper.Resources;
using SysprepHelper.Services;
using SysprepHelper.ViewModels;
using SysprepHelper.Views;
using Xunit;

namespace SysprepHelper.Tests;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("ja-JP", "ja-JP")]
    [InlineData("en-GB", "en-US")]
    [InlineData("zh-CN", "en-US")]
    [InlineData("ko-KR", "en-US")]
    public void WindowsDisplayLanguageSelectsSupportedCulture(string windowsLanguage, string expected)
    {
        Assert.Equal(expected, DisplayLanguage.Select(CultureInfo.GetCultureInfo(windowsLanguage), []).Name);
    }

    [Fact]
    public void LanguageOverrideIsDebugOnly()
    {
        var selected = DisplayLanguage.Select(CultureInfo.GetCultureInfo("ja-JP"), ["--lang", "en-US"]);
#if DEBUG
        Assert.Equal("en-US", selected.Name);
#else
        Assert.Equal("ja-JP", selected.Name);
#endif
    }

    [Fact]
    public void LocalizedViewsFitAndFallBack()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var language in new[] { "ja-JP", "en-US", "zh-CN", "ko-KR" })
                {
                    var windowsLanguage = CultureInfo.GetCultureInfo(language);
                    var selected = DisplayLanguage.Select(windowsLanguage, []);
#if DEBUG
                    selected = DisplayLanguage.Select(CultureInfo.GetCultureInfo("fr-FR"), ["--lang", language]);
                    Assert.Equal(selected, DisplayLanguage.Select(CultureInfo.GetCultureInfo("fr-FR"), ["--lang=" + language]));
#endif
                    CultureInfo.CurrentUICulture = selected;
                    var japanese = language == "ja-JP";
                    Assert.Equal(japanese ? "ja-JP" : "en-US", selected.Name);
                    Assert.Equal(japanese ? "Sysprep チェックリスト" : "Sysprep Checklist", Strings.ChecklistTitle);
                    Assert.Equal(japanese ? "パスワード" : "Password", Strings.Password);

                    app.Resources.MergedDictionaries.Clear();
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/SysprepHelper;component/Resources/LightTheme.xaml")
                    });

                    var fake = new FakeWorkflow();
                    var vm = new MainViewModel(fake, fake, NullLogger<MainViewModel>.Instance, () => null);
                    var main = new MainView { DataContext = vm, Language = XmlLanguage.GetLanguage(selected.Name) };
                    var confirmed = new CheckResult(CheckState.Confirmed);
                    vm.Readiness = new(
                        WindowsSystemInfoService.FormatDescription("Windows 11 Pro", "25H2", 26200, 1234),
                        StoreAutoUpdateService.Evaluate(null),
                        WindowsUpdateService.Evaluate(true, true, null),
                        NetworkConnectivityService.Evaluate(0x40),
                        BitLockerService.Evaluate("FullyEncrypted", 100),
                        new(CheckState.Unknown, Strings.EfsResultsUnknown),
                        RecycleBinService.Evaluate(123));
                    foreach (var width in new[] { 574d, 884d })
                    {
                        CheckLayout(main, width, 480);
                        Assert.Contains(Descendants(main).OfType<TextBlock>(), text => text.Text == Strings.ChecklistTitle);
                    }

                    vm.Readiness = new(vm.Readiness.SystemInfo, confirmed, confirmed, confirmed, confirmed, confirmed, confirmed);
                    vm.BackupConfirmed = true;
                    vm.ReadinessActionError = Strings.ClearStoreFailed;
                    CheckLayout(main, 574, 441);
                    vm.ReadinessActionError = null;
                    vm.LastRun = new(false, Strings.SysprepAppxFailure, "Original diagnostic line", "0x80073CF2", Sample);
                    vm.RemovalTarget = Sample;
                    vm.Outcome = WorkflowOutcome.SysprepFailed;
                    vm.ResultMessage = vm.LastRun.Message;
                    vm.IsLogOpen = true;
                    CheckLayout(main, 574, 441);
                    Assert.Contains(Descendants(main).OfType<TextBox>(), text => text.Text == "Original diagnostic line");
                    vm.IsConfirmingRemoval = true;
                    CheckLayout(main, 574, 441);
                    CheckLayout(main, 884, 781);

                    var credentials = new SysprepConfirmationWindow();
                    Assert.Equal(Strings.CredentialTitle, credentials.Title);
                    ((PasswordBox)credentials.FindName("PasswordInput")).Password = "sample";
                    ((PasswordBox)credentials.FindName("PasswordConfirmationInput")).Password = "different";
                    CheckDialogLayout(credentials);
                    var warning = new WarningConfirmationWindow(Strings.ConfirmDecryptionTitle, Strings.ConfirmDecryption);
                    CheckDialogLayout(warning);
                    Assert.Contains(Descendants((FrameworkElement)warning.Content).OfType<Button>(), button => Equals(button.Content, Strings.No));
                    CheckDialogLayout(new WarningConfirmationWindow(Strings.ConfirmCredentialsTitle,
                        Strings.Format(Strings.ConfirmCredentials, string.Join(Environment.NewLine,
                            Strings.PasswordMinUnknown, Strings.PasswordComplexityUnknown, Strings.PasswordCategories,
                            Strings.PasswordUserName, Strings.SessionUserUnknown))));
                    Assert.Equal(0, fake.RunCount);
                    Assert.Empty(fake.RemovedPackages);
                }
                app.Shutdown();
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void CheckDialogLayout(Window window)
    {
        window.Language = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.Name);
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(window.Width - 16, double.PositiveInfinity));
        CheckLayout(content, window.Width - 16, content.DesiredSize.Height);
        window.Close();
    }

    private static void CheckLayout(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var texts = Descendants(element).OfType<TextBlock>()
            .Where(text => ParticipatesInLayout(text) && !string.IsNullOrEmpty(text.Text)).ToArray();
        Assert.NotEmpty(texts);
        foreach (var text in texts)
        {
            var formatted = new FormattedText(text.Text, CultureInfo.CurrentUICulture, text.FlowDirection,
                new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
                text.FontSize, Brushes.Black, 1);
            if (text.TextWrapping != TextWrapping.NoWrap)
                formatted.MaxTextWidth = Math.Max(1, text.ActualWidth);
            Assert.True(formatted.Width <= text.ActualWidth + 2 && formatted.Height <= text.ActualHeight + 2,
                $"Clipped text ({CultureInfo.CurrentUICulture.Name}): {text.Text} [{text.ActualWidth} × {text.ActualHeight}]");
        }
        foreach (var button in Descendants(element).OfType<ButtonBase>().Where(button => ParticipatesInLayout(button) && button.Content is string))
        {
            var formatted = new FormattedText((string)button.Content, CultureInfo.CurrentUICulture, button.FlowDirection,
                new Typeface(button.FontFamily, button.FontStyle, button.FontWeight, button.FontStretch),
                button.FontSize, Brushes.Black, 1);
            Assert.True(formatted.Width + button.Padding.Left + button.Padding.Right <= button.ActualWidth + 2,
                $"Clipped button ({CultureInfo.CurrentUICulture.Name}): {button.Content}");
        }
    }

    private static bool ParticipatesInLayout(DependencyObject element)
    {
        for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { Visibility: not Visibility.Visible })
                return false;
        }
        return true;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index)))
                yield return child;
        }
    }
}

using SysprepHelper.Resources;
using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SysprepHelper.Models;
using SysprepHelper.Services;
using SysprepHelper.ViewModels;
using SysprepHelper.Views;

namespace SysprepHelper
{
    public partial class App : Application
    {
        private IHost? _host;
        private bool _hostStarted;

        public App()
        {
            var language = DisplayLanguage.Select(CultureInfo.CurrentUICulture, Environment.GetCommandLineArgs());
            CultureInfo.DefaultThreadCurrentUICulture = language;
            CultureInfo.CurrentUICulture = language;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(language.Name)));
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _host = Host.CreateDefaultBuilder()
                .ConfigureServices((context, services) =>
                {
                    services.AddSingleton<IWindowsSystemInfoService, WindowsSystemInfoService>();
                    services.AddSingleton<IStoreAutoUpdateService, StoreAutoUpdateService>();
                    services.AddSingleton<IWindowsUpdateService, WindowsUpdateService>();
                    services.AddSingleton<INetworkConnectivityService, NetworkConnectivityService>();
                    services.AddSingleton<IBitLockerService, BitLockerService>();
                    services.AddSingleton<IEfsService, EfsService>();
                    services.AddSingleton<IRecycleBinService, RecycleBinService>();
                    services.AddSingleton<IReadinessService, WindowsReadinessService>();
                    services.AddSingleton(new SysprepPaths(AppContext.BaseDirectory, Environment.SystemDirectory));
                    services.AddSingleton<IWindowsProcessRunner, WindowsProcessRunner>();
                    services.AddSingleton<SysprepArtifactStore>();
                    services.AddSingleton<UnattendFileService>();
                    services.AddSingleton<IAppxRepairService, AppxRepairService>();
                    services.AddSingleton<ISysprepWorkflow, WindowsSysprepWorkflow>();
                    services.AddSingleton<Func<LocalAccountCredentials?>>(_ => PromptForCredentials);
                    services.AddSingleton<Func<bool>>(_ => ConfirmBitLockerDecryption);
                    services.AddSingleton<MainViewModel>();
                    services.AddSingleton<MainView>();
                })
                .Build();

            try
            {
                var mainView = _host.Services.GetRequiredService<MainView>();
                var viewModel = _host.Services.GetRequiredService<MainViewModel>();
                mainView.DataContext = viewModel;

                // Hosted services must not wait for the UI thread during startup or shutdown.
                _host.Start();
                _hostStarted = true;

                MainWindow = new Window
                {
                    Title = Strings.AppTitle,
                    Icon = BitmapFrame.Create(new Uri(
                        "pack://application:,,,/SysprepHelper;component/assets/icons/favicon.ico", UriKind.Absolute)),
                    Style = (Style)FindResource("MainWindowStyle"),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = mainView
                };
                MainWindow.Show();
                var unattend = _host.Services.GetRequiredService<UnattendFileService>();
                _ = viewModel.InitializeAsync(() => Task.Run(unattend.CleanupStaleFiles));
            }
            catch
            {
                StopHost();
                throw;
            }
        }

        private LocalAccountCredentials? PromptForCredentials()
        {
            var dialog = new SysprepConfirmationWindow { Owner = MainWindow };
            return dialog.ShowDialog() == true ? dialog.Credentials : null;
        }

        private bool ConfirmBitLockerDecryption() =>
            WarningConfirmationWindow.Confirm(MainWindow, Strings.ConfirmDecryptionTitle, Strings.ConfirmDecryption);

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                StopHost();
            }
            finally
            {
                base.OnExit(e);
            }
        }

        private void StopHost()
        {
            if (_host is not { } host)
            {
                return;
            }

            _host = null;
            try
            {
                if (_hostStarted)
                {
                    host.Services.GetRequiredService<MainViewModel>().StopEfsSearch();
                    // Avoid capturing the WPF synchronization context while stopping.
                    Task.Run(() => host.StopAsync()).GetAwaiter().GetResult();
                }
            }
            finally
            {
                _hostStarted = false;
                host.Dispose();
            }
        }
    }
}

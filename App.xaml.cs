using System;
using System.Threading.Tasks;
using System.Windows;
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
                    Title = "SysprepHelper",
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

        private bool ConfirmBitLockerDecryption() => MessageBox.Show(MainWindow,
            "Windows がインストールされている OS ボリュームの BitLocker・デバイスの暗号化を解除します。完全な復号が完了するまでお待ちください。\n\n暗号化解除を開始しますか？",
            "暗号化解除の確認", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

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

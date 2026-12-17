using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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
                    services.AddSingleton<WindowsSystemInfoService>();
                    services.AddSingleton<StoreAutoUpdateService>();
                    services.AddSingleton<WindowsUpdateService>();
                    services.AddSingleton<NetworkConnectivityService>();
                    services.AddSingleton<IReadinessService, WindowsReadinessService>();
                    services.AddSingleton<ISysprepWorkflow, DemoSysprepWorkflow>();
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
                _ = viewModel.RecheckCommand.ExecuteAsync(null);
            }
            catch
            {
                StopHost();
                throw;
            }
        }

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

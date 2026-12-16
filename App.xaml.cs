using System.Threading.Tasks;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using mvvmDITemplate.ViewModels;
using mvvmDITemplate.Views;

namespace mvvmDITemplate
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
                    services.AddSingleton<MainViewModel>();
                    services.AddSingleton<MainView>();
                })
                .Build();

            try
            {
                var mainView = _host.Services.GetRequiredService<MainView>();
                mainView.DataContext = _host.Services.GetRequiredService<MainViewModel>();

                // Hosted services must not wait for the UI thread during startup or shutdown.
                _host.Start();
                _hostStarted = true;

                MainWindow = new Window { Content = mainView };
                MainWindow.Show();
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

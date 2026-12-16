using Microsoft.Extensions.Logging;

namespace mvvmDITemplate.ViewModels
{
    // MainViewのDataContextとして使用するViewModel
    internal partial class MainViewModel : ViewModelBase
    {
        // ここにプロパティを定義

        // コンストラクタ
        public MainViewModel(ILogger<MainViewModel> logger)
        {
            logger.LogDebug("MainViewModel initialized.");
        }

        // ここにコマンドやメソッドを定義
    }
}

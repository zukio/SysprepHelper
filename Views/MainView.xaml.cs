using System.Windows.Controls;

using System.Windows;
using System.Windows.Threading;

namespace SysprepHelper.Views
{
	/// <summary>
	/// MainView.xaml の相互作用ロジック
	/// </summary>
	public partial class MainView : UserControl
	{
		public MainView()
		{
			InitializeComponent();
		}

		private void OnPanelVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
		{
			if (e.NewValue is true && sender is FrameworkElement panel)
			{
				Dispatcher.InvokeAsync(() =>
				{
					if (panel.IsVisible)
					{
						panel.BringIntoView();
					}
				}, DispatcherPriority.Loaded);
			}
		}
	}
}

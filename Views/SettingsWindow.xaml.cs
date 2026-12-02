using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Xtray.ViewModels;

namespace Xtray.Views
{
    /// <summary>
    /// Windows 11-styled settings dialog for visual customization and feature toggles.
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private readonly SettingsViewModel _viewModel;

        public SettingsWindow(SettingsViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = _viewModel;
            _viewModel.RequestClose += Close;
        }

        private void SettingsWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _viewModel.CancelCommand.Execute(null);
            }
        }

        private void SettingsWindow_Closing(object? sender, CancelEventArgs e)
        {
            _viewModel.RevertIfNotSaved();
        }
    }
}

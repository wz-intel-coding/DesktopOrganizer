using System.Windows;
using System.Windows.Controls;
using DesktopOrganizer.App.ViewModels;

namespace DesktopOrganizer.App.Views;

public partial class GeneralSettingsView : UserControl
{
    public GeneralSettingsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is GeneralSettingsViewModel viewModel)
        {
            await viewModel.RefreshAsync();
        }
    }
}

using System.Windows;
using System.Windows.Controls;
using DesktopOrganizer.App.ViewModels;

namespace DesktopOrganizer.App.Views;

public partial class DesktopOrganizeView : UserControl
{
    public DesktopOrganizeView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is DesktopOrganizeViewModel viewModel)
        {
            await viewModel.RefreshAsync();
        }
    }
}

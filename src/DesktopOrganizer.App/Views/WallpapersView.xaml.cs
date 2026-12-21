using System.Windows;
using System.Windows.Controls;
using DesktopOrganizer.App.ViewModels;

namespace DesktopOrganizer.App.Views;

public partial class WallpapersView : UserControl
{
    public WallpapersView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is WallpapersViewModel viewModel)
        {
            await viewModel.RefreshAsync();
        }
    }
}

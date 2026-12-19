using System.Windows;
using System.Windows.Controls;
using DesktopOrganizer.App.ViewModels;

namespace DesktopOrganizer.App.Views;

public partial class AppearanceView : UserControl
{
    public AppearanceView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AppearanceViewModel viewModel)
        {
            await viewModel.RefreshAsync();
        }
    }
}

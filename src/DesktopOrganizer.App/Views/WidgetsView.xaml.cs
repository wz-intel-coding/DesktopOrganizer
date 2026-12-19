using System.Windows;
using System.Windows.Controls;
using DesktopOrganizer.App.ViewModels;

namespace DesktopOrganizer.App.Views;

public partial class WidgetsView : UserControl
{
    public WidgetsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is WidgetsViewModel viewModel)
        {
            await viewModel.RefreshAsync();
        }
    }
}

using System.Windows;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace DesktopOrganizer.App.Views;

/// <summary>自动整理预览窗口（M3.6）：展示分类结果与目标分组，用户确认后才执行。</summary>
public partial class AutoOrganizePreviewDialog : Window
{
    public AutoOrganizePreviewDialog(AutoOrganizePreview preview)
    {
        InitializeComponent();
        var rows = preview.Categories
            .Select(category => new AutoOrganizeCategoryRow(
                DesktopItemClassifier.GetDisplayName(category.Category),
                $"{category.Items.Count} 项",
                $"目标分组：{category.TargetGroupName}（{(category.TargetGroupExists ? "复用已有分组" : "将自动新建")}）",
                string.Join("、", category.Items.Select(item => item.DisplayName))))
            .ToList();
        CategoryList.ItemsSource = rows;
        if (rows.Count == 0)
        {
            EmptyText.Visibility = Visibility.Visible;
            ConfirmButton.IsEnabled = false;
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}

public sealed record AutoOrganizeCategoryRow(string Title, string CountText, string TargetText, string ItemsText);

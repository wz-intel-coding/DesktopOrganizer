using System.Windows;

namespace DesktopOrganizer.App.Views;

/// <summary>分组名称输入对话框（新建 / 重命名共用）。</summary>
public partial class GroupNameDialog : Window
{
    public GroupNameDialog(string title, string initialName)
    {
        InitializeComponent();
        Title = title;
        PromptText.Text = "请输入分组名称（最长 30 个字符）：";
        NameTextBox.Text = initialName;
        Loaded += (_, _) =>
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        };
    }

    public string GroupName => NameTextBox.Text.Trim();

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        var name = GroupName;
        if (name.Length == 0)
        {
            ShowError("分组名称不能为空。");
            return;
        }

        if (name.Length > 30)
        {
            ShowError("分组名称不能超过 30 个字符。");
            return;
        }

        DialogResult = true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
        NameTextBox.Focus();
    }
}

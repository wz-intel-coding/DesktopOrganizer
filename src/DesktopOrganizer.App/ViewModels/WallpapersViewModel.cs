using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopOrganizer.Wallpapers;
using DesktopOrganizer.Wallpapers.Abstractions;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>「壁纸」页 ViewModel（M6.1 / M6.2）：DDW 动态壁纸导入与管理、Wallpaper Engine 本地资源扫描与应用。</summary>
public partial class WallpapersViewModel : ObservableObject, IDisposable
{
    private readonly WallpaperManager _manager;

    public string Title => "壁纸";

    public string Description => "导入 DDW 动态壁纸（按系统时间自动切换），或管理本地 Wallpaper Engine 创意工坊壁纸。";

    public ObservableCollection<WallpaperRowViewModel> Wallpapers { get; } = new();

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private string _activeSummary = "当前未应用壁纸。";

    [ObservableProperty]
    private string _librarySummary = string.Empty;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>由 UI 层注入：选择要导入的 .ddw 文件（取消返回 null）。</summary>
    public Func<string?>? PickDdwFile { get; set; }

    /// <summary>由 UI 层注入：删除 DDW 主题二次确认。</summary>
    public Func<string, bool>? ConfirmRemove { get; set; }

    /// <summary>由 UI 层注入：打开本地壁纸库文件夹。</summary>
    public Action? OpenWallpaperFolder { get; set; }

    public WallpapersViewModel(WallpaperManager manager)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _manager.StateChanged += OnManagerStateChanged;
        UpdateActiveSummary();
    }

    public void Dispose()
    {
        _manager.StateChanged -= OnManagerStateChanged;
    }

    public async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            var items = await _manager.ScanAsync();
            var active = _manager.ActiveItem;

            // 复用已有行并原地更新激活状态，避免清空重建导致列表滚动位置跳动、预览图重复解码
            var existingRows = Wallpapers.ToDictionary(
                row => $"{row.Item.Source}|{row.Id}",
                StringComparer.OrdinalIgnoreCase);
            var newRows = new List<WallpaperRowViewModel>(items.Count);
            foreach (var item in items)
            {
                var key = $"{item.Source}|{item.Id}";
                if (existingRows.TryGetValue(key, out var existing))
                {
                    existing.UpdateActive(IsActive(item, active));
                    newRows.Add(existing);
                }
                else
                {
                    newRows.Add(new WallpaperRowViewModel(item, IsActive(item, active)));
                }
            }

            for (var index = 0; index < newRows.Count; index++)
            {
                if (index < Wallpapers.Count)
                {
                    if (!ReferenceEquals(Wallpapers[index], newRows[index]))
                    {
                        Wallpapers[index] = newRows[index];
                    }
                }
                else
                {
                    Wallpapers.Add(newRows[index]);
                }
            }

            while (Wallpapers.Count > newRows.Count)
            {
                Wallpapers.RemoveAt(Wallpapers.Count - 1);
            }

            IsEmpty = Wallpapers.Count == 0;
            var ddwCount = items.Count(item => item.Source == WallpaperSource.Ddw);
            var engineCount = items.Count(item => item.Source == WallpaperSource.WallpaperEngine);
            LibrarySummary = $"DDW 主题 {ddwCount} 个 · Wallpaper Engine 资源 {engineCount} 个";
            UpdateActiveSummary();
        }
        catch (Exception ex)
        {
            StatusMessage = $"扫描壁纸失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ImportDdwAsync()
    {
        var path = PickDdwFile?.Invoke();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var item = await _manager.ImportDdwAsync(path);
            await RefreshAsync();
            StatusMessage = $"已导入 DDW 主题：{item.Name}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"导入 DDW 失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task RescanAsync()
    {
        StatusMessage = string.Empty;
        return RefreshAsync();
    }

    [RelayCommand]
    private void OpenFolder()
    {
        try
        {
            OpenWallpaperFolder?.Invoke();
            StatusMessage = "已打开壁纸库文件夹，可把壁纸文件复制到 ddw 或 wallpaper-engine 目录后点击「重新扫描」。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"打开壁纸文件夹失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ApplyAsync(WallpaperRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            await _manager.ApplyAsync(row.Item);
            await RefreshAsync();
            StatusMessage = row.Item.Source == WallpaperSource.Ddw
                ? $"已应用 DDW 动态壁纸：{row.Name}（将按系统时间自动切换）"
                : $"已调用 Wallpaper Engine 打开壁纸：{row.Name}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"应用壁纸失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RemoveDdwAsync(WallpaperRowViewModel? row)
    {
        if (row is null || !row.IsDdw)
        {
            return;
        }

        if (ConfirmRemove?.Invoke(row.Name) != true)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            await _manager.RemoveDdwAsync(row.Item);
            await RefreshAsync();
            StatusMessage = $"已删除 DDW 主题：{row.Name}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"删除 DDW 主题失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnManagerStateChanged(object? sender, EventArgs e)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            UpdateActiveSummary();
        }
        else
        {
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(UpdateActiveSummary));
        }
    }

    private void UpdateActiveSummary()
    {
        var active = _manager.ActiveItem;
        if (active is null)
        {
            ActiveSummary = "当前未应用壁纸。";
            return;
        }

        ActiveSummary = active.Source == WallpaperSource.Ddw
            ? $"当前壁纸：{active.Name} · {_manager.ActiveDdwSelectionText}"
            : $"当前壁纸：{active.Name}（Wallpaper Engine）";
    }

    private static bool IsActive(WallpaperItem item, WallpaperItem? active) =>
        active is not null &&
        active.Source == item.Source &&
        string.Equals(active.Id, item.Id, StringComparison.OrdinalIgnoreCase);
}

/// <summary>壁纸列表行 ViewModel：展示预览图、来源、类型与操作按钮。</summary>
public sealed partial class WallpaperRowViewModel : ObservableObject
{
    public WallpaperRowViewModel(WallpaperItem item, bool isActive)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        _isActive = isActive;
        PreviewImage = LoadPreview(item.PreviewPath);
    }

    public WallpaperItem Item { get; }

    public string Id => Item.Id;

    [ObservableProperty]
    private bool _isActive;

    public string Name => Item.Name;

    public string TypeLabel => Item.Source == WallpaperSource.Ddw
        ? "DDW 动态壁纸"
        : Item.Type.ToLowerInvariant() switch
        {
            "scene" => "Scene 场景",
            "video" => "Video 视频",
            "web" => "Web 网页",
            "application" => "Application 应用",
            _ => Item.Type
        };

    public string SourceLabel => Item.Source == WallpaperSource.Ddw
        ? "WinDynamicDesktop · DDW"
        : "Wallpaper Engine";

    public string PathText => Item.SourcePath;

    public string? Description => Item.Description;

    public bool HasDescription => !string.IsNullOrWhiteSpace(Item.Description);

    public ImageSource? PreviewImage { get; }

    public bool HasPreview => PreviewImage is not null;

    public bool IsDdw => Item.Source == WallpaperSource.Ddw;

    public string ApplyActionText => IsActive ? "重新应用" : "应用";

    public void UpdateActive(bool isActive) => IsActive = isActive;

    partial void OnIsActiveChanged(bool value) => OnPropertyChanged(nameof(ApplyActionText));

    private static ImageSource? LoadPreview(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = 240;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            return null;
        }
    }
}

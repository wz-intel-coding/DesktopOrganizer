using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>桌面自动整理（两段式：先预览，用户确认后执行）。</summary>
public interface IAutoOrganizeService
{
    /// <summary>按原方案分类规则归类单个桌面项目。</summary>
    DesktopItemCategory Classify(string filePath, bool isFolder);

    /// <summary>扫描当前未分组桌面项目并生成分类预览，不修改任何数据。</summary>
    Task<AutoOrganizePreview> PreviewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 按预览结果执行归类：按需创建同名分组并写入归属记录（不移动源文件）。
    /// 图标显示排布由调用方对受影响分组调用协调器排布（M3.6 / M3-2 修复：不再由全量重载兜底）。
    /// </summary>
    Task ApplyAsync(AutoOrganizePreview preview, CancellationToken cancellationToken = default);
}

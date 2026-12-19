using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>桌面自动整理（两段式：先预览，用户确认后执行）。</summary>
public interface IAutoOrganizeService
{
    /// <summary>按原方案分类规则归类单个桌面项目。</summary>
    DesktopItemCategory Classify(string filePath, bool isFolder);

    /// <summary>扫描当前未分组桌面项目并生成分类预览，不修改任何数据。</summary>
    Task<AutoOrganizePreview> PreviewAsync(CancellationToken cancellationToken = default);

    /// <summary>按预览结果执行归类：按需创建同名分组并写入归属，不移动源文件。</summary>
    Task ApplyAsync(AutoOrganizePreview preview, CancellationToken cancellationToken = default);
}

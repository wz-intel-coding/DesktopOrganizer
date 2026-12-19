namespace DesktopOrganizer.Core.Models;

/// <summary>自动整理预览结果。</summary>
public sealed class AutoOrganizePreview
{
    public IReadOnlyList<AutoOrganizeCategory> Categories { get; init; } = Array.Empty<AutoOrganizeCategory>();
}

/// <summary>自动整理预览中的单个分类及其待归类项目。</summary>
public sealed class AutoOrganizeCategory
{
    public DesktopItemCategory Category { get; init; }

    /// <summary>计划归入的目标分组名称（同名分类分组）。</summary>
    public string TargetGroupName { get; init; } = string.Empty;

    /// <summary>目标分组是否已存在；false 表示确认执行时将自动创建。</summary>
    public bool TargetGroupExists { get; init; }

    public IReadOnlyList<DesktopIconInfo> Items { get; init; } = Array.Empty<DesktopIconInfo>();
}

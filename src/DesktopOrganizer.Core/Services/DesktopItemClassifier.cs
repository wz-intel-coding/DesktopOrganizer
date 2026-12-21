using System.IO;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>M3.6 桌面项目自动分类规则（严格按接口与数据设计 6.1：扩展名不区分大小写，文件夹优先于扩展名）。</summary>
public static class DesktopItemClassifier
{
    private static readonly HashSet<string> ApplicationExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".lnk", ".url", ".com", ".bat", ".cmd"
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".webp"
    };

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".xlsx", ".pdf", ".txt"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".avi", ".mov"
    };

    /// <summary>按分类规则判定单个桌面项目类别（文件夹优先；系统虚拟图标无扩展名，按 IsFolder 归入文件夹或其他）。</summary>
    public static DesktopItemCategory Classify(string filePath, bool isFolder)
    {
        if (isFolder)
        {
            return DesktopItemCategory.Folder;
        }

        var extension = string.IsNullOrWhiteSpace(filePath) ? string.Empty : Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(extension))
        {
            return DesktopItemCategory.Other;
        }

        if (ApplicationExtensions.Contains(extension))
        {
            return DesktopItemCategory.Application;
        }

        if (ImageExtensions.Contains(extension))
        {
            return DesktopItemCategory.Image;
        }

        if (DocumentExtensions.Contains(extension))
        {
            return DesktopItemCategory.Document;
        }

        if (VideoExtensions.Contains(extension))
        {
            return DesktopItemCategory.Video;
        }

        return DesktopItemCategory.Other;
    }

    /// <summary>分类对应的目标分组名称（D-1：按 6 个分类创建 / 复用同名分组）。</summary>
    public static string GetTargetGroupName(DesktopItemCategory category) => category switch
    {
        DesktopItemCategory.Application => "应用程序",
        DesktopItemCategory.Image => "图片",
        DesktopItemCategory.Document => "文档",
        DesktopItemCategory.Video => "视频",
        DesktopItemCategory.Folder => "文件夹",
        _ => "其他"
    };

    /// <summary>分类的中文显示名。</summary>
    public static string GetDisplayName(DesktopItemCategory category) => category switch
    {
        DesktopItemCategory.Application => "应用程序",
        DesktopItemCategory.Image => "图片",
        DesktopItemCategory.Document => "文档",
        DesktopItemCategory.Video => "视频",
        DesktopItemCategory.Folder => "文件夹",
        _ => "其他"
    };
}

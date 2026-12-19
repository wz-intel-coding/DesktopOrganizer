namespace DesktopOrganizer.Core.Models;

/// <summary>物理像素坐标点（相对所属显示器左上角）。</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>物理像素矩形（相对所属显示器左上角）。</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

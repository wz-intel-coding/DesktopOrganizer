namespace DesktopOrganizer.Core.Interfaces;

/// <summary>
/// 所有桌面小组件的统一接口（原方案定义，方法签名保持一致）。
/// 生命周期：Initialize → Show / Hide → SaveSettings → Dispose。
/// </summary>
public interface IDesktopWidget
{
    string Id { get; }

    string Name { get; }

    void Initialize();

    void Show();

    void Hide();

    void SaveSettings();

    void Dispose();
}

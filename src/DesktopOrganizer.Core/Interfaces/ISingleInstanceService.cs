namespace DesktopOrganizer.Core.Interfaces;

/// <summary>单实例运行：命名互斥量 + 命名管道激活已运行实例。</summary>
public interface ISingleInstanceService : IDisposable
{
    /// <summary>尝试获取唯一实例；false 表示已有实例在运行（此时应通知对方并退出）。</summary>
    bool TryAcquire();

    /// <summary>第二个实例请求激活管理窗口。</summary>
    event EventHandler? ActivationRequested;
}

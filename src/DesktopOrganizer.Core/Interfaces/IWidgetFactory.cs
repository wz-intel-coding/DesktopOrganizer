using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>按组件类型创建组件实例的工厂。</summary>
public interface IWidgetFactory
{
    WidgetType WidgetType { get; }

    IDesktopWidget Create(WidgetInstance instance);
}

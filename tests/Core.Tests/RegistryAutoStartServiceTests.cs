using DesktopOrganizer.Infrastructure.Windows;
using Microsoft.Win32;

namespace Core.Tests;

public sealed class RegistryAutoStartServiceTests
{
    private const string ExePath = @"C:\Program Files\DesktopOrganizer\DesktopOrganizer.exe";
    private const string TestRootKeyPath = @"Software\DesktopOrganizerTests";

    private readonly string _runKeyPath =
        TestRootKeyPath + @"\Run_" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task EnableAndDisable_WritesAndRemovesCurrentUserRunValue()
    {
        try
        {
            var logger = new FakeLogger();
            var service = new RegistryAutoStartService(ExePath, _runKeyPath, logger: logger);
            Assert.False(await service.IsEnabledAsync());

            await service.SetEnabledAsync(true);
            Assert.True(await service.IsEnabledAsync());
            using (var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: false))
            {
                var value = key?.GetValue(RegistryAutoStartService.DefaultValueName) as string;
                Assert.Equal($"\"{ExePath}\" --autostart", value);
            }

            Assert.Contains(logger.Infos, message => message.Contains("已开启开机启动"));

            await service.SetEnabledAsync(false);
            Assert.False(await service.IsEnabledAsync());
            using (var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: false))
            {
                Assert.Null(key?.GetValue(RegistryAutoStartService.DefaultValueName));
            }

            // 重复关闭不抛异常
            await service.SetEnabledAsync(false);
        }
        finally
        {
            Cleanup();
        }
    }

    [Fact]
    public async Task IsEnabled_ReturnsFalse_WhenRegistryPointsToDifferentExecutable()
    {
        try
        {
            var oldInstall = new RegistryAutoStartService(@"C:\OldInstall\DesktopOrganizer.exe", _runKeyPath);
            await oldInstall.SetEnabledAsync(true);

            var current = new RegistryAutoStartService(ExePath, _runKeyPath);
            // 程序目录迁移后旧启动项不应误判为已开启
            Assert.False(await current.IsEnabledAsync());

            // 当前实例重新开启会覆写为当前路径
            await current.SetEnabledAsync(true);
            Assert.True(await current.IsEnabledAsync());
        }
        finally
        {
            Cleanup();
        }
    }

    private void Cleanup()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(TestRootKeyPath, throwOnMissingSubKey: false);
        }
        catch (Exception)
        {
            // 清理失败忽略
        }
    }
}

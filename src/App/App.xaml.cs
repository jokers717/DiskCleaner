using System;
using System.Windows;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            try
            {
                UpdateService.CleanupUpdateResidue(AppInfo.AppDirectory,
                    System.IO.Path.GetFileName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName));
            }
            catch
            {
            }
            AppSettings.Load();
            ThemeManager.Apply();
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnAnyWindowLoaded));

            // 启动询问窗口关闭时主窗口还没有创建，WPF 默认的 OnLastWindowClose 会在此时自动退出应用，
            // 导致选择“以标准权限继续”或关闭询问窗口后进程直接结束、软件打不开。
            // 启动阶段暂用 OnExplicitShutdown，主窗口显示后再恢复默认的 OnLastWindowClose。
            ShutdownMode previousShutdownMode = ShutdownMode;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            bool isShuttingDown = false;
            try
            {
                // 不再通过清单强制要求管理员权限：以标准权限启动时先说明原因并询问是否申请提权。
                // 选择“以标准权限继续”（或关闭询问窗口）时仍会正常打开主界面。
                if (!AdminUtil.IsAdministrator())
                {
                    StartupElevationChoice choice = AppDialogs.ShowStartupElevation(null);
                    if (choice == StartupElevationChoice.RestartAsAdmin)
                    {
                        string error;
                        if (AdminUtil.RestartElevated(out error))
                        {
                            isShuttingDown = true;
                            Shutdown();
                            return;
                        }
                        AppDialogs.Info(null, "未获得管理员权限",
                            (string.IsNullOrWhiteSpace(error) ? "未能以管理员身份重新启动。" : error)
                            + "\n\n磁盘清理器将以标准权限继续运行：仍可使用磁盘清理、大文件与重复文件扫描、应用卸载等大部分功能，但部分系统缓存位置无法清理。");
                    }
                }

                MainWindow window = new MainWindow();
                window.Show();
                StartUnresponsiveWatchdog(window);
            }
            finally
            {
                // 已经调用 Shutdown() 后不能再设置 ShutdownMode，否则会抛 InvalidOperationException。
                if (!isShuttingDown)
                {
                    ShutdownMode = previousShutdownMode;
                }
            }
        }

        [DllImport("user32.dll")]
        private static extern bool IsHungAppWindow(IntPtr hWnd);

        private static void StartUnresponsiveWatchdog(MainWindow window)
        {
            Thread thread = new Thread(delegate()
            {
                int hungTicks = 0;
                while (true)
                {
                    Thread.Sleep(2000);
                    IntPtr handle = IntPtr.Zero;
                    try { handle = new System.Windows.Interop.WindowInteropHelper(window).Handle; }
                    catch { }
                    if (handle == IntPtr.Zero) { hungTicks = 0; continue; }
                    bool hung = false;
                    try { hung = IsHungAppWindow(handle); } catch { }
                    if (hung) hungTicks++; else hungTicks = 0;
                    // 连续 30 秒无响应则自动退出，避免 Windows 弹出“程序未响应”后长时间卡住。
                    if (hungTicks >= 15) { Environment.Exit(0); }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        private static void OnAnyWindowLoaded(object sender, RoutedEventArgs e)
        {
            WindowTheme.Apply(sender as Window);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                PathService paths = new PathService();
                new LogService(paths.LogDir).Write("程序异常", "界面", 0, "失败", e.Exception.GetType().Name + ": " + e.Exception.Message);
            }
            catch
            {
            }
            MessageBox.Show("发生未处理的错误：" + e.Exception.Message, AppInfo.ProductLine, MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}

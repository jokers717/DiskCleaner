using System;
using System.Windows;
using System.Windows.Threading;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            AppSettings.Load();
            ThemeManager.Apply();
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnAnyWindowLoaded));
            MainWindow window = new MainWindow();
            window.Show();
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

using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class LogSafetyPage : UserControl, INavPage
    {
        private readonly AppServices _services;
        private readonly TextBox _logBox = new TextBox();
        private readonly TextBlock _logInfo = Ui.Text(string.Empty, 11.5, "MutedBrush", false);

        public LogSafetyPage(AppServices services)
        {
            _services = services;
            StackPanel page = new StackPanel();
            page.Margin = new Thickness(24, 22, 24, 24);
            page.Children.Add(Ui.PageHeader("日志与安全", "这里说明工具会做什么、绝不会做什么，以及每一项实际操作留下的记录。"));

            StackPanel safety = new StackPanel();
            safety.Children.Add(Ui.SectionHeader("安全边界", "清理默认遵循保守策略；不满足条件的文件会被跳过并记录，而不是强行删除。"));
            safety.Children.Add(SafetyItem("只从规则目标内清理",
                "清理根目录来自内置规则。磁盘根目录、Windows、Program Files、ProgramData、系统还原和回收站自身等位置不会被当作普通清理根；用户文档、桌面、图片等受保护目录不会被整目录删除。"));
            safety.Children.Add(SafetyItem("不跟随链接，不碰系统文件",
                "扫描和删除都会跳过符号链接、目录联接、云占位文件，以及 pagefile.sys、hiberfil.sys、swapfile.sys、bootmgr 等系统文件。"));
            safety.Children.Add(SafetyItem("C 盘规则单独设计并强制确认",
                "清理 C 盘时，确认窗口会额外显示系统盘提醒；所有“需确认”项必须逐项确认，系统级高后果操作会额外警告并需要单独勾选确认。"));
            safety.Children.Add(SafetyItem("文件删除方式",
                "所有垃圾文件删除都可在确认窗口选择直接删除或备份后删除，默认方式为直接删除（可在设置中修改）。直接删除不可恢复；备份后删除的文件进入磁盘清理器备份文件夹（默认保留 30 天，可在设置中修改），备份失败则不会删除原文件。文件级明细和勾选选择也会在确认窗口再次核对；每删除或移动一个项目前都会再次检查路径、通配符和文件年龄。"));
            safety.Children.Add(SafetyItem("卸载残留的范围",
                "只有在官方卸载完成且系统不再检测到该程序后，才会扫描残留。范围限于当前用户 AppData、开始菜单快捷方式和 HKCU 下可确认归属的专属键；不会清理 HKLM、共享组件、许可服务或用户文档、图纸。"));
            safety.Children.Add(SafetyItem("注册表先备份再删除",
                "卸载残留中的 HKCU 注册表键会先通过 reg export 备份到日志目录下的 RegistryBackups，再删除；无法备份时不删除。"));
            safety.Children.Add(SafetyItem("权限与日志",
                "发布版启动时会通过 UAC 请求管理员权限；部分系统缓存、其他用户目录和卸载信息需要管理员权限才能读取或处理。若以标准权限运行（例如测试构建），受限操作会明确失败并写入日志，不会静默跳过，也可从界面以管理员身份重启。清理、备份和卸载相关操作都会记入 actions-yyyyMMdd.log。"));
            Border safetyCard = Ui.Card(safety, 18);
            safetyCard.Margin = new Thickness(0, 0, 0, 16);
            page.Children.Add(safetyCard);

            StackPanel logPanel = new StackPanel();
            logPanel.Children.Add(Ui.SectionHeader("最近清理记录", "显示日志目录中最近的 300 行操作记录；更早的记录可以用“打开日志目录”直接查看。"));
            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 0, 0, 10);
            Button refresh = Ui.Button("刷新日志", "SecondaryButton", delegate { RefreshLogs(); });
            refresh.MinWidth = 96;
            actions.Children.Add(refresh);
            Button openDir = Ui.Link("打开日志目录", delegate { OpenLogDirectory(); });
            openDir.Margin = new Thickness(14, 0, 0, 0);
            openDir.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(openDir);
            _logInfo.Margin = new Thickness(14, 0, 0, 0);
            _logInfo.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(_logInfo);
            logPanel.Children.Add(actions);

            _logBox.IsReadOnly = true;
            _logBox.AcceptsReturn = true;
            _logBox.TextWrapping = TextWrapping.NoWrap;
            _logBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _logBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _logBox.MinHeight = 260;
            _logBox.Height = 300;
            _logBox.FontFamily = new FontFamily("Consolas");
            _logBox.FontSize = 12;
            Ui.UseResource(_logBox, TextBox.BackgroundProperty, "BgBrush");
            Ui.UseResource(_logBox, TextBox.ForegroundProperty, "TextBrush");
            Ui.UseResource(_logBox, TextBox.BorderBrushProperty, "BorderBrush");
            _logBox.Padding = new Thickness(10);
            logPanel.Children.Add(_logBox);
            Border logCard = Ui.Card(logPanel, 18);
            page.Children.Add(logCard);

            Content = Ui.Scroll(page);
            RefreshLogs();
        }

        public void OnNavigatedTo()
        {
            RefreshLogs();
        }

        private static Grid SafetyItem(string title, string detail)
        {
            Grid grid = new Grid();
            grid.Margin = new Thickness(0, 0, 0, 13);
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(18)));
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            TextBlock dot = Ui.Text("•", 14, "AccentBrush", true);
            dot.VerticalAlignment = VerticalAlignment.Top;
            dot.Margin = new Thickness(0, -1, 0, 0);
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);

            StackPanel body = new StackPanel();
            body.Children.Add(Ui.Text(title, 13, "TextBrush", true));
            TextBlock description = Ui.Text(detail, 12, "MutedBrush", false);
            description.Margin = new Thickness(0, 3, 0, 0);
            description.LineHeight = 19;
            body.Children.Add(description);
            Grid.SetColumn(body, 1);
            grid.Children.Add(body);
            return grid;
        }

        private void RefreshLogs()
        {
            try
            {
                string content = _services.Log.ReadRecentLines(300);
                _logBox.Text = string.IsNullOrEmpty(content) ? "暂无清理记录。" : content;
                _logBox.ScrollToEnd();
            }
            catch (Exception ex)
            {
                _logBox.Text = "读取日志失败：" + ex.Message;
            }
            _logInfo.Text = "日志目录：" + _services.Log.DirectoryPath;
        }

        private void OpenLogDirectory()
        {
            Window owner = Window.GetWindow(this);
            try
            {
                if (!Directory.Exists(_services.Log.DirectoryPath)) Directory.CreateDirectory(_services.Log.DirectoryPath);
            }
            catch
            {
            }
            AppDialogs.OpenLocation(owner, _services.Log.DirectoryPath);
        }
    }
}

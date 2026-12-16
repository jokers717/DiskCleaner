using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class OverviewPage : UserControl, INavPage
    {
        private readonly AppServices _services;
        private readonly WrapPanel _drivePanel = new WrapPanel();
        private readonly TextBox _logBox = new TextBox();
        private readonly TextBlock _adminStatus = new TextBlock();

        public OverviewPage(AppServices services)
        {
            _services = services;

            StackPanel page = new StackPanel();
            page.Margin = new Thickness(28, 24, 28, 28);
            page.Children.Add(Ui.PageHeader("概览", "安全清理磁盘空间，同时保护系统文件、个人文档与软件配置。"));

            _drivePanel.Margin = new Thickness(0, 0, 0, 4);
            page.Children.Add(Ui.SectionHeader("磁盘空间", "选择磁盘单独清理；C 盘规则会自动跳过系统保护目录。"));
            page.Children.Add(_drivePanel);

            page.Children.Add(Ui.SectionHeader("快捷入口", "直达常用功能。"));
            WrapPanel tiles = new WrapPanel();
            AddQuickTile(tiles, "\uE8BD", "微信 / QQ 专清", "缓存与可再生成文件优先", "wechat");
            AddQuickTile(tiles, "\uE8B7", "大文件与重复文件", "按大小找文件，可择删除方式", "files");
            AddQuickTile(tiles, "\uE7B8", "应用卸载", "按不常用顺序列出所有程序", "uninstall");
            AddQuickTile(tiles, "\uE7BA", "日志与安全", "查看清理记录与保护策略", "security");
            page.Children.Add(tiles);

            Grid bottom = new Grid();
            bottom.Margin = new Thickness(0, 12, 0, 0);
            bottom.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            bottom.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));

            Border safety = new Border();
            Style cardStyle = Ui.Style("CardBorder");
            if (cardStyle != null) safety.Style = cardStyle;
            safety.Margin = new Thickness(0, 0, 8, 0);
            StackPanel safetyPanel = new StackPanel();
            safetyPanel.Children.Add(Ui.Text("C 盘安全意识", 15, "TextBrush", true));
            AddBullet(safetyPanel, "只清理规则声明的缓存目录，拒绝磁盘根目录、Windows、Program Files、ProgramData 与用户个人文件夹等受保护位置。");
            AddBullet(safetyPanel, "不跟随联接点、符号链接或云占位文件，避免清理范围越界。");
            AddBullet(safetyPanel, "C 盘项目、需确认项目和系统级高后果操作都需要显式确认。");
            AddBullet(safetyPanel, "垃圾文件删除默认直接删除，也可在确认窗口选择备份后删除；手动标记为重要文件的条目在删除前还要额外确认。");
            _adminStatus.FontSize = 12;
            _adminStatus.Margin = new Thickness(0, 12, 0, 0);
            safetyPanel.Children.Add(_adminStatus);
            Button safetyButton = Ui.Button("查看完整安全策略", "SecondaryButton", null);
            safetyButton.HorizontalAlignment = HorizontalAlignment.Left;
            safetyButton.Margin = new Thickness(0, 12, 0, 0);
            safetyButton.Click += delegate { if (_services.Navigate != null) _services.Navigate("security"); };
            safetyPanel.Children.Add(safetyButton);
            safety.Child = safetyPanel;
            bottom.Children.Add(safety);

            Border recent = new Border();
            if (cardStyle != null) recent.Style = cardStyle;
            recent.Margin = new Thickness(8, 0, 0, 0);
            StackPanel recentPanel = new StackPanel();
            Grid recentHeader = new Grid();
            recentHeader.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            recentHeader.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));
            recentHeader.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));
            recentHeader.Children.Add(Ui.Text("最近操作日志", 15, "TextBrush", true));
            Button refresh = Ui.Link("刷新", delegate { RefreshLogs(); });
            refresh.Margin = new Thickness(0, 0, 12, 2);
            Grid.SetColumn(refresh, 1);
            recentHeader.Children.Add(refresh);
            Button openLog = Ui.Link("打开日志目录", delegate { OpenLogDirectory(); });
            Grid.SetColumn(openLog, 2);
            recentHeader.Children.Add(openLog);
            recentPanel.Children.Add(recentHeader);

            _logBox.IsReadOnly = true;
            _logBox.TextWrapping = TextWrapping.Wrap;
            _logBox.AcceptsReturn = true;
            _logBox.FontFamily = new FontFamily("Consolas");
            _logBox.FontSize = 11.5;
            _logBox.Height = 216;
            _logBox.Margin = new Thickness(0, 10, 0, 0);
            Ui.UseResource(_logBox, TextBox.BackgroundProperty, "InputBgBrush");
            _logBox.BorderThickness = new Thickness(0);
            _logBox.Padding = new Thickness(10);
            _logBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _logBox.Text = "暂无日志记录。";
            recentPanel.Children.Add(_logBox);
            recent.Child = recentPanel;
            Grid.SetColumn(recent, 1);
            bottom.Children.Add(recent);

            page.Children.Add(bottom);
            ScrollViewer scroll = Ui.Scroll(page);
            Content = scroll;
        }

        public void OnNavigatedTo()
        {
            RefreshDrives();
            RefreshLogs();
            bool admin = AdminUtil.IsAdministrator();
            _adminStatus.Text = admin ? "当前权限：管理员模式" : "当前权限：标准权限（部分系统缓存位置可能无法清理）";
            Ui.UseResource(_adminStatus, TextBlock.ForegroundProperty, admin ? "GreenBrush" : "YellowBrush");
        }

        private void AddQuickTile(WrapPanel panel, string glyph, string title, string subtitle, string target)
        {
            Button tile = new Button();
            Style style = Ui.Style("SecondaryButton");
            if (style != null) tile.Style = style;
            tile.Width = 282;
            tile.Height = 68;
            tile.Margin = new Thickness(0, 0, 12, 12);
            tile.Padding = new Thickness(14, 0, 14, 0);
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            TextBlock icon = Ui.Glyph(glyph, 22, "AccentBrush");
            icon.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(icon);
            StackPanel text = new StackPanel();
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Children.Add(Ui.Text(title, 13.5, "TextBrush", true));
            TextBlock sub = Ui.Text(subtitle, 11.5, "MutedBrush", false);
            sub.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(sub);
            row.Children.Add(text);
            tile.Content = row;
            string captured = target;
            tile.Click += delegate { if (_services.Navigate != null) _services.Navigate(captured); };
            panel.Children.Add(tile);
        }

        private void AddBullet(StackPanel panel, string text)
        {
            TextBlock block = Ui.Text("•  " + text, 12, "MutedBrush", false);
            block.LineHeight = 19;
            block.Margin = new Thickness(0, 7, 0, 0);
            panel.Children.Add(block);
        }

        private void RefreshDrives()
        {
            _drivePanel.Children.Clear();
            System.Collections.Generic.List<DriveInfoModel> drives = _services.Drives.GetFixedDrives();
            if (drives.Count == 0)
            {
                _drivePanel.Children.Add(Ui.Text("未检测到固定磁盘。", 13, "MutedBrush", false));
                return;
            }
            for (int i = 0; i < drives.Count; i++)
            {
                DriveInfoModel drive = drives[i];
                _drivePanel.Children.Add(BuildDriveCard(drive));
            }
        }

        private FrameworkElement BuildDriveCard(DriveInfoModel drive)
        {
            Border card = new Border();
            Style style = Ui.Style("CardBorder");
            if (style != null) card.Style = style;
            card.Width = 288;
            card.Margin = new Thickness(0, 0, 14, 14);
            card.Padding = new Thickness(16);

            StackPanel panel = new StackPanel();
            Grid titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            titleRow.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));

            StackPanel titlePanel = new StackPanel();
            StackPanel nameRow = new StackPanel();
            nameRow.Orientation = Orientation.Horizontal;
            TextBlock glyph = Ui.Glyph("\uEDA2", 16, "AccentBrush");
            glyph.Margin = new Thickness(0, 0, 6, 0);
            nameRow.Children.Add(glyph);
            nameRow.Children.Add(Ui.Text(drive.DisplayName, 14, "TextBrush", true));
            if (char.ToUpperInvariant(drive.Letter) == 'C')
            {
                Border badge = Ui.Badge("系统盘", "YellowBrush", "BgBrush");
                badge.Margin = new Thickness(8, 0, 0, 0);
                nameRow.Children.Add(badge);
            }
            titlePanel.Children.Add(nameRow);
            TextBlock used = Ui.Text(drive.UsedText + " / 共 " + drive.TotalText, 11.5, "MutedBrush", false);
            used.Margin = new Thickness(0, 5, 0, 0);
            titlePanel.Children.Add(used);
            titleRow.Children.Add(titlePanel);

            TextBlock free = Ui.Text(drive.FreeText, 13, drive.UsedPercent >= 90 ? "RedBrush" : (drive.UsedPercent >= 80 ? "YellowBrush" : "GreenBrush"), true);
            free.HorizontalAlignment = HorizontalAlignment.Right;
            free.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(free, 1);
            titleRow.Children.Add(free);
            panel.Children.Add(titleRow);

            ProgressBar bar = new ProgressBar();
            bar.Maximum = 100;
            bar.Value = drive.UsedPercent;
            bar.Margin = new Thickness(0, 14, 0, 14);
            Ui.UseResource(bar, ProgressBar.ForegroundProperty,
                drive.UsedPercent >= 90 ? "RedBrush" : (drive.UsedPercent >= 80 ? "YellowBrush" : "AccentBrush"));
            panel.Children.Add(bar);

            if (char.ToUpperInvariant(drive.Letter) == 'C')
            {
                TextBlock cNote = Ui.Text("C 盘清理已启用系统保护目录校验与二次确认。", 11, "YellowBrush", false);
                cNote.Margin = new Thickness(0, 0, 0, 10);
                panel.Children.Add(cNote);
            }

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            char letter = drive.Letter;
            Button clean = Ui.Button("清理 " + drive.Letter + " 盘", "PrimaryButton", delegate
            {
                _services.RequestedCleanupDrive = letter;
                if (_services.Navigate != null) _services.Navigate("cleanup");
            });
            actions.Children.Add(clean);
            Button files = Ui.Button("大文件 / 重复", "SecondaryButton", delegate
            {
                _services.RequestedFilesDrive = letter;
                if (_services.Navigate != null) _services.Navigate("files");
            });
            files.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(files);
            panel.Children.Add(actions);

            card.Child = panel;
            return card;
        }

        private void RefreshLogs()
        {
            try
            {
                string recent = _services.Log.ReadRecentLines(8);
                _logBox.Text = string.IsNullOrEmpty(recent) ? "暂无日志记录。" : recent;
                _logBox.ScrollToEnd();
            }
            catch (Exception ex)
            {
                _logBox.Text = "读取日志失败：" + ex.Message;
            }
        }

        private void OpenLogDirectory()
        {
            try
            {
                if (!Directory.Exists(_services.Log.DirectoryPath)) Directory.CreateDirectory(_services.Log.DirectoryPath);
            }
            catch (Exception ex)
            {
                AppDialogs.Error(Window.GetWindow(this), "无法创建日志目录", ex.Message);
                return;
            }
            AppDialogs.OpenLocation(Window.GetWindow(this), _services.Log.DirectoryPath);
        }
    }
}

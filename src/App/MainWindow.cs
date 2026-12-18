using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class MainWindow : Window
    {
        private readonly AppServices _services;
        private readonly Dictionary<string, FrameworkElement> _pages = new Dictionary<string, FrameworkElement>();
        private readonly Dictionary<string, RadioButton> _navButtons = new Dictionary<string, RadioButton>();
        private readonly ContentControl _host = new ContentControl();
        private TextBlock _settingsUpdateDot;
        private Image _backgroundImage;
        private Border _backgroundScrim;
        private Border _sidebar;
        private Border _contentArea;
        private string _currentPageKey;
        private bool _navReady;
        private bool _switching;

        public MainWindow()
        {
            Title = AppInfo.WindowTitle;
            MinWidth = 1100;
            MinHeight = 680;
            Rect workArea = SystemParameters.WorkArea;
            Width = Math.Min(1280, Math.Max(MinWidth, workArea.Width - 40));
            Height = Math.Min(820, Math.Max(MinHeight, workArea.Height - 40));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SetResourceReference(BackgroundProperty, "BgBrush");
            Icon = Ui.AssetsImage("icon_64.png");

            _services = new AppServices();
            _services.Navigate = NavigateTo;
            _services.UpdateNotificationChanged += OnUpdateNotificationChanged;

            Grid root = new Grid();
            root.ColumnDefinitions.Add(Ui.Column(new GridLength(226)));
            root.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));

            _backgroundImage = new Image();
            _backgroundImage.Stretch = Stretch.UniformToFill;
            _backgroundImage.IsHitTestVisible = false;
            _backgroundImage.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_backgroundImage, 0);
            root.Children.Add(_backgroundImage);

            _backgroundScrim = new Border();
            _backgroundScrim.IsHitTestVisible = false;
            _backgroundScrim.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_backgroundScrim, 1);
            root.Children.Add(_backgroundScrim);

            _sidebar = BuildSidebar();
            Panel.SetZIndex(_sidebar, 2);
            root.Children.Add(_sidebar);

            _contentArea = new Border();
            _contentArea.Child = _host;
            _contentArea.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            Grid.SetColumn(_contentArea, 1);
            Panel.SetZIndex(_contentArea, 2);
            root.Children.Add(_contentArea);

            Content = root;
            ApplyBackgroundAppearance();
            ThemeManager.ThemeChanged += OnThemeChanged;
            Closing += OnMainWindowClosing;
            Closed += OnMainWindowClosed;
            _navReady = true;
            NavigateTo("overview");
            Loaded += OnMainWindowLoaded;
        }

        private async void OnMainWindowLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnMainWindowLoaded;
            // 从 exe 启动时主动置顶并激活一次，避免窗口被其他程序挡在后面。
            try
            {
                Topmost = true;
                Activate();
                Dispatcher.BeginInvoke(new Action(delegate { Topmost = false; }));
            }
            catch
            {
            }
            try
            {
                ReleaseNotesUi.ShowAfterUpdateIfNeeded(this);
            }
            catch
            {
                // 版本说明读取失败不应影响程序启动。
            }
            if (!AppSettings.AutoCheckUpdates) return;
            try
            {
                UpdateCheckSummary summary = await Task.Run(() => UpdateUi.CheckAll());
                if (summary.Selected != null && summary.Selected.Package != null && summary.Selected.Package.IsNewer)
                {
                    if (!string.Equals(_currentPageKey, "settings", StringComparison.OrdinalIgnoreCase))
                    {
                        _services.SetUpdateNotification(true);
                    }
                    UpdateUi.ShowFound(this, summary.Selected);
                }
                else
                {
                    _services.ClearUpdateNotification();
                }
            }
            catch
            {
                // 自动检查保持静默，用户仍可在设置页手动检查并看到具体错误。
            }
        }

        private Border BuildSidebar()
        {
            Border sidebar = new Border();
            sidebar.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            sidebar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            sidebar.BorderThickness = new Thickness(0, 0, 1, 0);

            Grid layout = new Grid();
            layout.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));
            layout.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Star)));
            layout.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));

            StackPanel brand = new StackPanel();
            brand.Margin = new Thickness(22, 24, 18, 22);
            Grid brandRow = new Grid();
            brandRow.ColumnDefinitions.Add(Ui.Column(new GridLength(46)));
            brandRow.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            Image logo = new Image();
            logo.Width = 42;
            logo.Height = 42;
            logo.Source = Ui.AssetsImage("icon_64.png");
            logo.Stretch = Stretch.Uniform;
            logo.VerticalAlignment = VerticalAlignment.Center;
            brandRow.Children.Add(logo);
            StackPanel brandText = new StackPanel();
            brandText.Margin = new Thickness(10, 0, 0, 0);
            brandText.VerticalAlignment = VerticalAlignment.Center;
            brandText.Children.Add(Ui.Text("磁盘清理器", 19, "TextBrush", true));
            brandText.Children.Add(Ui.Text("安全磁盘清理与软件管理", 10.5, "MutedBrush", false));
            Grid.SetColumn(brandText, 1);
            brandRow.Children.Add(brandText);
            brand.Children.Add(brandRow);
            layout.Children.Add(brand);

            StackPanel nav = new StackPanel();
            nav.Margin = new Thickness(14, 0, 14, 0);
            TextBlock navTitle = Ui.Text("工作台", 10.5, "MutedBrush", true);
            navTitle.Margin = new Thickness(10, 0, 0, 8);
            nav.Children.Add(navTitle);
            AddNavItem(nav, "overview", "\uE80F", "概览");
            AddNavItem(nav, "cleanup", "\uE74D", "磁盘清理");
            AddNavItem(nav, "wechat", "\uE8BD", "微信 / QQ 专清");
            AddNavItem(nav, "files", "\uE8B7", "大文件与重复文件");
            AddNavItem(nav, "defrag", "\uE9F5", "碎片清理");
            AddNavItem(nav, "uninstall", "\uE7B8", "应用卸载");
            AddNavItem(nav, "security", "\uE7BA", "日志与安全");
            AddNavItem(nav, "backup", "\uE81C", "备份与恢复");
            AddNavItem(nav, "settings", "\uE713", "设置");

            ScrollViewer navScroll = Ui.Scroll(nav);
            navScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Grid.SetRow(navScroll, 1);
            layout.Children.Add(navScroll);

            StackPanel bottom = new StackPanel();
            bottom.Margin = new Thickness(16, 8, 16, 18);
            bottom.Children.Add(BuildAdminPanel());
            Grid.SetRow(bottom, 2);
            layout.Children.Add(bottom);

            sidebar.Child = layout;
            return sidebar;
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(HandleThemeChanged));
                return;
            }
            HandleThemeChanged();
        }

        private void HandleThemeChanged()
        {
            WindowTheme.ApplyTitleBar(this);
            ApplyBackgroundAppearance();
        }

        private void OnMainWindowClosed(object sender, EventArgs e)
        {
            ThemeManager.ThemeChanged -= OnThemeChanged;
            Closing -= OnMainWindowClosing;
            Closed -= OnMainWindowClosed;
        }

        private void OnMainWindowClosing(object sender, CancelEventArgs e)
        {
            if (!string.Equals(_currentPageKey, "settings", StringComparison.OrdinalIgnoreCase)) return;
            FrameworkElement page;
            if (!_pages.TryGetValue("settings", out page)) return;
            SettingsPage settingsPage = page as SettingsPage;
            if (settingsPage != null && !settingsPage.SaveSettingsOnLeave())
            {
                e.Cancel = true;
            }
        }

        private void ApplyBackgroundAppearance()
        {
            string path = AppSettings.ThemeBackgroundImage;
            ImageSource source = null;
            string error;
            bool hasImage = !string.IsNullOrWhiteSpace(path)
                && ThemeManager.TryLoadBackgroundImage(path, out source, out error);

            if (hasImage)
            {
                _backgroundImage.Source = source;
                _backgroundImage.Visibility = Visibility.Visible;
                _backgroundScrim.Background = ThemeManager.CreateOverlayBrush(ThemeManager.IsDark ? 0.56 : 0.72);
                _backgroundScrim.Visibility = Visibility.Visible;
                _sidebar.Background = ThemeManager.CreateSurfaceBrush(ThemeManager.IsDark ? 0.86 : 0.90);
                _contentArea.Background = Brushes.Transparent;
            }
            else
            {
                _backgroundImage.Source = null;
                _backgroundImage.Visibility = Visibility.Collapsed;
                _backgroundScrim.Visibility = Visibility.Collapsed;
                _sidebar.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
                _contentArea.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            }
        }

        private void AddNavItem(StackPanel panel, string key, string glyph, string label)
        {
            RadioButton button = new RadioButton();
            Style style = Ui.Style("NavRadio");
            if (style != null) button.Style = style;
            button.GroupName = "mainNav";
            button.Tag = glyph;
            AutomationProperties.SetAutomationId(button, "Nav_" + key);
            if (string.Equals(key, "settings", StringComparison.OrdinalIgnoreCase))
            {
                Grid content = new Grid();
                content.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
                content.ColumnDefinitions.Add(Ui.Column(GridLength.Auto));
                TextBlock labelBlock = new TextBlock();
                labelBlock.Text = label;
                labelBlock.VerticalAlignment = VerticalAlignment.Center;
                content.Children.Add(labelBlock);
                TextBlock dot = new TextBlock();
                dot.Text = "●";
                dot.FontSize = 10;
                Ui.UseResource(dot, TextBlock.ForegroundProperty, "RedBrush");
                dot.VerticalAlignment = VerticalAlignment.Center;
                dot.HorizontalAlignment = HorizontalAlignment.Right;
                dot.Margin = new Thickness(6, 0, 0, 0);
                dot.Visibility = Visibility.Collapsed;
                AutomationProperties.SetName(dot, "有可用更新");
                AutomationProperties.SetAutomationId(dot, "SettingsUpdateDot");
                Grid.SetColumn(dot, 1);
                content.Children.Add(dot);
                _settingsUpdateDot = dot;
                button.Content = content;
            }
            else
            {
                button.Content = label;
            }
            string capturedKey = key;
            button.Checked += delegate
            {
                if (_navReady && !_switching) NavigateTo(capturedKey);
            };
            panel.Children.Add(button);
            _navButtons[key] = button;
        }

        private void OnUpdateNotificationChanged(object sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(UpdateSettingsNotificationDot));
                return;
            }
            UpdateSettingsNotificationDot();
        }

        private void UpdateSettingsNotificationDot()
        {
            if (_settingsUpdateDot == null) return;
            _settingsUpdateDot.Visibility = _services.HasUpdateNotification ? Visibility.Visible : Visibility.Collapsed;
        }

        private FrameworkElement BuildAdminPanel()
        {
            Border card = new Border();
            Style cardStyle = Ui.Style("CardBorder");
            if (cardStyle != null) card.Style = cardStyle;
            card.Padding = new Thickness(12);

            StackPanel panel = new StackPanel();
            bool admin = AdminUtil.IsAdministrator();
            TextBlock title = Ui.Text(admin ? "管理员模式" : "标准权限", 12.5, admin ? "GreenBrush" : "YellowBrush", true);
            panel.Children.Add(title);
            TextBlock note = Ui.Text(
                admin
                    ? "可以清理多数缓存位置。程序仍会遵守 C 盘保护策略。"
                    : "部分系统缓存位置需要管理员权限。建议以管理员身份重新启动后再清理。",
                11, "MutedBrush", false);
            note.Margin = new Thickness(0, 6, 0, 0);
            note.LineHeight = 17;
            panel.Children.Add(note);
            if (!admin)
            {
                Button elevate = Ui.Button("以管理员身份重启", "SecondaryButton", null);
                elevate.Margin = new Thickness(0, 10, 0, 0);
                elevate.Click += OnElevateClick;
                panel.Children.Add(elevate);
            }
            card.Child = panel;
            return card;
        }

        private void OnElevateClick(object sender, RoutedEventArgs e)
        {
            Window owner = this;
            if (!AppDialogs.Confirm(owner, "以管理员身份重启", "将以管理员身份重新启动磁盘清理器，当前窗口会关闭。\n\n管理员权限可以让更多系统缓存位置可被清理，程序仍会执行同样的安全校验。", "重启并提权"))
            {
                return;
            }
            string error;
            if (AdminUtil.RestartElevated(out error))
            {
                FrameworkElement settingsElement;
                SettingsPage settingsPage = _pages.TryGetValue("settings", out settingsElement)
                    ? settingsElement as SettingsPage
                    : null;
                if (settingsPage != null)
                {
                    // 先把仍然有效的设置保存一次，并阻止关闭窗口时再次触发保存失败对话框。
                    settingsPage.PrepareForElevatedRestart();
                }
                Application.Current.Shutdown();
                return;
            }
            AppDialogs.Error(owner, "提权失败", error ?? "无法启动管理员实例。");
        }

        public void NavigateTo(string key)
        {
            if (string.IsNullOrEmpty(key) || _switching) return;
            if (string.Equals(key, _currentPageKey, StringComparison.OrdinalIgnoreCase)) return;
            if (string.Equals(_currentPageKey, "settings", StringComparison.OrdinalIgnoreCase))
            {
                FrameworkElement settingsElement;
                SettingsPage settingsPage = _pages.TryGetValue("settings", out settingsElement)
                    ? settingsElement as SettingsPage
                    : null;
                if (settingsPage != null && !settingsPage.SaveSettingsOnLeave())
                {
                    RadioButton settingsButton;
                    if (_navButtons.TryGetValue("settings", out settingsButton))
                    {
                        _navReady = false;
                        settingsButton.IsChecked = true;
                        _navReady = true;
                    }
                    return;
                }
            }
            _currentPageKey = key;
            if (string.Equals(key, "settings", StringComparison.OrdinalIgnoreCase))
            {
                _services.ClearUpdateNotification();
            }
            if (!_pages.ContainsKey(key))
            {
                FrameworkElement page = CreatePage(key);
                if (page == null) return;
                _pages[key] = page;
            }
            _switching = true;
            try
            {
                _host.Content = _pages[key];
                RadioButton button;
                if (_navButtons.TryGetValue(key, out button))
                {
                    _navReady = false;
                    button.IsChecked = true;
                    _navReady = true;
                }
            }
            finally
            {
                _switching = false;
            }
            INavPage navPage = _pages[key] as INavPage;
            if (navPage != null) navPage.OnNavigatedTo();
        }

        private FrameworkElement CreatePage(string key)
        {
            switch (key)
            {
                case "overview":
                    return new OverviewPage(_services);
                case "cleanup":
                    return new CleanupPage(_services, CleanupMode.AllDrives);
                case "wechat":
                    return new CleanupPage(_services, CleanupMode.WeChatQQ);
                case "files":
                    return new FilesPage(_services);
                case "defrag":
                    return new DefragPage(_services);
                case "uninstall":
                    return new UninstallPage(_services);
                case "security":
                    return new LogSafetyPage(_services);
                case "backup":
                    return new BackupPage(_services);
                case "settings":
                    return new SettingsPage(_services);
                default:
                    return null;
            }
        }
    }
}

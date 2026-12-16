using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class UninstallPage : UserControl, INavPage
    {
        private readonly AppServices _services;
        private readonly DataGrid _grid = new DataGrid();
        private readonly TextBox _searchBox = new TextBox();
        private readonly CheckBox _includeStore = new CheckBox();
        private readonly CheckBox _showSystem = new CheckBox();
        private readonly Button _refreshButton;
        private readonly TextBlock _statusText = Ui.Text("", 12, "MutedBrush", false);
        private readonly TextBlock _emptyText = Ui.Text("", 13, "MutedBrush", false);
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly List<RadioButton> _sortButtons = new List<RadioButton>();
        private List<InstalledApp> _allApps = new List<InstalledApp>();
        private string _sortMode = "rare";
        private string _storeError;
        private bool _initialized;
        private bool _loading;
        private bool _actionBusy;
        private bool _syncingSettings;
        private DateTime _lastLoaded = DateTime.MinValue;

        public UninstallPage(AppServices services)
        {
            _services = services;

            StackPanel page = new StackPanel();
            page.Margin = new Thickness(28, 24, 28, 28);
            page.Children.Add(Ui.PageHeader("应用卸载",
                "列出本机程序与商店应用，可按不常用程度排序。每个程序都可以选择普通卸载，或先运行官方卸载再检查高置信度残留的彻底卸载。"));

            Border notice = new Border();
            Style noticeStyle = Ui.Style("CardBorder");
            if (noticeStyle != null) notice.Style = noticeStyle;
            notice.Padding = new Thickness(14, 11, 14, 11);
            notice.Margin = new Thickness(0, 0, 0, 14);
            TextBlock noticeText = Ui.Text(
                "“不常用优先”依据 Windows UserAssist 使用记录：没有记录的程序排在最前，有记录的按最近使用时间从前到后排列。" +
                "该记录并不完整（通过协议、后台服务、文件关联启动的程序可能没有记录），排序仅供参考。卸载前请自行确认程序用途。",
                11.5, "MutedBrush", false);
            noticeText.LineHeight = 19;
            notice.Child = noticeText;
            page.Children.Add(notice);

            Border filters = new Border();
            if (noticeStyle != null) filters.Style = noticeStyle;
            filters.Padding = new Thickness(16, 12, 16, 12);
            StackPanel filterPanel = new StackPanel();

            WrapPanel topRow = new WrapPanel();
            topRow.VerticalAlignment = VerticalAlignment.Center;
            TextBlock searchLabel = Ui.Text("搜索", 12, "MutedBrush", false);
            searchLabel.Margin = new Thickness(0, 0, 8, 0);
            topRow.Children.Add(searchLabel);
            _searchBox.Width = 240;
            _searchBox.Height = 30;
            _searchBox.VerticalAlignment = VerticalAlignment.Center;
            _searchBox.ToolTip = "按名称、发布者或安装位置筛选";
            _searchBox.TextChanged += OnSearchChanged;
            topRow.Children.Add(_searchBox);
            _refreshButton = Ui.Button("刷新列表", "SecondaryButton", OnRefreshClick);
            _refreshButton.Height = 30;
            _refreshButton.Margin = new Thickness(12, 0, 0, 0);
            topRow.Children.Add(_refreshButton);
            filterPanel.Children.Add(topRow);

            WrapPanel sortRow = new WrapPanel();
            sortRow.Margin = new Thickness(0, 10, 0, 0);
            TextBlock sortLabel = Ui.Text("排序", 12, "MutedBrush", false);
            sortLabel.Margin = new Thickness(0, 0, 8, 0);
            sortRow.Children.Add(sortLabel);
            AddSortPill(sortRow, "rare", "不常用优先");
            AddSortPill(sortRow, "recent", "最近使用");
            AddSortPill(sortRow, "size", "占用空间");
            AddSortPill(sortRow, "name", "名称");
            filterPanel.Children.Add(sortRow);

            WrapPanel optionRow = new WrapPanel();
            optionRow.Margin = new Thickness(0, 8, 0, 0);
            _includeStore.Content = "包含商店应用";
            _includeStore.IsChecked = AppSettings.IncludeStoreApps;
            _includeStore.VerticalAlignment = VerticalAlignment.Center;
            _includeStore.Margin = new Thickness(0, 0, 18, 0);
            _includeStore.Checked += OnIncludeStoreChanged;
            _includeStore.Unchecked += OnIncludeStoreChanged;
            optionRow.Children.Add(_includeStore);
            _showSystem.Content = "显示系统组件/更新";
            _showSystem.IsChecked = AppSettings.ShowSystemComponents;
            _showSystem.VerticalAlignment = VerticalAlignment.Center;
            _showSystem.Margin = new Thickness(0, 0, 18, 0);
            _showSystem.Checked += OnShowSystemChanged;
            _showSystem.Unchecked += OnShowSystemChanged;
            optionRow.Children.Add(_showSystem);
            filterPanel.Children.Add(optionRow);

            _progress.Height = 4;
            _progress.Margin = new Thickness(0, 10, 0, 0);
            filterPanel.Children.Add(_progress);
            _statusText.Margin = new Thickness(0, 8, 0, 0);
            _statusText.LineHeight = 18;
            filterPanel.Children.Add(_statusText);
            filters.Child = filterPanel;
            page.Children.Add(filters);

            _grid.Height = 470;
            _grid.Margin = new Thickness(0, 12, 0, 0);
            _grid.IsReadOnly = true;
            _grid.CanUserAddRows = false;
            _grid.CanUserDeleteRows = false;
            _grid.CanUserSortColumns = false;
            _grid.AutoGenerateColumns = false;
            _grid.RowHeight = 44;
            _grid.Columns.Add(Ui.AppIconTextColumn("应用名称", "Name", new DataGridLength(1.4, DataGridLengthUnitType.Star), true, true, null));
            _grid.Columns.Add(Ui.TextColumn("发布者", "PublisherText", new DataGridLength(1, DataGridLengthUnitType.Star), true, false, null));
            _grid.Columns.Add(Ui.TextColumn("大小", "SizeText", 82, false));
            _grid.Columns.Add(Ui.TextColumn("使用情况", "UsageText", 220, true));
            _grid.Columns.Add(Ui.TextColumn("来源", "SourceLabel", 82, false));
            _grid.Columns.Add(BuildActionsColumn());

            Grid gridHost = new Grid();
            gridHost.Children.Add(_grid);
            _emptyText.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyText.VerticalAlignment = VerticalAlignment.Center;
            _emptyText.IsHitTestVisible = false;
            gridHost.Children.Add(_emptyText);
            page.Children.Add(gridHost);

            TextBlock footer = Ui.Text(
                "普通卸载只调用程序自带的卸载程序（商店应用通过 Remove-AppxPackage 移除），不会主动删除额外文件。" +
                "彻底卸载会在官方卸载完成后，再扫描当前用户配置目录、开始菜单快捷方式以及 HKCU 下可确认归属的配置键；文件可选择直接删除或备份后删除，注册表删除前始终备份。",
                11.5, "MutedBrush", false);
            footer.LineHeight = 19;
            footer.Margin = new Thickness(0, 12, 0, 0);
            page.Children.Add(footer);

            Content = Ui.Scroll(page);
            _progress.Visibility = Visibility.Collapsed;
            SetControlsEnabled(true);
        }

        private void AddSortPill(WrapPanel panel, string tag, string label)
        {
            RadioButton button = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) button.Style = style;
            button.GroupName = "appSort";
            button.Content = label;
            button.Tag = tag;
            button.Checked += OnSortChanged;
            if (string.Equals(tag, _sortMode, StringComparison.OrdinalIgnoreCase)) button.IsChecked = true;
            panel.Children.Add(button);
            _sortButtons.Add(button);
        }

        private static void AddActionButton(FrameworkElementFactory parent, string text, RoutedEventHandler handler)
        {
            FrameworkElementFactory factory = new FrameworkElementFactory(typeof(Button));
            factory.SetValue(ContentControl.ContentProperty, text);
            factory.SetResourceReference(FrameworkElement.StyleProperty, "LinkButton");
            factory.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            factory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            factory.AddHandler(ButtonBase.ClickEvent, handler);
            parent.AppendChild(factory);
        }

        private DataGridTemplateColumn BuildActionsColumn()
        {
            FrameworkElementFactory panel = new FrameworkElementFactory(typeof(StackPanel));
            panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            panel.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            AddActionButton(panel, "位置", OnRowLocationClick);
            AddActionButton(panel, "普通卸载", OnRowNormalClick);
            AddActionButton(panel, "彻底卸载", OnRowThoroughClick);
            DataTemplate template = new DataTemplate();
            template.VisualTree = panel;
            DataGridTemplateColumn column = new DataGridTemplateColumn();
            column.Header = "操作";
            column.CellTemplate = template;
            column.Width = new DataGridLength(190);
            return column;
        }

        public void OnNavigatedTo()
        {
            SyncSettings();
            if (!_initialized)
            {
                _initialized = true;
                LoadAppsAsync();
                return;
            }
            if (!_loading && DateTime.UtcNow - _lastLoaded > TimeSpan.FromSeconds(15))
            {
                LoadAppsAsync();
            }
        }

        private void SyncSettings()
        {
            bool includeStore = AppSettings.IncludeStoreApps;
            bool showSystem = AppSettings.ShowSystemComponents;
            if (_includeStore.IsChecked == includeStore && _showSystem.IsChecked == showSystem) return;
            bool includeStoreChanged = _includeStore.IsChecked != includeStore;
            _syncingSettings = true;
            try
            {
                _includeStore.IsChecked = includeStore;
                _showSystem.IsChecked = showSystem;
            }
            finally
            {
                _syncingSettings = false;
            }
            if (!_initialized) return;
            if (includeStoreChanged && !_loading) LoadAppsAsync();
            else if (!_loading) ApplyFilterAndSort();
        }

        private async void LoadAppsAsync()
        {
            if (_loading) return;
            _loading = true;
            _progress.Visibility = Visibility.Visible;
            _progress.IsIndeterminate = true;
            SetControlsEnabled(false);
            _statusText.Text = _includeStore.IsChecked == true
                ? "正在读取桌面程序和商店应用…"
                : "正在读取桌面程序…";
            bool includeStore = _includeStore.IsChecked == true;
            string loadError = null;
            try
            {
                List<InstalledApp> apps = await Task.Run(delegate
                {
                    return _services.Uninstall.ReadInstalledApps(includeStore);
                });
                _allApps = apps ?? new List<InstalledApp>();
                _storeError = _services.Uninstall.LastStoreError;
                _lastLoaded = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                _allApps = new List<InstalledApp>();
                _storeError = null;
                loadError = "读取程序列表失败：" + ex.Message;
            }
            _loading = false;
            _progress.Visibility = Visibility.Collapsed;
            SetControlsEnabled(true);
            ApplyFilterAndSort();
            if (loadError != null) _statusText.Text = loadError;
        }

        private void SetControlsEnabled(bool enabled)
        {
            _searchBox.IsEnabled = enabled;
            _refreshButton.IsEnabled = enabled;
            _includeStore.IsEnabled = enabled;
            _showSystem.IsEnabled = enabled;
            for (int i = 0; i < _sortButtons.Count; i++) _sortButtons[i].IsEnabled = enabled;
            _grid.IsEnabled = enabled;
        }

        private int CompareApps(InstalledApp a, InstalledApp b)
        {
            if (string.Equals(_sortMode, "name", StringComparison.OrdinalIgnoreCase))
            {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            }
            if (string.Equals(_sortMode, "size", StringComparison.OrdinalIgnoreCase))
            {
                int cmpSize = b.EstimatedSizeBytes.CompareTo(a.EstimatedSizeBytes);
                if (cmpSize != 0) return cmpSize;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            }
            bool aHas = a.Usage != null && a.Usage.HasRecord;
            bool bHas = b.Usage != null && b.Usage.HasRecord;
            if (string.Equals(_sortMode, "recent", StringComparison.OrdinalIgnoreCase))
            {
                if (aHas != bHas) return aHas ? -1 : 1;
                if (aHas && bHas)
                {
                    int cmpRecent = b.UsageTicks.CompareTo(a.UsageTicks);
                    if (cmpRecent != 0) return cmpRecent;
                }
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            }
            if (aHas != bHas) return aHas ? 1 : -1;
            if (aHas && bHas)
            {
                int cmpLast = a.UsageTicks.CompareTo(b.UsageTicks);
                if (cmpLast != 0) return cmpLast;
            }
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        private void ApplyFilterAndSort()
        {
            if (_loading) return;
            string query = (_searchBox.Text ?? string.Empty).Trim();
            bool includeStore = _includeStore.IsChecked == true;
            bool showSystem = _showSystem.IsChecked == true;
            List<InstalledApp> visible = new List<InstalledApp>();
            for (int i = 0; i < _allApps.Count; i++)
            {
                InstalledApp app = _allApps[i];
                if (!includeStore && app.IsStoreApp) continue;
                if (!showSystem && (app.IsSystemComponent || app.IsUpdate)) continue;
                if (query.Length > 0 && !Contains(app.Name, query) && !Contains(app.Publisher, query) && !Contains(app.InstallLocation, query)) continue;
                visible.Add(app);
            }
            visible.Sort(CompareApps);
            _grid.ItemsSource = visible;
            if (visible.Count == 0)
            {
                _emptyText.Text = _allApps.Count == 0 ? "没有读取到可显示的程序。" : "没有符合当前筛选条件的程序。";
                _emptyText.Visibility = Visibility.Visible;
            }
            else
            {
                _emptyText.Visibility = Visibility.Collapsed;
            }
            string status = "共读取 " + _allApps.Count + " 个程序，当前显示 " + visible.Count + " 个。";
            if (!string.IsNullOrWhiteSpace(_storeError)) status += " 商店应用读取有警告：" + _storeError;
            _statusText.Text = status;
        }

        private static bool Contains(string source, string query)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (_initialized && !_loading) ApplyFilterAndSort();
        }

        private void OnSortChanged(object sender, RoutedEventArgs e)
        {
            RadioButton button = sender as RadioButton;
            if (button == null || !(button.Tag is string)) return;
            _sortMode = (string)button.Tag;
            if (_initialized && !_loading) ApplyFilterAndSort();
        }

        private void OnShowSystemChanged(object sender, RoutedEventArgs e)
        {
            if (_syncingSettings) return;
            if (_initialized && !_loading) ApplyFilterAndSort();
        }

        private void OnIncludeStoreChanged(object sender, RoutedEventArgs e)
        {
            if (_syncingSettings) return;
            if (_initialized && !_loading) LoadAppsAsync();
        }

        private void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            if (!_loading) LoadAppsAsync();
        }

        private InstalledApp GetAppFromSender(object sender)
        {
            Button button = sender as Button;
            if (button == null) return null;
            return button.DataContext as InstalledApp;
        }

        private void OnRowLocationClick(object sender, RoutedEventArgs e)
        {
            InstalledApp app = GetAppFromSender(sender);
            if (app == null) return;
            string location = FindBestLocation(app);
            if (string.IsNullOrWhiteSpace(location))
            {
                AppDialogs.Info(Window.GetWindow(this), "安装位置未知",
                    "注册表没有提供“" + app.Name + "”可用的安装位置。\n\n" +
                    (string.IsNullOrWhiteSpace(app.UninstallString)
                        ? "可尝试在“普通卸载”的卸载向导中查看安装目录，或使用系统设置中的应用列表。"
                        : "注册表记录的卸载入口为：\n" + app.UninstallPreview + "\n\n可尝试在“普通卸载”的卸载向导中查看安装目录。"));
                return;
            }
            AppDialogs.OpenLocation(Window.GetWindow(this), location);
        }

        private static string FindBestLocation(InstalledApp app)
        {
            string install = NormalizePathValue(app.InstallLocation);
            if (!string.IsNullOrEmpty(install) && (Directory.Exists(install) || File.Exists(install))) return install;
            string icon = NormalizeDisplayIcon(app.DisplayIcon);
            if (!string.IsNullOrEmpty(icon) && File.Exists(icon)) return icon;
            string uninstall = NormalizeExecutable(app.UninstallString);
            if (string.IsNullOrEmpty(uninstall)) uninstall = NormalizeExecutable(app.QuietUninstallString);
            if (!string.IsNullOrEmpty(uninstall) && File.Exists(uninstall) && !IsUnderWindowsDirectory(uninstall)) return uninstall;
            return null;
        }

        private static string NormalizePathValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string path = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
            return path.Length == 0 ? null : path;
        }

        private static string NormalizeDisplayIcon(string value)
        {
            string path = NormalizePathValue(value);
            if (string.IsNullOrEmpty(path)) return null;
            int comma = path.LastIndexOf(',');
            if (comma > 2)
            {
                string suffix = path.Substring(comma + 1).Trim();
                int ignored;
                if (int.TryParse(suffix, out ignored)) path = path.Substring(0, comma).Trim();
            }
            return NormalizePathValue(path);
        }

        private static string NormalizeExecutable(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine)) return null;
            string value = Environment.ExpandEnvironmentVariables(commandLine.Trim());
            if (value.StartsWith("\""))
            {
                int end = value.IndexOf('"', 1);
                if (end > 1) return NormalizePathValue(value.Substring(1, end - 1));
            }
            int exe = value.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe > 0) value = value.Substring(0, exe + 4);
            else
            {
                int space = value.IndexOf(' ');
                if (space > 0) value = value.Substring(0, space);
            }
            return NormalizePathValue(value);
        }

        private static bool IsUnderWindowsDirectory(string path)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (string.IsNullOrEmpty(windows)) return false;
            string prefix = windows.TrimEnd('\\') + "\\";
            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private void OnRowNormalClick(object sender, RoutedEventArgs e)
        {
            InstalledApp app = GetAppFromSender(sender);
            if (app == null || _loading || _actionBusy) return;
            StartNormalUninstall(app);
        }

        private void OnRowThoroughClick(object sender, RoutedEventArgs e)
        {
            InstalledApp app = GetAppFromSender(sender);
            if (app == null || _loading || _actionBusy) return;
            if (!app.CanUninstall)
            {
                AppDialogs.Info(Window.GetWindow(this), "没有可用的卸载入口",
                    "“" + app.Name + "”没有可用的卸载命令（有时是系统组件、更新项或已损坏的注册表条目）。\n\n" +
                    "无法可靠地完成彻底卸载，因此未启动流程。");
                return;
            }
            bool confirmed = AppDialogs.Confirm(Window.GetWindow(this), "彻底卸载 " + app.Name,
                "彻底卸载分两步：\n\n" +
                "1. 先运行软件自带的卸载程序完成官方卸载；\n" +
                "2. 系统不再检测到该程序后，扫描并列出当前用户配置目录、快捷方式和 HKCU 专属配置键等可确认的残留，由你勾选后清理。\n\n" +
                "文件残留可选择直接删除或备份后删除；注册表残留始终先用 reg export 备份到日志目录，再删除。共享组件、用户文档、图纸、HKLM 注册表项和其他软件目录不会被自动删除。\n\n" +
                "是否开始彻底卸载流程？",
                "开始", false);
            if (!confirmed) return;
            ThoroughUninstallWindow window = new ThoroughUninstallWindow(Window.GetWindow(this), _services, app);
            window.ShowDialog();
            if (!_loading) LoadAppsAsync();
        }

        private void SetActionBusy(bool busy, string message)
        {
            _actionBusy = busy;
            _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _progress.IsIndeterminate = busy;
            SetControlsEnabled(!busy && !_loading);
            if (!string.IsNullOrEmpty(message)) _statusText.Text = message;
        }

        private async void StartNormalUninstall(InstalledApp app)
        {
            if (!app.CanUninstall)
            {
                AppDialogs.Info(Window.GetWindow(this), "没有可用的卸载入口",
                    "“" + app.Name + "”没有可用的卸载命令，可能由系统管理、已损坏或已经卸载。");
                return;
            }
            string preview = app.UninstallPreview;
            if (AppSettings.ConfirmBeforeNormalUninstall)
            {
                bool confirmed = AppDialogs.Confirm(Window.GetWindow(this), "普通卸载 " + app.Name,
                    "将调用“" + app.Name + "”自带的卸载程序进行普通卸载。\n\n" +
                    "普通卸载只使用软件官方的卸载流程，不会主动删除额外目录或注册表键。\n\n" +
                    "卸载程序可能会弹出向导、请求管理员权限，或询问是否保留个人数据，请在向导中按需选择。\n\n" +
                    (app.IsStoreApp ? "这是商店应用，将调用系统 Remove-AppxPackage 移除。" : "卸载入口：" + preview),
                    "开始卸载", false);
                if (!confirmed) return;
            }
            if (app.IsStoreApp)
            {
                SetActionBusy(true, "正在移除商店应用“" + app.Name + "”…");
                string error = null;
                bool ok = false;
                try
                {
                    ok = await Task.Run(delegate
                    {
                        string innerError;
                        bool result = _services.Uninstall.LaunchUninstall(app, out innerError);
                        error = innerError;
                        return result;
                    });
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                SetActionBusy(false, null);
                if (!ok)
                {
                    AppDialogs.Error(Window.GetWindow(this), "卸载失败", error ?? "无法移除商店应用。");
                    return;
                }
                AppDialogs.Info(Window.GetWindow(this), "卸载完成", "已移除商店应用“" + app.Name + "”。");
                LoadAppsAsync();
                return;
            }

            string launchError;
            if (!_services.Uninstall.LaunchUninstall(app, out launchError))
            {
                AppDialogs.Error(Window.GetWindow(this), "无法启动卸载程序",
                    (launchError ?? "未能启动卸载程序。") + "\n\n卸载入口：" + preview);
                return;
            }
            _services.Log.Write("卸载", app.Name, 0, "已启动", "普通卸载：" + preview);
            _statusText.Text = "已启动“" + app.Name + "”的卸载程序。请在卸载向导中完成操作，完成后列表会自动刷新。";
            WatchRemovalAsync(app);
        }

        private async void WatchRemovalAsync(InstalledApp app)
        {
            for (int i = 0; i < 90; i++)
            {
                await Task.Delay(2000);
                bool installed;
                try
                {
                    installed = await Task.Run(delegate { return _services.Uninstall.IsStillInstalled(app); });
                }
                catch
                {
                    return;
                }
                if (!installed)
                {
                    _statusText.Text = "已检测到“" + app.Name + "”卸载完成，正在刷新列表…";
                    if (!_loading) LoadAppsAsync();
                    return;
                }
            }
            _statusText.Text = "尚未检测到“" + app.Name + "”卸载完成（可能仍在等待向导、已取消或已离开）。完成后可点击“刷新列表”。";
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class CleanupPage : UserControl, INavPage
    {
        private sealed class CardRefs
        {
            public TextBlock SizeText;
            public TextBlock DetailText;
            public CheckBox Check;
            public Button DetailsButton;
            public Border Card;
        }

        private sealed class CleanSummary
        {
            public long BytesFreed;
            public int Deleted;
            public int Skipped;
            public int Failed;
            public int RemovedDirs;
            public bool Canceled;
            public List<string> Failures = new List<string>();
        }

        private readonly AppServices _services;
        private readonly CleanupMode _mode;
        private readonly WrapPanel _drivePanel = new WrapPanel();
        private readonly StackPanel _recommendedPanel = new StackPanel();
        private readonly StackPanel _confirmPanel = new StackPanel();
        private readonly TextBlock _recommendedHint = Ui.Text("系统与软件的可再生缓存，可安全清理。", 12, "MutedBrush", false);
        private readonly TextBlock _confirmHint = Ui.Text("清理前请核对，删除后可能无法恢复，需要二次确认。", 12, "MutedBrush", false);
        private readonly TextBlock _summaryText = Ui.Text("请先选择磁盘范围并扫描。", 12.5, "TextBrush", true);
        private readonly TextBlock _statusText = Ui.Text("", 12, "MutedBrush", false);
        private readonly Button _scanButton;
        private readonly Button _cancelButton;
        private readonly Button _cleanButton;
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly List<CleanupItem> _items = new List<CleanupItem>();
        private readonly Dictionary<CleanupItem, CardRefs> _cards = new Dictionary<CleanupItem, CardRefs>();
        private readonly List<RadioButton> _driveRadios = new List<RadioButton>();
        private readonly RuleScanner _ruleScanner = new RuleScanner();
        private string _selectedDrive = "C";
        private string _selectedApp;
        private bool _initialized;
        private bool _suppressAutoScan;
        private bool _busy;
        private CancellationTokenSource _cts;
        private SelectionPolicy _lastPolicy = SelectionPolicy.Recommended;

        public CleanupPage(AppServices services, CleanupMode mode)
        {
            _services = services;
            _mode = mode;

            StackPanel page = new StackPanel();
            page.Margin = new Thickness(28, 24, 28, 28);
            if (mode == CleanupMode.AllDrives)
            {
                page.Children.Add(Ui.PageHeader("磁盘清理",
                    "按磁盘扫描系统与软件的可再生缓存、日志、临时文件和旧版本残留。C 盘规则会自动跳过受保护目录；删除方式可在确认窗口选择直接删除或备份后删除。"));
            }
            else
            {
                page.Children.Add(Ui.PageHeader("微信 / QQ 专清",
                    "先选择微信或 QQ，只扫描所选应用；缓存可直接清理，聊天文件、图片、视频和接收文件默认不勾选，并需要额外确认。"));
                page.Children.Add(BuildNotice());
            }

            if (mode == CleanupMode.WeChatQQ)
            {
                page.Children.Add(Ui.SectionHeader("清理应用", "先选择要扫描的微信或 QQ，只扫描该应用，不扫描其他磁盘，也无需选择磁盘。"));
            }
            else
            {
                page.Children.Add(Ui.SectionHeader("清理范围", "扫描只针对所选磁盘生效，可逐盘单独清理。"));
            }
            Border scopeCard = new Border();
            Style cardStyle = Ui.Style("CardBorder");
            if (cardStyle != null) scopeCard.Style = cardStyle;
            scopeCard.Padding = new Thickness(16, 14, 16, 8);
            StackPanel scopePanel = new StackPanel();
            _drivePanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            scopePanel.Children.Add(_drivePanel);

            StackPanel actionRow = new StackPanel();
            actionRow.Orientation = Orientation.Horizontal;
            actionRow.Margin = new Thickness(0, 8, 0, 6);
            _scanButton = Ui.Button(mode == CleanupMode.WeChatQQ ? "扫描当前应用" : "扫描当前磁盘", "PrimaryButton", OnScanClick);
            _scanButton.MinWidth = 120;
            actionRow.Children.Add(_scanButton);
            _cancelButton = Ui.Button("取消", "SecondaryButton", OnCancelClick);
            _cancelButton.MinWidth = 76;
            _cancelButton.Margin = new Thickness(8, 0, 0, 0);
            _cancelButton.Visibility = Visibility.Collapsed;
            actionRow.Children.Add(_cancelButton);
            _cleanButton = Ui.Button("清理所选", "DangerButton", OnCleanClick);
            _cleanButton.MinWidth = 120;
            _cleanButton.Margin = new Thickness(8, 0, 0, 0);
            _cleanButton.IsEnabled = false;
            actionRow.Children.Add(_cleanButton);
            _summaryText.Margin = new Thickness(16, 0, 0, 0);
            actionRow.Children.Add(_summaryText);
            scopePanel.Children.Add(actionRow);
            _progress.Height = 4;
            _progress.Visibility = Visibility.Collapsed;
            scopePanel.Children.Add(_progress);
            _statusText.Margin = new Thickness(0, 8, 0, 2);
            scopePanel.Children.Add(_statusText);
            scopeCard.Child = scopePanel;
            page.Children.Add(scopeCard);
            page.Children.Add(BuildGlobalSelectionBar());

            page.Children.Add(Ui.SectionHeader("推荐清理项", "选择需要清理的项目；每项均可点击“定位”查看原始路径。"));
            _recommendedHint.Margin = new Thickness(0, -2, 0, 8);
            page.Children.Add(_recommendedHint);
            page.Children.Add(BuildSectionActions(true));
            page.Children.Add(_recommendedPanel);

            page.Children.Add(Ui.SectionHeader("需确认清理项", null));
            _confirmHint.Margin = new Thickness(0, -2, 0, 8);
            page.Children.Add(_confirmHint);
            page.Children.Add(BuildSectionActions(false));
            page.Children.Add(_confirmPanel);

            page.Children.Add(BuildFooterNote());
            Content = Ui.Scroll(page);

            if (mode == CleanupMode.WeChatQQ)
            {
                _summaryText.Text = "请选择微信或 QQ 后扫描。";
            }
            BuildDrivePills();
            UpdateActionButtons();
        }

        private FrameworkElement BuildNotice()
        {
            Border border = new Border();
            Style style = Ui.Style("CardBorder");
            if (style != null) border.Style = style;
            border.Padding = new Thickness(16, 12, 16, 12);
            border.Margin = new Thickness(0, 0, 0, 16);
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.Text("微信 / QQ 清理说明", 13, "TextBrush", true));
            TextBlock note = Ui.Text(
                "• 数据库、账号配置、备份和用户文档不会被规则扫描。\n" +
                "• 安全缓存（cache、temp、AppWebCache、nt_temp 等）默认可勾选。\n" +
                "• 聊天附件、图片、视频、接收文件属于需确认项目，默认不勾选；清理时可在确认窗口选择直接删除或备份后删除。",
                12, "MutedBrush", false);
            note.LineHeight = 21;
            note.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(note);
            border.Child = panel;
            return border;
        }

        private FrameworkElement BuildFooterNote()
        {
            TextBlock note = Ui.Text(
                "安全说明：规则扫描不会跟随联接点或云占位文件；磁盘根目录、Windows、Program Files、ProgramData、" +
                "用户个人文件夹等受保护位置不会被当作清理根目录。C 盘项目、需确认项目与系统操作还会弹出独立二次确认；" +
                "默认直接删除且不创建备份，也可以在确认窗口选择备份后删除（备份默认保留 30 天）。",
                11.5, "MutedBrush", false);
            note.LineHeight = 19;
            note.Margin = new Thickness(0, 14, 0, 0);
            return note;
        }

        private void BuildDrivePills()
        {
            _drivePanel.Children.Clear();
            _driveRadios.Clear();
            _suppressAutoScan = true;
            try
            {
                List<DriveInfoModel> drives = _services.Drives.GetFixedDrives();
                string groupName = "cleanupDrive_" + Guid.NewGuid().ToString("N");
                if (_mode == CleanupMode.WeChatQQ)
                {
                    _selectedApp = null;
                    AddDrivePill("微信", "微信", groupName);
                    AddDrivePill("QQ", "QQ", groupName);
                    return;
                }

                char wanted = 'C';
                if (_services.RequestedCleanupDrive.HasValue)
                {
                    wanted = char.ToUpperInvariant(_services.RequestedCleanupDrive.Value);
                    _services.RequestedCleanupDrive = null;
                }
                bool present = false;
                for (int i = 0; i < drives.Count; i++)
                {
                    if (char.ToUpperInvariant(drives[i].Letter) == wanted) present = true;
                }
                if (!present && drives.Count > 0) wanted = char.ToUpperInvariant(drives[0].Letter);
                _selectedDrive = wanted.ToString();

                for (int i = 0; i < drives.Count; i++)
                {
                    AddDrivePill(drives[i].Letter.ToString(), drives[i].Letter + " 盘 · " + drives[i].FreeText, groupName);
                }
                if (drives.Count == 0)
                {
                    _drivePanel.Children.Add(Ui.Text("未检测到固定磁盘。", 13, "MutedBrush", false));
                }

                for (int i = 0; i < _driveRadios.Count; i++)
                {
                    RadioButton button = _driveRadios[i];
                    if (string.Equals(button.Tag as string, _selectedDrive, StringComparison.OrdinalIgnoreCase))
                    {
                        button.IsChecked = true;
                        break;
                    }
                }
            }
            finally
            {
                _suppressAutoScan = false;
            }
        }

        private void AddDrivePill(string value, string label, string groupName)
        {
            RadioButton button = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) button.Style = style;
            button.GroupName = groupName;
            button.Content = label;
            button.Tag = value;
            button.Checked += OnDriveChecked;
            _drivePanel.Children.Add(button);
            _driveRadios.Add(button);
        }

        private void OnDriveChecked(object sender, RoutedEventArgs e)
        {
            if (_suppressAutoScan) return;
            RadioButton button = sender as RadioButton;
            if (button == null) return;
            string value = button.Tag as string;
            if (string.IsNullOrEmpty(value)) return;
            if (_mode == CleanupMode.WeChatQQ)
            {
                if (_initialized && !_busy && !string.Equals(value, _selectedApp, StringComparison.OrdinalIgnoreCase))
                {
                    _selectedApp = value;
                    if (AppSettings.AutoScanOnDriveChange)
                    {
                        BeginScan();
                    }
                    else
                    {
                        _statusText.Text = "已选择" + value + "，点击“扫描当前应用”开始扫描。";
                        _summaryText.Text = "等待扫描";
                        UpdateActionButtons();
                    }
                }
                else
                {
                    _selectedApp = value;
                }
                return;
            }
            if (_initialized && !_busy && !string.Equals(value, _selectedDrive, StringComparison.OrdinalIgnoreCase))
            {
                _selectedDrive = value;
                if (AppSettings.AutoScanOnDriveChange) BeginScan();
            }
        }

        public void OnNavigatedTo()
        {
            if (!_initialized)
            {
                _initialized = true;
                if (_mode == CleanupMode.WeChatQQ)
                {
                    _statusText.Text = "请先选择微信或 QQ。";
                    _summaryText.Text = "请选择微信或 QQ 后扫描。";
                    UpdateActionButtons();
                    return;
                }
                BeginScan();
                return;
            }
            if (_mode == CleanupMode.WeChatQQ)
            {
                if (!_busy && !string.IsNullOrEmpty(_selectedApp) && _lastPolicy != AppSettings.DefaultSelectionMode)
                {
                    BeginScan();
                }
                return;
            }
            if (!_busy && _lastPolicy != AppSettings.DefaultSelectionMode)
            {
                BeginScan();
                return;
            }
            if (_mode == CleanupMode.AllDrives && _services.RequestedCleanupDrive.HasValue && !_busy)
            {
                char wanted = char.ToUpperInvariant(_services.RequestedCleanupDrive.Value);
                _services.RequestedCleanupDrive = null;
                string value = wanted.ToString();
                if (!string.Equals(value, _selectedDrive, StringComparison.OrdinalIgnoreCase))
                {
                    _selectedDrive = value;
                    _suppressAutoScan = true;
                    try
                    {
                        for (int i = 0; i < _driveRadios.Count; i++)
                        {
                            if (string.Equals(_driveRadios[i].Tag as string, value, StringComparison.OrdinalIgnoreCase))
                            {
                                _driveRadios[i].IsChecked = true;
                                break;
                            }
                        }
                    }
                    finally
                    {
                        _suppressAutoScan = false;
                    }
                    BeginScan();
                }
            }
        }

        private List<CleanupRule> BuildRules()
        {
            if (_mode == CleanupMode.AllDrives)
            {
                if (string.IsNullOrEmpty(_selectedDrive)) return new List<CleanupRule>();
                return _services.Rules.BuildRulesForDrive(_selectedDrive[0]);
            }

            if (string.IsNullOrEmpty(_selectedApp)) return new List<CleanupRule>();
            List<CleanupRule> all = _services.Rules.BuildWeChatRules();
            List<CleanupRule> filtered = new List<CleanupRule>();
            for (int i = 0; i < all.Count; i++)
            {
                CleanupRule rule = all[i];
                if (string.Equals(rule.Category, _selectedApp, StringComparison.OrdinalIgnoreCase))
                {
                    filtered.Add(rule);
                }
            }
            return filtered;
        }

        private void BeginScan()
        {
            if (_busy) return;
            if (_mode == CleanupMode.WeChatQQ && string.IsNullOrEmpty(_selectedApp))
            {
                _statusText.Text = "请先选择微信或 QQ。";
                _summaryText.Text = "请选择微信或 QQ 后扫描。";
                UpdateActionButtons();
                return;
            }
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            SetBusy(true, true);
            _recommendedPanel.Children.Clear();
            _confirmPanel.Children.Clear();
            _cards.Clear();
            _items.Clear();
            _statusText.Text = "正在准备扫描规则…";
            _summaryText.Text = "正在扫描…";

            List<CleanupRule> rules = BuildRules();
            for (int i = 0; i < rules.Count; i++)
            {
                CleanupItem item = new CleanupItem(rules[i]);
                _items.Add(item);
                item.PropertyChanged += OnItemPropertyChanged;
                AddItemCard(item);
            }
            UpdateSectionHints();
            UpdateActionButtons();

            if (_items.Count == 0)
            {
                _statusText.Text = "当前范围没有可清理的规则。";
                _summaryText.Text = "没有可清理项";
                SetBusy(false, false);
                RebuildEmptyState();
                return;
            }

            List<CleanupItem> scanItems = new List<CleanupItem>(_items);
            RunScan(scanItems, token);
        }

        private async void RunScan(List<CleanupItem> scanItems, CancellationToken token)
        {
            SelectionPolicy policy = AppSettings.DefaultSelectionMode;
            _lastPolicy = policy;
            try
            {
                List<ScanSnapshot> snapshots = await Task.Run(delegate
                {
                    List<ScanSnapshot> results = new List<ScanSnapshot>();
                    for (int i = 0; i < scanItems.Count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        CleanupItem item = scanItems[i];
                        ScanSnapshot snapshot = _ruleScanner.Scan(item.Rule, token);
                        results.Add(snapshot);
                        int done = i + 1;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_busy) _statusText.Text = "正在扫描 (" + done + "/" + scanItems.Count + ")：" + item.Name;
                        }));
                    }
                    return results;
                }, token);

                for (int i = 0; i < scanItems.Count && i < snapshots.Count; i++)
                {
                    scanItems[i].ApplyScan(snapshots[i], policy);
                    UpdateCard(scanItems[i]);
                }
                for (int i = scanItems.Count - 1; i >= 0; i--)
                {
                    CleanupItem scanned = scanItems[i];
                    if (scanned.HasScanned && !scanned.HasError && scanned.FileCount == 0) RemoveEmptyItem(scanned);
                }
                _statusText.Text = "扫描完成。请核对清理项后点击“清理所选”。";
            }
            catch (OperationCanceledException)
            {
                _statusText.Text = "扫描已取消。";
            }
            catch (Exception ex)
            {
                _statusText.Text = "扫描失败：" + ex.Message;
            }
            finally
            {
                SetBusy(false, false);
                UpdateSummary();
                UpdateActionButtons();
            }
        }

        private void RebuildEmptyState()
        {
            if (_items.Count == 0)
            {
                TextBlock empty = Ui.Text(_mode == CleanupMode.WeChatQQ
                    ? "未检测到" + (_selectedApp ?? "微信或 QQ") + "的清理位置。"
                    : "当前磁盘没有可清理的规则。", 13, "MutedBrush", false);
                empty.Margin = new Thickness(0, 8, 0, 10);
                _recommendedPanel.Children.Add(empty);
            }
        }

        private void UpdateSectionHints()
        {
            _recommendedHint.Text = _mode == CleanupMode.WeChatQQ
                ? "微信 / QQ 缓存与可再生成文件，扫描后默认勾选。"
                : "系统与软件的可再生缓存，扫描后默认勾选；仍可逐项取消。";
            _confirmHint.Text = _mode == CleanupMode.WeChatQQ
                ? "聊天文件、图片、视频与接收文件；默认不勾选，清理时可选择直接删除或备份后删除。"
                : "默认不勾选，清理前会要求逐类确认。";
        }

        private FrameworkElement BuildGlobalSelectionBar()
        {
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Margin = new Thickness(0, 2, 0, 8);
            row.Children.Add(Ui.Text("当前页面选择：", 12, "MutedBrush", false));
            AddSelectionLink(row, "全选", null, 0);
            AddSelectionLink(row, "反选", null, 1);
            AddSelectionLink(row, "清空选择", null, 2);
            TextBlock hint = Ui.Text("只作用于已扫描且有内容的清理项", 11.5, "MutedBrush", false);
            hint.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(hint);
            return row;
        }

        private FrameworkElement BuildSectionActions(bool recommended)
        {
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Margin = new Thickness(0, -2, 0, 8);
            row.Children.Add(Ui.Text("本分区选择：", 12, "MutedBrush", false));
            AddSelectionLink(row, "全选", recommended, 0);
            AddSelectionLink(row, "反选", recommended, 1);
            AddSelectionLink(row, "清空选择", recommended, 2);
            return row;
        }

        private void AddSelectionLink(StackPanel row, string text, bool? section, int action)
        {
            Button link = Ui.Link(text, null);
            link.Margin = new Thickness(8, 0, 0, 0);
            link.Click += delegate { ApplySelection(section, action); };
            row.Children.Add(link);
        }

        private void ApplySelection(bool? recommendedSection, int action)
        {
            if (_busy) return;
            for (int i = 0; i < _items.Count; i++)
            {
                CleanupItem item = _items[i];
                if (!item.HasScanned || !item.CanSelect) continue;
                bool isRecommended = item.Risk == RiskLevel.Safe && !item.RequiresCheckConfirmation;
                if (recommendedSection.HasValue && recommendedSection.Value != isRecommended) continue;
                if (action == 0) item.SetAllFilesSelected(true);
                else if (action == 1) item.InvertFilesSelection();
                else item.SetAllFilesSelected(false);
                UpdateCard(item);
            }
            UpdateSummary();
            UpdateActionButtons();
        }

        private void AddItemCard(CleanupItem item)
        {
            Border card = new Border();
            Style cardStyle = Ui.Style("CardBorder");
            if (cardStyle != null) card.Style = cardStyle;
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Margin = new Thickness(0, 0, 0, 10);

            Grid grid = new Grid();
            grid.DataContext = item;
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(28)));
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(48)));
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(172)));
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(82)));
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(58)));

            CheckBox check = new CheckBox();
            check.VerticalAlignment = VerticalAlignment.Top;
            check.Margin = new Thickness(0, 8, 0, 0);
            check.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsChecked") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            check.SetBinding(UIElement.IsEnabledProperty, new Binding("CanSelect"));
            grid.Children.Add(check);

            Border iconBox = new Border();
            iconBox.Width = 40;
            iconBox.Height = 40;
            iconBox.CornerRadius = new CornerRadius(10);
            iconBox.Background = Ui.Hex(item.AccentColor);
            iconBox.VerticalAlignment = VerticalAlignment.Top;
            iconBox.Margin = new Thickness(0, 0, 8, 0);
            iconBox.Child = Ui.Glyph(item.Glyph, 18, "TextBrush");
            Grid.SetColumn(iconBox, 1);
            grid.Children.Add(iconBox);

            StackPanel info = new StackPanel();
            StackPanel nameRow = new StackPanel();
            nameRow.Orientation = Orientation.Horizontal;
            nameRow.Children.Add(Ui.Text(item.Name, 14, "TextBrush", true));
            Border badge = Ui.Badge(item.RiskLabel,
                item.IsConfirm ? "ConfirmBadgeBgBrush" : "SafeBadgeBgBrush",
                item.IsConfirm ? "YellowBrush" : "GreenBrush");
            badge.Margin = new Thickness(8, 0, 0, 0);
            nameRow.Children.Add(badge);
            info.Children.Add(nameRow);
            TextBlock desc = Ui.Text(item.Description, 12, "MutedBrush", false);
            desc.Margin = new Thickness(0, 4, 0, 0);
            desc.LineHeight = 18;
            info.Children.Add(desc);
            if (!string.IsNullOrEmpty(item.CheckWarning))
            {
                TextBlock warning = Ui.Text(item.CheckWarning, 11.5, "YellowBrush", false);
                warning.Margin = new Thickness(0, 3, 0, 0);
                info.Children.Add(warning);
            }
            Grid.SetColumn(info, 2);
            grid.Children.Add(info);

            StackPanel sizePanel = new StackPanel();
            sizePanel.HorizontalAlignment = HorizontalAlignment.Right;
            sizePanel.VerticalAlignment = VerticalAlignment.Center;
            TextBlock sizeText = Ui.Text("未扫描", 14, "TextBrush", true);
            sizeText.HorizontalAlignment = HorizontalAlignment.Right;
            sizePanel.Children.Add(sizeText);
            TextBlock detailText = Ui.Text("点击扫描后估算", 11.5, "MutedBrush", false);
            detailText.HorizontalAlignment = HorizontalAlignment.Right;
            detailText.Margin = new Thickness(0, 3, 0, 0);
            sizePanel.Children.Add(detailText);
            Grid.SetColumn(sizePanel, 3);
            grid.Children.Add(sizePanel);

            Button details = Ui.Link("查看文件", null);
            details.VerticalAlignment = VerticalAlignment.Center;
            details.HorizontalAlignment = HorizontalAlignment.Right;
            details.Margin = new Thickness(6, 0, 0, 0);
            CleanupItem detailsItem = item;
            details.Click += delegate { OnDetailsClick(detailsItem); };
            if (item.Kind != RuleKind.Files) details.Visibility = Visibility.Collapsed;
            Grid.SetColumn(details, 4);
            grid.Children.Add(details);

            Button locate = Ui.Link("定位", null);
            locate.VerticalAlignment = VerticalAlignment.Center;
            locate.HorizontalAlignment = HorizontalAlignment.Right;
            locate.Margin = new Thickness(6, 0, 0, 0);
            CleanupItem captured = item;
            locate.Click += delegate { AppDialogs.ShowCleanupLocations(Window.GetWindow(this), captured); };
            Grid.SetColumn(locate, 5);
            grid.Children.Add(locate);

            card.Child = grid;

            CardRefs refs = new CardRefs();
            refs.SizeText = sizeText;
            refs.DetailText = detailText;
            refs.Check = check;
            refs.DetailsButton = details;
            refs.Card = card;
            _cards[item] = refs;

            if (item.Risk == RiskLevel.Safe && !item.RequiresCheckConfirmation) _recommendedPanel.Children.Add(card);
            else _confirmPanel.Children.Add(card);
        }

        private void OnDetailsClick(CleanupItem item)
        {
            if (item == null) return;
            string scopeName = _mode == CleanupMode.WeChatQQ ? "当前应用" : "当前磁盘";
            if (!item.HasScanned)
            {
                AppDialogs.Info(Window.GetWindow(this), "尚未扫描", "请先扫描" + scopeName + "，再查看文件明细。");
                return;
            }
            if (item.Files.Count == 0)
            {
                AppDialogs.Info(Window.GetWindow(this), "没有文件", "该清理项在" + scopeName + "没有找到可清理的文件。");
                return;
            }
            FileSelectionWindow dialog = new FileSelectionWindow(Window.GetWindow(this), _services, item);
            dialog.ShowDialog();
            UpdateCard(item);
            UpdateSummary();
            UpdateActionButtons();
        }

        private void OnItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            CleanupItem item = sender as CleanupItem;
            if (item == null) return;
            UpdateCard(item);
            UpdateSummary();
            UpdateActionButtons();
        }

        private void RemoveEmptyItem(CleanupItem item)
        {
            CardRefs refs;
            if (_cards.TryGetValue(item, out refs))
            {
                if (refs.Card != null)
                {
                    _recommendedPanel.Children.Remove(refs.Card);
                    _confirmPanel.Children.Remove(refs.Card);
                }
                _cards.Remove(item);
            }
            _items.Remove(item);
        }

        private void UpdateCard(CleanupItem item)
        {
            CardRefs refs;
            if (!_cards.TryGetValue(item, out refs)) return;
            if (item.HasScanned)
            {
                if (refs.DetailsButton != null) refs.DetailsButton.Content = "查看文件 (" + item.FileCount + ")";
                refs.SizeText.Text = item.SelectedBytes > 0 ? item.SelectedBytesText : item.BytesText;
                if (item.HasError)
                {
                    refs.DetailText.Text = "扫描受限";
                    Ui.UseResource(refs.SizeText, TextBlock.ForegroundProperty, "YellowBrush");
                }
                else
                {
                    if (item.Kind == RuleKind.Files && item.SelectedCount > 0 && item.SelectedCount < item.FileCount)
                    {
                        refs.DetailText.Text = "已选 " + item.SelectedCount + " / 共 " + item.FileCount + " 个文件";
                    }
                    else
                    {
                        refs.DetailText.Text = item.FileCountText;
                    }
                    Ui.UseResource(refs.SizeText, TextBlock.ForegroundProperty, item.Bytes > 0 ? "TextBrush" : "MutedBrush");
                }
            }
            else
            {
                if (refs.DetailsButton != null) refs.DetailsButton.Content = "查看文件";
                refs.SizeText.Text = "未扫描";
                refs.DetailText.Text = "点击扫描后估算";
                Ui.UseResource(refs.SizeText, TextBlock.ForegroundProperty, "MutedBrush");
            }
        }

        private void UpdateSummary()
        {
            if (_mode == CleanupMode.WeChatQQ && string.IsNullOrEmpty(_selectedApp))
            {
                _summaryText.Text = "请选择微信或 QQ 后扫描。";
                return;
            }
            int selectedCount = 0;
            int selectedFiles = 0;
            long selectedBytes = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsSelected && _items[i].CanSelect)
                {
                    selectedCount++;
                    selectedFiles += _items[i].SelectedCount;
                    selectedBytes += _items[i].SelectedBytes;
                }
            }
            if (_items.Count == 0)
            {
                _summaryText.Text = "没有可清理项";
            }
            else if (_busy)
            {
                _summaryText.Text = "正在扫描…";
            }
            else
            {
                _summaryText.Text = "已选 " + selectedCount + " 项 / " + selectedFiles + " 个文件 · 预计释放 " + SizeUtil.Format(selectedBytes);
            }
        }

        private void UpdateActionButtons()
        {
            bool hasSelected = false;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsSelected && _items[i].CanSelect && _items[i].HasScanned)
                {
                    hasSelected = true;
                    break;
                }
            }
            _cleanButton.IsEnabled = !_busy && hasSelected;
            bool hasScope = _mode != CleanupMode.WeChatQQ || !string.IsNullOrEmpty(_selectedApp);
            _scanButton.IsEnabled = !_busy && hasScope;
            _cancelButton.Visibility = _busy ? Visibility.Visible : Visibility.Collapsed;
            _cancelButton.IsEnabled = _busy;
            for (int i = 0; i < _driveRadios.Count; i++) _driveRadios[i].IsEnabled = !_busy;
        }

        private void SetBusy(bool busy, bool scanning)
        {
            _busy = busy;
            _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _progress.IsIndeterminate = busy;
            UpdateActionButtons();
            if (scanning && busy) _statusText.Text = "正在扫描…";
        }

        private void OnScanClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            BeginScan();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            if (_cts != null && _busy)
            {
                _cts.Cancel();
                _statusText.Text = "正在取消…";
            }
        }

        private async void OnCleanClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            List<CleanupItem> selected = new List<CleanupItem>();
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsSelected && _items[i].CanSelect && _items[i].HasScanned) selected.Add(_items[i]);
            }
            if (selected.Count == 0)
            {
                AppDialogs.Info(Window.GetWindow(this), "没有选中清理项", "请先扫描并勾选需要清理的项目。");
                return;
            }
            CleanupConfirmWindow confirm = new CleanupConfirmWindow(Window.GetWindow(this), selected, _services.Backup.Root);
            confirm.ShowDialog();
            if (!confirm.Confirmed) return;
            DeleteStrategy strategy = confirm.Strategy;

            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            SetBusy(true, false);
            _statusText.Text = "正在清理所选项目…";
            _summaryText.Text = "正在清理…";

            try
            {
                List<CleanupItem> cleanItems = new List<CleanupItem>(selected);
                CleanSummary summary = await Task.Run(delegate
                {
                    CleanSummary total = new CleanSummary();
                    for (int i = 0; i < cleanItems.Count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        CleanupItem item = cleanItems[i];
                        int index = i;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_busy) _statusText.Text = "正在清理 (" + (index + 1) + "/" + cleanItems.Count + ")：" + item.Name;
                        }));
                        CleanResult result = _services.Cleaner.Clean(item, token, null, strategy);
                        total.BytesFreed += result.BytesFreed;
                        total.Deleted += result.Deleted;
                        total.Skipped += result.Skipped;
                        total.Failed += result.Failed;
                        total.RemovedDirs += result.RemovedDirectories;
                        total.Canceled = total.Canceled || result.Canceled;
                        total.Failures.AddRange(result.FailureSummaries);
                    }
                    return total;
                }, token);

                string message = "清理完成。\n\n";
                if (summary.BytesFreed > 0)
                    message += (strategy == DeleteStrategy.Direct ? "已直接删除并释放：" : "已备份并释放：") + SizeUtil.Format(summary.BytesFreed) + "\n";
                if (strategy == DeleteStrategy.Backup)
                    message += "备份目录：" + _services.Backup.Root + "（可在设置中打开；默认保留 30 天）\n";
                message += "删除文件：" + summary.Deleted + "，跳过：" + summary.Skipped + "，失败：" + summary.Failed;
                if (summary.Canceled) message += "\n\n已按请求取消，部分项目可能已处理。";
                if (summary.Failures.Count > 0)
                {
                    message += "\n\n失败示例：\n" + string.Join("\n", summary.Failures.GetRange(0, Math.Min(5, summary.Failures.Count)).ToArray());
                }
                AppDialogs.Info(Window.GetWindow(this), "清理结果", message);
            }
            catch (OperationCanceledException)
            {
                AppDialogs.Info(Window.GetWindow(this), "已取消", "清理已取消，已完成的项目不会回滚。");
            }
            catch (Exception ex)
            {
                AppDialogs.Error(Window.GetWindow(this), "清理失败", ex.Message);
            }
            finally
            {
                SetBusy(false, false);
            }

            _statusText.Text = "正在重新扫描清理后的状态…";
            BeginScan();
        }
    }
}

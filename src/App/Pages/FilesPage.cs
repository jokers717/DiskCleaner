using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class FilesPage : UserControl, INavPage
    {
        private readonly AppServices _services;
        private readonly WrapPanel _drivePanel = new WrapPanel();
        private readonly WrapPanel _largeSizePanel = new WrapPanel();
        private readonly WrapPanel _dupSizePanel = new WrapPanel();
        private readonly StackPanel _largePanel = new StackPanel();
        private readonly StackPanel _dupPanel = new StackPanel();
        private readonly StackPanel _dupGroupsPanel = new StackPanel();
        private readonly RadioButton _tabLarge = new RadioButton();
        private readonly RadioButton _tabDup = new RadioButton();
        private readonly List<RadioButton> _driveRadios = new List<RadioButton>();
        private readonly List<RadioButton> _sizeRadios = new List<RadioButton>();
        private readonly StackPanel _largeListPanel = new StackPanel();
        private readonly HashSet<string> _expandedLargeDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _largeShowAllFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _largeShowAllDirs;
        private readonly List<CheckBox> _dupFolderChecks = new List<CheckBox>();
        private readonly List<List<DuplicateFileEntry>> _dupFolderCheckFiles = new List<List<DuplicateFileEntry>>();
        private readonly TextBlock _largeSummary = Ui.Text("尚未扫描。", 12.5, "TextBrush", true);
        private readonly TextBlock _dupSummary = Ui.Text("尚未扫描。", 12.5, "TextBrush", true);
        private readonly TextBlock _largeStatus = Ui.Text("", 12, "MutedBrush", false);
        private readonly TextBlock _dupStatus = Ui.Text("", 12, "MutedBrush", false);
        private readonly ProgressBar _largeProgress = new ProgressBar();
        private readonly ProgressBar _dupProgress = new ProgressBar();
        private readonly DispatcherTimer _scanTimer = new DispatcherTimer();
        private Button _scanLargeButton;
        private Button _cancelLargeButton;
        private Button _cleanLargeButton;
        private Button _scanDupButton;
        private Button _cancelDupButton;
        private Button _cleanDupButton;
        private List<LargeFileEntry> _largeEntries = new List<LargeFileEntry>();
        private List<DuplicateGroup> _dupGroups = new List<DuplicateGroup>();
        private char _drive = 'C';
        private long _largeMinSize = 100L * 1024 * 1024;
        private long _dupMinSize = 50L * 1024 * 1024;
        private bool _initialized;
        private bool _suppress;
        private bool _busy;
        private bool _canCancel;
        private bool _syncingSettings;
        private bool _largeScanned;
        private bool _dupScanned;
        private string _activeMode = "";
        private CancellationTokenSource _cts;
        private DateTime _scanStarted;

        public FilesPage(AppServices services)
        {
            _services = services;
            _largeMinSize = (long)AppSettings.LargeMinMegabytes * 1024L * 1024L;
            _dupMinSize = (long)AppSettings.DuplicateMinMegabytes * 1024L * 1024L;
            _scanTimer.Interval = TimeSpan.FromSeconds(1);
            _scanTimer.Tick += OnScanTimerTick;

            if (_services.RequestedFilesDrive.HasValue)
            {
                _drive = char.ToUpperInvariant(_services.RequestedFilesDrive.Value);
                _services.RequestedFilesDrive = null;
            }

            StackPanel page = new StackPanel();
            page.Margin = new Thickness(28, 24, 28, 28);
            page.Children.Add(Ui.PageHeader("大文件与重复文件",
                "按大小或内容哈希查找文件，扫描范围排除系统目录。删除方式可在确认窗口选择直接删除或备份后删除（备份可在“设置 → 打开备份目录”找回）；勾选标记为重要文件时需要额外确认。"));

            Border scopeCard = new Border();
            Style cardStyle = Ui.Style("CardBorder");
            if (cardStyle != null) scopeCard.Style = cardStyle;
            scopeCard.Padding = new Thickness(16, 12, 16, 12);
            StackPanel scopePanel = new StackPanel();
            scopePanel.Children.Add(Ui.Text("选择扫描磁盘", 13, "TextBrush", true));
            _drivePanel.Margin = new Thickness(0, 8, 0, 0);
            scopePanel.Children.Add(_drivePanel);
            scopeCard.Child = scopePanel;
            page.Children.Add(scopeCard);

            StackPanel tabRow = new StackPanel();
            tabRow.Orientation = Orientation.Horizontal;
            tabRow.Margin = new Thickness(0, 16, 0, 0);
            _tabLarge.Content = "大文件";
            _tabDup.Content = "重复文件";
            _tabLarge.GroupName = "filesTab";
            _tabDup.GroupName = "filesTab";
            Style pill = Ui.Style("PillRadio");
            if (pill != null)
            {
                _tabLarge.Style = pill;
                _tabDup.Style = pill;
            }
            _tabLarge.Checked += delegate { ShowTab("large"); };
            _tabDup.Checked += delegate { ShowTab("dup"); };
            tabRow.Children.Add(_tabLarge);
            tabRow.Children.Add(_tabDup);
            page.Children.Add(tabRow);

            BuildLargePanel();
            BuildDuplicatePanel();
            page.Children.Add(_largePanel);
            page.Children.Add(_dupPanel);

            TextBlock note = Ui.Text(
                "大文件扫描会跳过 Windows、Program Files、ProgramData、Recovery、System Volume Information 等顶层系统目录；" +
                "重复文件扫描仅比较文件大小与内容，不负责判断文件用途，清理前请逐项核对。",
                11.5, "MutedBrush", false);
            note.LineHeight = 19;
            note.Margin = new Thickness(0, 12, 0, 0);
            page.Children.Add(note);

            Content = Ui.Scroll(page);

            BuildDrivePills();
            _suppress = true;
            try
            {
                _tabLarge.IsChecked = true;
            }
            finally
            {
                _suppress = false;
            }
            ShowTab("large");
            UpdateAllSummaries();
        }

        private void BuildLargePanel()
        {
            _largePanel.Margin = new Thickness(0, 8, 0, 0);
            _largePanel.Children.Add(Ui.Text("最小文件大小", 12.5, "MutedBrush", false));
            _largeSizePanel.Margin = new Thickness(0, 7, 0, 0);
            AddSizePills(_largeSizePanel, "largeSize", new long[] { 100L * 1024 * 1024, 500L * 1024 * 1024, 1024L * 1024 * 1024, 2048L * 1024 * 1024 }, new string[] { "100 MB", "500 MB", "1 GB", "2 GB" }, _largeMinSize, true);
            _largePanel.Children.Add(_largeSizePanel);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 8, 0, 0);
            _scanLargeButton = Ui.Button("扫描大文件", "PrimaryButton", OnScanLargeClick);
            _scanLargeButton.MinWidth = 112;
            actions.Children.Add(_scanLargeButton);
            _cancelLargeButton = Ui.Button("取消", "SecondaryButton", OnCancelClick);
            _cancelLargeButton.MinWidth = 72;
            _cancelLargeButton.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(_cancelLargeButton);
            _cleanLargeButton = Ui.Button("删除所选", "DangerButton", OnCleanLargeClick);
            _cleanLargeButton.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(_cleanLargeButton);
            _largeSummary.Margin = new Thickness(14, 0, 0, 0);
            actions.Children.Add(_largeSummary);
            _largePanel.Children.Add(actions);

            _largeProgress.Height = 4;
            _largeProgress.Margin = new Thickness(0, 10, 0, 0);
            _largePanel.Children.Add(_largeProgress);
            _largeStatus.Margin = new Thickness(0, 7, 0, 0);
            _largePanel.Children.Add(_largeStatus);

            StackPanel selectRow = new StackPanel();
            selectRow.Orientation = Orientation.Horizontal;
            selectRow.Margin = new Thickness(0, 8, 0, 0);
            selectRow.Children.Add(Ui.Text("选择：", 11.5, "MutedBrush", false));
            Button selectAll = Ui.Link("全选", OnSelectAllLargeClick);
            selectAll.Margin = new Thickness(6, 0, 14, 0);
            selectRow.Children.Add(selectAll);
            Button invert = Ui.Link("反选", OnInvertLargeClick);
            invert.Margin = new Thickness(0, 0, 14, 0);
            selectRow.Children.Add(invert);
            Button clear = Ui.Link("清空选择", OnClearLargeClick);
            selectRow.Children.Add(clear);
            _largePanel.Children.Add(selectRow);

            TextBlock largeHint = Ui.Text("文件按所在文件夹归类：点击文件夹行可展开或收起；折叠时勾选文件夹右侧的 √ 可一键勾选该文件夹内的全部文件。", 11, "MutedBrush", false);
            largeHint.Margin = new Thickness(0, 8, 0, 0);
            largeHint.TextWrapping = TextWrapping.Wrap;
            _largePanel.Children.Add(largeHint);
            ScrollViewer largeScroll = Ui.Scroll(_largeListPanel);
            largeScroll.Height = 400;
            largeScroll.Margin = new Thickness(0, 8, 0, 0);
            _largePanel.Children.Add(largeScroll);
        }

        private void BuildDuplicatePanel()
        {
            _dupPanel.Margin = new Thickness(0, 8, 0, 0);
            _dupPanel.Children.Add(Ui.Text("最小文件大小", 12.5, "MutedBrush", false));
            _dupSizePanel.Margin = new Thickness(0, 7, 0, 0);
            AddSizePills(_dupSizePanel, "dupSize", new long[] { 1024L * 1024, 10L * 1024 * 1024, 50L * 1024 * 1024, 100L * 1024 * 1024 }, new string[] { "1 MB", "10 MB", "50 MB", "100 MB" }, _dupMinSize, false);
            _dupPanel.Children.Add(_dupSizePanel);
            TextBlock dupHint = Ui.Text("默认按 50 MB 起扫描；阈值越低，需要哈希比对的文件越多、耗时越长。", 11.5, "MutedBrush", false);
            dupHint.Margin = new Thickness(0, 6, 0, 0);
            dupHint.TextWrapping = TextWrapping.Wrap;
            _dupPanel.Children.Add(dupHint);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 8, 0, 0);
            _scanDupButton = Ui.Button("扫描重复文件", "PrimaryButton", OnScanDupClick);
            _scanDupButton.MinWidth = 124;
            actions.Children.Add(_scanDupButton);
            _cancelDupButton = Ui.Button("取消", "SecondaryButton", OnCancelClick);
            _cancelDupButton.MinWidth = 72;
            _cancelDupButton.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(_cancelDupButton);
            _cleanDupButton = Ui.Button("删除所选重复项", "DangerButton", OnCleanDupClick);
            _cleanDupButton.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(_cleanDupButton);
            _dupSummary.Margin = new Thickness(14, 0, 0, 0);
            actions.Children.Add(_dupSummary);
            _dupPanel.Children.Add(actions);

            _dupProgress.Height = 4;
            _dupProgress.Margin = new Thickness(0, 10, 0, 0);
            _dupPanel.Children.Add(_dupProgress);
            _dupStatus.Margin = new Thickness(0, 7, 0, 0);
            _dupPanel.Children.Add(_dupStatus);

            StackPanel selectRow = new StackPanel();
            selectRow.Orientation = Orientation.Horizontal;
            selectRow.Margin = new Thickness(0, 8, 0, 0);
            selectRow.Children.Add(Ui.Text("选择：", 11.5, "MutedBrush", false));
            Button selectAll = Ui.Link("全选", OnSelectAllDupClick);
            selectAll.Margin = new Thickness(6, 0, 14, 0);
            selectRow.Children.Add(selectAll);
            Button invert = Ui.Link("反选", OnInvertDupClick);
            invert.Margin = new Thickness(0, 0, 14, 0);
            selectRow.Children.Add(invert);
            Button clear = Ui.Link("清空选择", OnClearDupClick);
            selectRow.Children.Add(clear);
            _dupPanel.Children.Add(selectRow);

            ScrollViewer scroll = Ui.Scroll(_dupGroupsPanel);
            scroll.Height = 470;
            scroll.Margin = new Thickness(0, 8, 0, 0);
            _dupPanel.Children.Add(scroll);
        }

        private void AddSizePills(WrapPanel panel, string groupName, long[] values, string[] labels, long defaultValue, bool large)
        {
            for (int i = 0; i < values.Length; i++)
            {
                RadioButton button = new RadioButton();
                Style style = Ui.Style("PillRadio");
                if (style != null) button.Style = style;
                button.GroupName = groupName;
                button.Content = labels[i];
                button.Tag = values[i];
                if (large) button.Checked += OnLargeSizeChecked;
                else button.Checked += OnDupSizeChecked;
                panel.Children.Add(button);
                _sizeRadios.Add(button);
                if (values[i] == defaultValue) button.IsChecked = true;
            }
        }

        private void BuildDrivePills()
        {
            _drivePanel.Children.Clear();
            _driveRadios.Clear();
            List<DriveInfoModel> drives = _services.Drives.GetFixedDrives();
            bool found = false;
            for (int i = 0; i < drives.Count; i++)
            {
                if (char.ToUpperInvariant(drives[i].Letter) == _drive) found = true;
            }
            if (!found && drives.Count > 0) _drive = char.ToUpperInvariant(drives[0].Letter);

            string groupName = "filesDrive_" + Guid.NewGuid().ToString("N");
            for (int i = 0; i < drives.Count; i++)
            {
                RadioButton button = new RadioButton();
                Style style = Ui.Style("PillRadio");
                if (style != null) button.Style = style;
                button.GroupName = groupName;
                button.Content = drives[i].Letter + " 盘 · " + drives[i].FreeText;
                button.Tag = drives[i].Letter;
                button.Checked += OnDriveChecked;
                _drivePanel.Children.Add(button);
                _driveRadios.Add(button);
                if (char.ToUpperInvariant(drives[i].Letter) == _drive) button.IsChecked = true;
            }
            if (drives.Count == 0)
            {
                _drivePanel.Children.Add(Ui.Text("未检测到固定磁盘。", 13, "MutedBrush", false));
            }
        }

        private void OnDriveChecked(object sender, RoutedEventArgs e)
        {
            if (_suppress) return;
            RadioButton button = sender as RadioButton;
            if (button == null || !(button.Tag is char)) return;
            char value = char.ToUpperInvariant((char)button.Tag);
            if (value == _drive) return;
            _drive = value;
            ClearLargeResults();
            ClearDupResults();
            UpdateAllSummaries();
            if (_initialized && !_busy && AppSettings.AutoScanOnDriveChange)
            {
                if (_tabLarge.IsChecked == true) BeginLargeScan();
                else BeginDupScan();
            }
        }

        private void OnLargeSizeChecked(object sender, RoutedEventArgs e)
        {
            if (_syncingSettings) return;
            RadioButton button = sender as RadioButton;
            if (button == null || !(button.Tag is long)) return;
            _largeMinSize = (long)button.Tag;
            if (_initialized && !_busy) ClearLargeResults();
        }

        private void OnDupSizeChecked(object sender, RoutedEventArgs e)
        {
            if (_syncingSettings) return;
            RadioButton button = sender as RadioButton;
            if (button == null || !(button.Tag is long)) return;
            _dupMinSize = (long)button.Tag;
            if (_initialized && !_busy) ClearDupResults();
        }

        private void ShowTab(string mode)
        {
            if (_largePanel == null || _dupPanel == null) return;
            bool large = !string.Equals(mode, "dup", StringComparison.OrdinalIgnoreCase);
            _largePanel.Visibility = large ? Visibility.Visible : Visibility.Collapsed;
            _dupPanel.Visibility = large ? Visibility.Collapsed : Visibility.Visible;
        }

        public void OnNavigatedTo()
        {
            SyncSettings();
            if (!_initialized)
            {
                _initialized = true;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_busy) BeginLargeScan();
                }));
                return;
            }
            if (_services.RequestedFilesDrive.HasValue && !_busy)
            {
                char wanted = char.ToUpperInvariant(_services.RequestedFilesDrive.Value);
                _services.RequestedFilesDrive = null;
                _drive = wanted;
                _suppress = true;
                try
                {
                    for (int i = 0; i < _driveRadios.Count; i++)
                    {
                        if ((char)_driveRadios[i].Tag == wanted)
                        {
                            _driveRadios[i].IsChecked = true;
                            break;
                        }
                    }
                }
                finally
                {
                    _suppress = false;
                }
                ClearLargeResults();
                ClearDupResults();
                _suppress = true;
                try { _tabLarge.IsChecked = true; }
                finally { _suppress = false; }
                ShowTab("large");
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_busy) BeginLargeScan();
                }));
            }
        }

        private void SyncSettings()
        {
            if (_busy) return;
            long large = (long)AppSettings.LargeMinMegabytes * 1024L * 1024L;
            long dup = (long)AppSettings.DuplicateMinMegabytes * 1024L * 1024L;
            bool changed = false;
            _syncingSettings = true;
            try
            {
                if (large != _largeMinSize)
                {
                    _largeMinSize = large;
                    changed = true;
                    for (int i = 0; i < _sizeRadios.Count; i++)
                    {
                        if (_sizeRadios[i].GroupName == "largeSize" && _sizeRadios[i].Tag is long && (long)_sizeRadios[i].Tag == large)
                        {
                            _sizeRadios[i].IsChecked = true;
                        }
                    }
                }
                if (dup != _dupMinSize)
                {
                    _dupMinSize = dup;
                    changed = true;
                    for (int i = 0; i < _sizeRadios.Count; i++)
                    {
                        if (_sizeRadios[i].GroupName == "dupSize" && _sizeRadios[i].Tag is long && (long)_sizeRadios[i].Tag == dup)
                        {
                            _sizeRadios[i].IsChecked = true;
                        }
                    }
                }
            }
            finally
            {
                _syncingSettings = false;
            }
            if (changed && _initialized)
            {
                ClearLargeResults();
                ClearDupResults();
                UpdateAllSummaries();
            }
        }

        private static long SumSelectedLarge(List<LargeFileEntry> entries)
        {
            long total = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].IsSelected && entries[i].CanSelect) total += entries[i].Size;
            }
            return total;
        }

        private int CountSelectedLarge()
        {
            int count = 0;
            for (int i = 0; i < _largeEntries.Count; i++)
            {
                if (_largeEntries[i].IsSelected && _largeEntries[i].CanSelect) count++;
            }
            return count;
        }

        private void CountSelectedDup(out int count, out long bytes)
        {
            count = 0;
            bytes = 0;
            for (int i = 0; i < _dupGroups.Count; i++)
            {
                List<DuplicateFileEntry> files = _dupGroups[i].Files;
                for (int f = 0; f < files.Count; f++)
                {
                    if (files[f].IsSelected && files[f].CanSelect)
                    {
                        count++;
                        bytes += files[f].Size;
                    }
                }
            }
        }

        private void UpdateAllSummaries()
        {
            UpdateLargeSummary();
            UpdateDupSummary();
            UpdateControls();
        }

        private void UpdateLargeSummary()
        {
            int count = CountSelectedLarge();
            long bytes = SumSelectedLarge(_largeEntries);
            if (_busy && _activeMode == "large")
            {
                _largeSummary.Text = "正在处理…";
            }
            else if (!_largeScanned)
            {
                _largeSummary.Text = "尚未扫描。";
            }
            else if (_largeEntries.Count == 0)
            {
                _largeSummary.Text = "未发现符合条件的文件。";
            }
            else
            {
                _largeSummary.Text = "已选 " + count + " 个 · 共 " + SizeUtil.Format(bytes);
            }
            UpdateControls();
        }

        private void UpdateDupSummary()
        {
            int count;
            long bytes;
            CountSelectedDup(out count, out bytes);
            if (_busy && _activeMode == "dup")
            {
                _dupSummary.Text = "正在处理…";
            }
            else if (!_dupScanned)
            {
                _dupSummary.Text = "尚未扫描。";
            }
            else if (_dupGroups.Count == 0)
            {
                _dupSummary.Text = "未发现重复文件。";
            }
            else
            {
                _dupSummary.Text = "已选 " + count + " 个 · 可节省 " + SizeUtil.Format(bytes);
            }
            UpdateControls();
        }

        private void UpdateControls()
        {
            int largeSel = CountSelectedLarge();
            int dupCount;
            long dupBytes;
            CountSelectedDup(out dupCount, out dupBytes);
            _scanLargeButton.IsEnabled = !_busy;
            _scanDupButton.IsEnabled = !_busy;
            _cleanLargeButton.IsEnabled = !_busy && largeSel > 0;
            _cleanDupButton.IsEnabled = !_busy && dupCount > 0;
            _cancelLargeButton.Visibility = _busy && _canCancel && _activeMode == "large" ? Visibility.Visible : Visibility.Collapsed;
            _cancelDupButton.Visibility = _busy && _canCancel && _activeMode == "dup" ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < _driveRadios.Count; i++) _driveRadios[i].IsEnabled = !_busy;
            for (int i = 0; i < _sizeRadios.Count; i++) _sizeRadios[i].IsEnabled = !_busy;
            _tabLarge.IsEnabled = !_busy;
            _tabDup.IsEnabled = !_busy;
        }

        private void SetBusy(bool busy, string mode, bool canCancel)
        {
            _busy = busy;
            _activeMode = busy ? mode : "";
            _canCancel = canCancel;
            if (busy)
            {
                _scanStarted = DateTime.Now;
                _scanTimer.Start();
            }
            else
            {
                _scanTimer.Stop();
            }
            _largeProgress.Visibility = busy && mode == "large" ? Visibility.Visible : Visibility.Collapsed;
            _dupProgress.Visibility = busy && mode == "dup" ? Visibility.Visible : Visibility.Collapsed;
            _largeProgress.IsIndeterminate = busy && mode == "large";
            _dupProgress.IsIndeterminate = busy && mode == "dup";
            UpdateControls();
        }

        private void OnScanTimerTick(object sender, EventArgs e)
        {
            UpdateScanStatus();
        }

        private void UpdateScanStatus()
        {
            if (!_busy) return;
            int seconds = (int)(DateTime.Now - _scanStarted).TotalSeconds;
            if (_activeMode == "large")
            {
                _largeStatus.Text = "正在扫描大文件… 已用时 " + seconds + " 秒（全盘遍历可能需要数十秒，可点击取消）";
            }
            else if (_activeMode == "dup")
            {
                _dupStatus.Text = "正在扫描重复文件… 已用时 " + seconds + " 秒（先按大小分组，再做前缀比对和完整哈希，可点击取消）";
            }
        }

        private void ClearLargeResults()
        {
            _largeEntries = new List<LargeFileEntry>();
            _expandedLargeDirs.Clear();
            _largeShowAllFiles.Clear();
            _largeShowAllDirs = false;
            _largeListPanel.Children.Clear();
            _largeScanned = false;
            _scanLargeButton.Content = "扫描大文件";
            _largeStatus.Text = "";
            _largeSummary.Text = "尚未扫描。";
        }

        private void ClearDupResults()
        {
            _dupGroups = new List<DuplicateGroup>();
            _dupGroupsPanel.Children.Clear();
            _dupScanned = false;
            _scanDupButton.Content = "扫描重复文件";
            _dupStatus.Text = "";
            _dupSummary.Text = "尚未扫描。";
        }

        private void OnScanLargeClick(object sender, RoutedEventArgs e)
        {
            if (!_busy) BeginLargeScan();
        }

        private void OnScanDupClick(object sender, RoutedEventArgs e)
        {
            if (!_busy) BeginDupScan();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            if (_cts != null && _busy && _canCancel)
            {
                _cts.Cancel();
                if (_activeMode == "large") _largeStatus.Text = "正在取消…";
                else if (_activeMode == "dup") _dupStatus.Text = "正在取消…";
            }
        }

        private async void BeginLargeScan()
        {
            if (_busy) return;
            ClearLargeResults();
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            SetBusy(true, "large", true);
            _largeStatus.Text = "正在扫描大文件…（全盘遍历可能需要数十秒，可点击取消）";
            string root = _drive + ":\\";
            long minSize = _largeMinSize;
            try
            {
                LargeScanResult result = await Task.Run(delegate
                {
                    return _services.LargeScanner.Scan(root, minSize, 500, token, delegate
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_busy && _activeMode == "large") UpdateScanStatus();
                        }));
                    });
                }, token);

                if (token.IsCancellationRequested || result.Canceled)
                {
                    _largeStatus.Text = "扫描已取消。";
                    _largeSummary.Text = "尚未扫描。";
                    return;
                }
                if (!string.IsNullOrEmpty(result.Error))
                {
                    _largeStatus.Text = result.Error;
                    _largeSummary.Text = "扫描失败。";
                    return;
                }
                _largeEntries = result.Files;
                _largeScanned = true;
                _expandedLargeDirs.Clear();
                _largeShowAllFiles.Clear();
                _largeShowAllDirs = false;
                RenderLargeList();
                if (_largeEntries.Count == 0)
                {
                    _largeStatus.Text = "扫描完成：未发现大于等于 " + SizeUtil.Format(minSize) + " 的文件。";
                }
                else
                {
                    _largeStatus.Text = "已检查 " + result.ScannedFiles + " 个达到阈值的文件；显示最大的 " + _largeEntries.Count + " 个。";
                }
                _scanLargeButton.Content = "重新扫描";
            }
            catch (Exception ex)
            {
                _largeStatus.Text = "扫描失败：" + ex.Message;
            }
            finally
            {
                SetBusy(false, "", false);
                UpdateLargeSummary();
                UpdateAllSummaries();
            }
        }

        private async void BeginDupScan()
        {
            if (_busy) return;
            ClearDupResults();
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            SetBusy(true, "dup", true);
            _dupStatus.Text = "正在扫描重复文件…（先按大小分组，再做前缀比对和完整哈希，可点击取消）";
            string root = _drive + ":\\";
            long minSize = _dupMinSize;
            try
            {
                DuplicateScanResult result = await Task.Run(delegate
                {
                    return _services.DuplicateScanner.Scan(root, minSize, 150, token, delegate
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_busy && _activeMode == "dup") UpdateScanStatus();
                        }));
                    });
                }, token);

                if (token.IsCancellationRequested || result.Canceled)
                {
                    _dupStatus.Text = "扫描已取消。";
                    _dupSummary.Text = "尚未扫描。";
                    return;
                }
                if (!string.IsNullOrEmpty(result.Error))
                {
                    _dupStatus.Text = result.Error;
                    _dupSummary.Text = "扫描失败。";
                    return;
                }
                _dupGroups = result.Groups;
                _dupScanned = true;
                RenderDupGroups();
                if (_dupGroups.Count == 0)
                {
                    _dupStatus.Text = "扫描完成：检查 " + result.ScannedFiles + " 个文件，未发现重复文件。";
                }
                else
                {
                    _dupStatus.Text = "检查 " + result.ScannedFiles + " 个文件，发现 " + result.DuplicateGroupCount + " 组重复，最多可节省 " + SizeUtil.Format(result.WastedBytes) + "。";
                }
                _scanDupButton.Content = "重新扫描";
            }
            catch (Exception ex)
            {
                _dupStatus.Text = "扫描失败：" + ex.Message;
            }
            finally
            {
                SetBusy(false, "", false);
                UpdateDupSummary();
                UpdateAllSummaries();
            }
        }

        private void RenderDupGroups()
        {
            _dupGroupsPanel.Children.Clear();
            _dupFolderChecks.Clear();
            _dupFolderCheckFiles.Clear();
            if (_dupGroups.Count == 0)
            {
                TextBlock empty = Ui.Text("没有发现达到阈值的重复文件组。", 12.5, "MutedBrush", false);
                empty.Margin = new Thickness(0, 14, 0, 0);
                _dupGroupsPanel.Children.Add(empty);
                return;
            }
            for (int i = 0; i < _dupGroups.Count; i++)
            {
                DuplicateGroup group = _dupGroups[i];
                Border card = new Border();
                Style style = Ui.Style("CardBorder");
                if (style != null) card.Style = style;
                card.Padding = new Thickness(14, 10, 14, 10);
                card.Margin = new Thickness(0, 0, 0, 10);
                StackPanel panel = new StackPanel();

                Grid header = new Grid();
                header.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
                header.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));
                TextBlock title = Ui.Text(group.HeaderText, 12.5, "TextBrush", true);
                title.ToolTip = group.DirectoryText;
                header.Children.Add(title);
                Button toggle = Ui.Link("展开", null);
                Grid.SetColumn(toggle, 1);
                header.Children.Add(toggle);
                panel.Children.Add(header);

                StackPanel body = new StackPanel();
                body.Margin = new Thickness(0, 8, 0, 0);

                Dictionary<string, List<DuplicateFileEntry>> folders = new Dictionary<string, List<DuplicateFileEntry>>(StringComparer.OrdinalIgnoreCase);
                List<string> folderOrder = new List<string>();
                for (int f = 0; f < group.Files.Count; f++)
                {
                    DuplicateFileEntry entry = group.Files[f];
                    string directory = DirectoryOf(entry.Path);
                    List<DuplicateFileEntry> list;
                    if (!folders.TryGetValue(directory, out list))
                    {
                        list = new List<DuplicateFileEntry>();
                        folders[directory] = list;
                        folderOrder.Add(directory);
                    }
                    list.Add(entry);
                }

                for (int d = 0; d < folderOrder.Count; d++)
                {
                    string directory = folderOrder[d];
                    List<DuplicateFileEntry> folderFiles = folders[directory];
                    StackPanel folderBlock = new StackPanel();

                    DockPanel folderHeader = new DockPanel();
                    folderHeader.LastChildFill = true;
                    folderHeader.Margin = new Thickness(0, 4, 0, 0);

                    CheckBox folderCheck = new CheckBox();
                    folderCheck.VerticalAlignment = VerticalAlignment.Center;
                    folderCheck.IsThreeState = true;
                    folderCheck.Margin = new Thickness(8, 0, 4, 0);
                    folderCheck.ToolTip = "一键勾选 / 取消该文件夹内的全部重复文件";
                    folderCheck.IsChecked = ComputeFolderCheck(folderFiles);
                    List<DuplicateFileEntry> capturedFolderFiles = folderFiles;
                    folderCheck.Click += delegate
                    {
                        bool all = true;
                        for (int k = 0; k < capturedFolderFiles.Count; k++)
                        {
                            if (capturedFolderFiles[k].CanSelect && !capturedFolderFiles[k].IsSelected) { all = false; break; }
                        }
                        bool target = !all;
                        for (int k = 0; k < capturedFolderFiles.Count; k++)
                        {
                            if (capturedFolderFiles[k].CanSelect) capturedFolderFiles[k].IsSelected = target;
                        }
                        Dispatcher.BeginInvoke(new Action(delegate { RefreshDupFolderChecks(); UpdateDupSummary(); }));
                    };
                    DockPanel.SetDock(folderCheck, Dock.Right);
                    folderHeader.Children.Add(folderCheck);
                    _dupFolderChecks.Add(folderCheck);
                    _dupFolderCheckFiles.Add(folderFiles);

                    StackPanel folderText = new StackPanel();
                    Button folderToggle = Ui.Link("▸ " + directory, null);
                    folderToggle.HorizontalAlignment = HorizontalAlignment.Left;
                    folderToggle.Padding = new Thickness(0);
                    folderToggle.ToolTip = "点击展开 / 折叠该文件夹";
                    folderText.Children.Add(folderToggle);
                    long folderBytes = 0;
                    for (int k = 0; k < folderFiles.Count; k++) folderBytes += folderFiles[k].Size;
                    folderText.Children.Add(Ui.Text("共 " + folderFiles.Count + " 个文件 · " + SizeUtil.Format(folderBytes), 11, "MutedBrush", false));
                    folderHeader.Children.Add(folderText);
                    folderBlock.Children.Add(folderHeader);

                    StackPanel dirBody = new StackPanel();
                    dirBody.Visibility = Visibility.Collapsed;
                    folderToggle.Click += delegate
                    {
                        bool show = dirBody.Visibility != Visibility.Visible;
                        dirBody.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                        folderToggle.Content = (show ? "▾ " : "▸ ") + directory;
                    };

                    for (int f = 0; f < folderFiles.Count; f++)
                    {
                        DuplicateFileEntry entry = folderFiles[f];
                        Grid row = new Grid();
                        row.DataContext = entry;
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(28)));
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(22)));
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(84)));
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(128)));
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(42)));
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(60)));
                        row.ColumnDefinitions.Add(Ui.Column(new GridLength(42)));
                        row.Margin = new Thickness(0, 4, 0, 0);
                        row.Height = 42;

                        CheckBox check = new CheckBox();
                        check.VerticalAlignment = VerticalAlignment.Center;
                        check.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsSelected") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
                        check.SetBinding(UIElement.IsEnabledProperty, new Binding("CanSelect"));
                        check.Click += OnDupCheckClick;
                        row.Children.Add(check);

                        Image fileIcon = new Image();
                        fileIcon.Width = 17;
                        fileIcon.Height = 17;
                        fileIcon.VerticalAlignment = VerticalAlignment.Center;
                        fileIcon.Source = IconService.GetFileIcon(entry.Path);
                        Grid.SetColumn(fileIcon, 1);
                        row.Children.Add(fileIcon);

                        StackPanel nameAndPath = new StackPanel();
                        nameAndPath.VerticalAlignment = VerticalAlignment.Center;
                        TextBlock nameText = Ui.Text(entry.Name, 11.5, "TextBrush", true);
                        nameText.TextWrapping = TextWrapping.NoWrap;
                        nameText.TextTrimming = TextTrimming.CharacterEllipsis;
                        nameText.ToolTip = entry.Path;
                        nameAndPath.Children.Add(nameText);
                        TextBlock pathText = Ui.Text(entry.Path, 10.5, "MutedBrush", false);
                        pathText.TextWrapping = TextWrapping.NoWrap;
                        pathText.TextTrimming = TextTrimming.CharacterEllipsis;
                        pathText.ToolTip = entry.Path;
                        nameAndPath.Children.Add(pathText);
                        Grid.SetColumn(nameAndPath, 2);
                        row.Children.Add(nameAndPath);

                        TextBlock sizeText = Ui.Text(entry.SizeText, 11.5, "TextBrush", false);
                        sizeText.VerticalAlignment = VerticalAlignment.Center;
                        Grid.SetColumn(sizeText, 3);
                        row.Children.Add(sizeText);

                        TextBlock dateText = Ui.Text(entry.LastWriteText, 11, "MutedBrush", false);
                        dateText.VerticalAlignment = VerticalAlignment.Center;
                        Grid.SetColumn(dateText, 4);
                        row.Children.Add(dateText);

                        CheckBox important = new CheckBox();
                        important.VerticalAlignment = VerticalAlignment.Center;
                        important.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsImportant") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
                        important.Click += OnDupCheckClick;
                        Grid.SetColumn(important, 5);
                        row.Children.Add(important);

                        Button keep = Ui.Link("设为保留", null);
                        keep.VerticalAlignment = VerticalAlignment.Center;
                        keep.HorizontalAlignment = HorizontalAlignment.Left;
                        keep.SetBinding(UIElement.IsEnabledProperty, new Binding("CanSelect"));
                        keep.SetBinding(ContentControl.ContentProperty, new Binding("KeepLabel"));
                        DuplicateFileEntry capturedEntry = entry;
                        DuplicateGroup capturedGroup = group;
                        keep.Click += delegate
                        {
                            if (capturedEntry.IsKeep) return;
                            for (int k = 0; k < capturedGroup.Files.Count; k++)
                            {
                                if (capturedGroup.Files[k] != capturedEntry && capturedGroup.Files[k].IsKeep)
                                {
                                    capturedGroup.Files[k].IsKeep = false;
                                }
                            }
                            capturedEntry.IsKeep = true;
                            capturedEntry.IsSelected = false;
                            UpdateDupSummary();
                            UpdateAllSummaries();
                        };
                        Grid.SetColumn(keep, 6);
                        row.Children.Add(keep);

                        Button locate = Ui.Link("定位", null);
                        locate.VerticalAlignment = VerticalAlignment.Center;
                        locate.HorizontalAlignment = HorizontalAlignment.Left;
                        locate.Click += delegate
                        {
                            AppDialogs.OpenLocation(Window.GetWindow(this), capturedEntry.Path);
                        };
                        Grid.SetColumn(locate, 7);
                        row.Children.Add(locate);

                        dirBody.Children.Add(row);
                    }
                    folderBlock.Children.Add(dirBody);
                    body.Children.Add(folderBlock);
                }

                panel.Children.Add(body);
                card.Child = panel;
                _dupGroupsPanel.Children.Add(card);

                bool[] expanded = new bool[] { i < 2 };
                body.Visibility = expanded[0] ? Visibility.Visible : Visibility.Collapsed;
                toggle.Content = expanded[0] ? "收起" : "展开";
                Button capturedToggle = toggle;
                StackPanel capturedBody = body;
                bool[] capturedState = expanded;
                toggle.Click += delegate
                {
                    capturedState[0] = !capturedState[0];
                    capturedBody.Visibility = capturedState[0] ? Visibility.Visible : Visibility.Collapsed;
                    capturedToggle.Content = capturedState[0] ? "收起" : "展开";
                };
            }
        }

        private static string DirectoryOf(string path)
        {
            try
            {
                string directory = System.IO.Path.GetDirectoryName(path);
                return string.IsNullOrEmpty(directory) ? (path ?? "") : directory;
            }
            catch
            {
                return path ?? "";
            }
        }

        private void RenderLargeList()
        {
            _largeListPanel.Children.Clear();
            if (_largeEntries.Count == 0) return;
            Dictionary<string, List<LargeFileEntry>> folders = new Dictionary<string, List<LargeFileEntry>>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            for (int i = 0; i < _largeEntries.Count; i++)
            {
                LargeFileEntry item = _largeEntries[i];
                string dir = DirectoryOf(item.Path);
                List<LargeFileEntry> list;
                if (!folders.TryGetValue(dir, out list))
                {
                    list = new List<LargeFileEntry>();
                    folders[dir] = list;
                    order.Add(dir);
                }
                list.Add(item);
            }
            int dirLimit = _largeShowAllDirs ? order.Count : Math.Min(10, order.Count);
            for (int g = 0; g < dirLimit; g++)
            {
                string dir = order[g];
                List<LargeFileEntry> files = folders[dir];
                bool expanded = _expandedLargeDirs.Contains(dir);
                long bytes = 0;
                int selected = 0;
                for (int i = 0; i < files.Count; i++)
                {
                    bytes += files[i].Size;
                    if (files[i].IsSelected) selected++;
                }

                DockPanel header = new DockPanel();
                header.LastChildFill = true;
                header.Margin = new Thickness(0, 4, 0, 4);

                Button open = Ui.Link("打开位置", null);
                open.Margin = new Thickness(8, 0, 0, 0);
                open.Tag = dir;
                open.ToolTip = "在资源管理器中打开该文件夹";
                open.Click += delegate
                {
                    string openError;
                    ShellService.OpenLocation(dir, out openError);
                };
                DockPanel.SetDock(open, Dock.Right);
                header.Children.Add(open);

                CheckBox folderCheck = new CheckBox();
                folderCheck.VerticalAlignment = VerticalAlignment.Center;
                folderCheck.IsThreeState = true;
                folderCheck.Margin = new Thickness(10, 0, 6, 0);
                folderCheck.ToolTip = "一键勾选 / 取消该文件夹内的全部大文件";
                int selectable = 0;
                for (int i = 0; i < files.Count; i++) { if (files[i].CanSelect) selectable++; }
                folderCheck.IsChecked = selectable == 0 || selected == 0 ? (bool?)false : (selected == selectable ? true : (bool?)null);
                folderCheck.Tag = dir;
                folderCheck.Click += OnLargeFolderCheck;
                DockPanel.SetDock(folderCheck, Dock.Right);
                header.Children.Add(folderCheck);

                StackPanel folderText = new StackPanel();
                Button folderToggle = Ui.Link((expanded ? "▾ " : "▸ ") + dir, null);
                folderToggle.HorizontalAlignment = HorizontalAlignment.Left;
                folderToggle.Padding = new Thickness(0);
                folderToggle.Tag = dir;
                folderToggle.ToolTip = "点击展开 / 折叠该文件夹";
                folderToggle.Click += OnLargeFolderToggle;
                folderText.Children.Add(folderToggle);
                folderText.Children.Add(Ui.Text("共 " + files.Count + " 个文件 · " + SizeUtil.Format(bytes) + " · 已选 " + selected + " 个", 11, "MutedBrush", false));
                header.Children.Add(folderText);
                _largeListPanel.Children.Add(header);

                if (!expanded) continue;
                int fileLimit = _largeShowAllFiles.Contains(dir) ? files.Count : Math.Min(20, files.Count);
                for (int f = 0; f < fileLimit; f++)
                {
                    LargeFileEntry entry = files[f];
                    LargeFileEntry captured = entry;
                    DockPanel row = new DockPanel();
                    row.LastChildFill = true;
                    row.Margin = new Thickness(26, 3, 0, 3);

                    Button locate = Ui.Link("定位", null);
                    locate.Margin = new Thickness(8, 0, 0, 0);
                    locate.VerticalAlignment = VerticalAlignment.Center;
                    locate.Click += delegate { AppDialogs.OpenLocation(Window.GetWindow(this), captured.Path); };
                    DockPanel.SetDock(locate, Dock.Right);
                    row.Children.Add(locate);

                    CheckBox important = new CheckBox();
                    important.HorizontalAlignment = HorizontalAlignment.Left;
                    important.VerticalAlignment = VerticalAlignment.Center;
                    important.Margin = new Thickness(8, 0, 0, 0);
                    important.ToolTip = "标记为重要文件";
                    important.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsImportant") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
                    DockPanel.SetDock(important, Dock.Right);
                    row.Children.Add(important);

                    TextBlock dateText = Ui.Text(captured.LastWriteText, 11, "MutedBrush", false);
                    dateText.Width = 120;
                    dateText.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(dateText, Dock.Right);
                    row.Children.Add(dateText);

                    TextBlock sizeText = Ui.Text(captured.SizeText, 11.5, "TextBrush", false);
                    sizeText.Width = 82;
                    sizeText.TextAlignment = TextAlignment.Right;
                    sizeText.VerticalAlignment = VerticalAlignment.Center;
                    sizeText.Margin = new Thickness(0, 0, 8, 0);
                    DockPanel.SetDock(sizeText, Dock.Right);
                    row.Children.Add(sizeText);

                    CheckBox check = new CheckBox();
                    check.VerticalAlignment = VerticalAlignment.Center;
                    check.Margin = new Thickness(0, 0, 6, 0);
                    check.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsSelected") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
                    check.SetBinding(UIElement.IsEnabledProperty, new Binding("CanSelect"));
                    check.Click += OnLargeCheckClick;
                    DockPanel.SetDock(check, Dock.Left);
                    row.Children.Add(check);

                    StackPanel texts = new StackPanel();
                    texts.Margin = new Thickness(0, 2, 8, 2);
                    TextBlock nameText = Ui.Text(captured.Name, 12, "TextBrush", true);
                    nameText.TextTrimming = TextTrimming.CharacterEllipsis;
                    texts.Children.Add(nameText);
                    TextBlock pathText = Ui.Text(captured.Path, 10.5, "MutedBrush", false);
                    pathText.TextTrimming = TextTrimming.CharacterEllipsis;
                    pathText.ToolTip = captured.Path;
                    texts.Children.Add(pathText);
                    row.Children.Add(texts);
                    _largeListPanel.Children.Add(row);
                }
                if (fileLimit < files.Count)
                {
                    string moreDir = dir;
                    Button moreFiles = Ui.Link("显示全部（还有 " + (files.Count - fileLimit) + " 个文件）", null);
                    moreFiles.HorizontalAlignment = HorizontalAlignment.Left;
                    moreFiles.Margin = new Thickness(26, 2, 0, 4);
                    moreFiles.Click += delegate
                    {
                        _largeShowAllFiles.Add(moreDir);
                        RenderLargeList();
                    };
                    _largeListPanel.Children.Add(moreFiles);
                }
            }
            if (!_largeShowAllDirs && order.Count > dirLimit)
            {
                Button moreDirs = Ui.Link("显示全部目录（还有 " + (order.Count - dirLimit) + " 个）", null);
                moreDirs.HorizontalAlignment = HorizontalAlignment.Left;
                moreDirs.Margin = new Thickness(0, 4, 0, 4);
                moreDirs.Click += delegate
                {
                    _largeShowAllDirs = true;
                    RenderLargeList();
                };
                _largeListPanel.Children.Add(moreDirs);
            }
        }

        private void OnLargeFolderToggle(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string dir = button == null ? null : button.Tag as string;
            if (dir == null) return;
            if (_expandedLargeDirs.Contains(dir)) _expandedLargeDirs.Remove(dir);
            else _expandedLargeDirs.Add(dir);
            RenderLargeList();
        }

        private void OnLargeFolderCheck(object sender, RoutedEventArgs e)
        {
            CheckBox box = sender as CheckBox;
            string dir = box == null ? null : box.Tag as string;
            if (dir == null) return;
            bool all = true;
            int selectable = 0;
            for (int i = 0; i < _largeEntries.Count; i++)
            {
                LargeFileEntry entry = _largeEntries[i];
                if (!string.Equals(DirectoryOf(entry.Path), dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!entry.CanSelect) continue;
                selectable++;
                if (!entry.IsSelected) all = false;
            }
            bool target = !(selectable > 0 && all);
            for (int i = 0; i < _largeEntries.Count; i++)
            {
                LargeFileEntry entry = _largeEntries[i];
                if (!string.Equals(DirectoryOf(entry.Path), dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.CanSelect) entry.IsSelected = target;
            }
            Dispatcher.BeginInvoke(new Action(delegate
            {
                RenderLargeList();
                UpdateLargeSummary();
            }));
        }

        private void OnLargeCheckClick(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                RenderLargeList();
                UpdateLargeSummary();
            }));
        }

        private static bool? ComputeFolderCheck(List<DuplicateFileEntry> files)
        {
            int selectable = 0;
            int selected = 0;
            for (int i = 0; i < files.Count; i++)
            {
                if (!files[i].CanSelect) continue;
                selectable++;
                if (files[i].IsSelected) selected++;
            }
            if (selectable == 0 || selected == 0) return false;
            if (selected == selectable) return true;
            return null;
        }

        private void RefreshDupFolderChecks()
        {
            for (int b = 0; b < _dupFolderChecks.Count; b++)
            {
                bool? state = ComputeFolderCheck(_dupFolderCheckFiles[b]);
                if (_dupFolderChecks[b].IsChecked != state) _dupFolderChecks[b].IsChecked = state;
            }
        }

        private void OnDupCheckClick(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                RefreshDupFolderChecks();
                UpdateDupSummary();
            }));
        }

        private void OnLargeLocateClick(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            SelectableFileEntry entry = button == null ? null : button.DataContext as SelectableFileEntry;
            if (entry != null) AppDialogs.OpenLocation(Window.GetWindow(this), entry.Path);
        }

        private void OnSelectAllLargeClick(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < _largeEntries.Count; i++)
            {
                if (_largeEntries[i].CanSelect) _largeEntries[i].IsSelected = true;
            }
            RenderLargeList();
            UpdateLargeSummary();
        }

        private void OnClearLargeClick(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < _largeEntries.Count; i++) _largeEntries[i].IsSelected = false;
            RenderLargeList();
            UpdateLargeSummary();
        }

        private void OnInvertLargeClick(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < _largeEntries.Count; i++)
            {
                if (_largeEntries[i].CanSelect) _largeEntries[i].IsSelected = !_largeEntries[i].IsSelected;
            }
            RenderLargeList();
            UpdateLargeSummary();
        }

        private void OnSelectAllDupClick(object sender, RoutedEventArgs e)
        {
            for (int g = 0; g < _dupGroups.Count; g++)
            {
                List<DuplicateFileEntry> files = _dupGroups[g].Files;
                for (int f = 0; f < files.Count; f++) files[f].IsSelected = files[f].CanSelect;
            }
            RefreshDupFolderChecks();
            UpdateDupSummary();
        }

        private void OnInvertDupClick(object sender, RoutedEventArgs e)
        {
            for (int g = 0; g < _dupGroups.Count; g++)
            {
                List<DuplicateFileEntry> files = _dupGroups[g].Files;
                for (int f = 0; f < files.Count; f++)
                {
                    if (files[f].CanSelect) files[f].IsSelected = !files[f].IsSelected;
                }
            }
            RefreshDupFolderChecks();
            UpdateDupSummary();
        }

        private void OnClearDupClick(object sender, RoutedEventArgs e)
        {
            for (int g = 0; g < _dupGroups.Count; g++)
            {
                List<DuplicateFileEntry> files = _dupGroups[g].Files;
                for (int f = 0; f < files.Count; f++) files[f].IsSelected = false;
            }
            RefreshDupFolderChecks();
            UpdateDupSummary();
        }

        private async void OnCleanLargeClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            List<LargeFileEntry> selected = new List<LargeFileEntry>();
            int important = 0;
            long bytes = 0;
            for (int i = 0; i < _largeEntries.Count; i++)
            {
                if (_largeEntries[i].IsSelected && _largeEntries[i].CanSelect)
                {
                    selected.Add(_largeEntries[i]);
                    bytes += _largeEntries[i].Size;
                    if (_largeEntries[i].IsImportant) important++;
                }
            }
            if (selected.Count == 0)
            {
                AppDialogs.Info(Window.GetWindow(this), "没有选中文件", "请先勾选要删除的文件。");
                return;
            }
            if (important > 0)
            {
                bool proceed = AppDialogs.Confirm(Window.GetWindow(this), "包含已标记的重要文件",
                    "所选的 " + selected.Count + " 个文件中有 " + important + " 个被标记为“重要”。\n\n" +
                    "请再次确认这些文件确实不再需要。继续后会按下一步选择的删除方式处理全部所选文件；直接删除后无法恢复。",
                    "仍要继续", true);
                if (!proceed) return;
            }
            DeleteStrategy strategy;
            bool confirmed = AppDialogs.ConfirmDelete(Window.GetWindow(this), "删除大文件",
                "将删除 " + selected.Count + " 个大文件（共 " + SizeUtil.Format(bytes) + "）。\n\n请选择删除方式。",
                "删除", true, out strategy);
            if (!confirmed) return;

            SetBusy(true, "large", false);
            bool backupMode = strategy == DeleteStrategy.Backup;
            _largeStatus.Text = backupMode ? "正在备份并删除所选文件…" : "正在直接删除所选文件…";
            _largeSummary.Text = "正在处理…";
            try
            {
                List<string> paths = new List<string>();
                for (int i = 0; i < selected.Count; i++) paths.Add(selected[i].Path);
                HashSet<string> failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string errorMessage = "";
                if (backupMode)
                {
                    BackupBatchResult result = await Task.Run(delegate { return _services.Backup.BackupPaths(paths, "大文件", CancellationToken.None, null); });
                    if (result.FailedPaths != null)
                    {
                        for (int i = 0; i < result.FailedPaths.Count; i++) failed.Add(result.FailedPaths[i]);
                    }
                    errorMessage = JoinBackupErrors(result);
                }
                else
                {
                    DirectDeleteOutcome outcome = await Task.Run(delegate { return DeleteDirect(paths); });
                    failed = outcome.Failed;
                    errorMessage = outcome.Errors.Count > 0 ? outcome.Errors[0] : "";
                }
                List<LargeFileEntry> remaining = new List<LargeFileEntry>();
                for (int i = 0; i < _largeEntries.Count; i++)
                {
                    LargeFileEntry entry = _largeEntries[i];
                    if (entry.IsSelected && failed.Contains(entry.Path))
                    {
                        remaining.Add(entry);
                        _services.Log.Write(backupMode ? "备份并删除" : "直接删除", entry.Path, entry.Size, "失败",
                            backupMode ? "未能备份，原文件保持不变" : "未能直接删除，可能被占用或没有权限");
                    }
                    else if (!entry.IsSelected)
                    {
                        remaining.Add(entry);
                    }
                    else
                    {
                        _services.Log.Write(backupMode ? "备份并删除" : "直接删除", entry.Path, entry.Size, "成功",
                            backupMode ? "大文件，已备份到磁盘清理器备份目录" : "大文件，已直接删除");
                    }
                }
                _largeEntries = remaining;
                RenderLargeList();
                int successCount = 0;
                for (int i = 0; i < selected.Count; i++)
                {
                    if (!failed.Contains(selected[i].Path)) successCount++;
                }
                _largeStatus.Text = (backupMode ? "已备份并删除 " : "已直接删除 ") + successCount + " 个文件" + (failed.Count > 0 ? "，" + failed.Count + " 个失败。" : "。");
                if (failed.Count > 0)
                {
                    AppDialogs.Info(Window.GetWindow(this), backupMode ? "部分文件未能备份并删除" : "部分文件未能直接删除",
                        "成功 " + successCount + " 个，失败 " + failed.Count + " 个。" +
                        (string.IsNullOrEmpty(errorMessage)
                            ? (backupMode ? "部分文件可能被占用、已不存在、权限不足或备份失败。" : "部分文件可能被占用、已不存在或权限不足。")
                            : "\n" + errorMessage));
                }
            }
            catch (Exception ex)
            {
                AppDialogs.Error(Window.GetWindow(this), backupMode ? "备份并删除失败" : "直接删除失败", ex.Message);
            }
            finally
            {
                SetBusy(false, "", false);
                UpdateLargeSummary();
                UpdateAllSummaries();
            }
        }

        private async void OnCleanDupClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            List<DuplicateFileEntry> selected = new List<DuplicateFileEntry>();
            int important = 0;
            long bytes = 0;
            for (int g = 0; g < _dupGroups.Count; g++)
            {
                List<DuplicateFileEntry> files = _dupGroups[g].Files;
                for (int f = 0; f < files.Count; f++)
                {
                    if (files[f].IsSelected && files[f].CanSelect)
                    {
                        selected.Add(files[f]);
                        bytes += files[f].Size;
                        if (files[f].IsImportant) important++;
                    }
                }
            }
            if (selected.Count == 0)
            {
                AppDialogs.Info(Window.GetWindow(this), "没有选中重复文件", "请先勾选要删除的重复文件。");
                return;
            }
            if (important > 0)
            {
                bool proceed = AppDialogs.Confirm(Window.GetWindow(this), "包含已标记的重要文件",
                    "所选的 " + selected.Count + " 个重复文件中有 " + important + " 个被标记为“重要”。\n\n" +
                    "请再次确认这些文件确实不再需要。继续后会按下一步选择的删除方式处理全部所选文件；直接删除后无法恢复。",
                    "仍要继续", true);
                if (!proceed) return;
            }
            DeleteStrategy strategy;
            bool confirmed = AppDialogs.ConfirmDelete(Window.GetWindow(this), "删除重复文件",
                "将删除 " + selected.Count + " 个重复文件（共 " + SizeUtil.Format(bytes) + "）。\n\n" +
                "请确认每个重复组中至少保留了一份需要的文件，并选择删除方式。",
                "删除", true, out strategy);
            if (!confirmed) return;

            SetBusy(true, "dup", false);
            bool backupMode = strategy == DeleteStrategy.Backup;
            _dupStatus.Text = backupMode ? "正在备份并删除所选重复文件…" : "正在直接删除所选重复文件…";
            _dupSummary.Text = "正在处理…";
            try
            {
                List<string> paths = new List<string>();
                for (int i = 0; i < selected.Count; i++) paths.Add(selected[i].Path);
                HashSet<string> failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string errorMessage = "";
                if (backupMode)
                {
                    BackupBatchResult result = await Task.Run(delegate { return _services.Backup.BackupPaths(paths, "重复文件", CancellationToken.None, null); });
                    if (result.FailedPaths != null)
                    {
                        for (int i = 0; i < result.FailedPaths.Count; i++) failed.Add(result.FailedPaths[i]);
                    }
                    errorMessage = JoinBackupErrors(result);
                }
                else
                {
                    DirectDeleteOutcome outcome = await Task.Run(delegate { return DeleteDirect(paths); });
                    failed = outcome.Failed;
                    errorMessage = outcome.Errors.Count > 0 ? outcome.Errors[0] : "";
                }
                List<DuplicateGroup> remainingGroups = new List<DuplicateGroup>();
                for (int g = 0; g < _dupGroups.Count; g++)
                {
                    DuplicateGroup group = _dupGroups[g];
                    List<DuplicateFileEntry> keptFiles = new List<DuplicateFileEntry>();
                    for (int f = 0; f < group.Files.Count; f++)
                    {
                        DuplicateFileEntry entry = group.Files[f];
                        if (entry.IsSelected && !failed.Contains(entry.Path))
                        {
                            _services.Log.Write(backupMode ? "备份并删除" : "直接删除", entry.Path, entry.Size, "成功",
                                backupMode ? "重复文件，已备份到磁盘清理器备份目录" : "重复文件，已直接删除");
                            continue;
                        }
                        if (entry.IsSelected && failed.Contains(entry.Path))
                        {
                            _services.Log.Write(backupMode ? "备份并删除" : "直接删除", entry.Path, entry.Size, "失败",
                                backupMode ? "未能备份，原文件保持不变" : "未能直接删除，可能被占用或没有权限");
                        }
                        keptFiles.Add(entry);
                    }
                    if (keptFiles.Count >= 2)
                    {
                        group.Files = keptFiles;
                        remainingGroups.Add(group);
                    }
                }
                _dupGroups = remainingGroups;
                RenderDupGroups();
                int successCount = 0;
                for (int i = 0; i < selected.Count; i++)
                {
                    if (!failed.Contains(selected[i].Path)) successCount++;
                }
                _dupStatus.Text = (backupMode ? "已备份并删除 " : "已直接删除 ") + successCount + " 个重复文件" + (failed.Count > 0 ? "，" + failed.Count + " 个失败。" : "。");
                if (failed.Count > 0)
                {
                    AppDialogs.Info(Window.GetWindow(this), backupMode ? "部分重复文件未能备份并删除" : "部分重复文件未能直接删除",
                        "成功 " + successCount + " 个，失败 " + failed.Count + " 个。" +
                        (string.IsNullOrEmpty(errorMessage)
                            ? (backupMode ? "部分文件可能被占用、已不存在、权限不足或备份失败。" : "部分文件可能被占用、已不存在或权限不足。")
                            : "\n" + errorMessage));
                }
            }
            catch (Exception ex)
            {
                AppDialogs.Error(Window.GetWindow(this), backupMode ? "备份并删除失败" : "直接删除失败", ex.Message);
            }
            finally
            {
                SetBusy(false, "", false);
                UpdateDupSummary();
                UpdateAllSummaries();
            }
        }

        private static string JoinBackupErrors(BackupBatchResult result)
        {
            if (result == null || result.Errors == null || result.Errors.Count == 0) return "";
            return string.Join("\n", result.Errors.ToArray());
        }

        private sealed class DirectDeleteOutcome
        {
            public HashSet<string> Failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public List<string> Errors = new List<string>();
        }

        private static DirectDeleteOutcome DeleteDirect(IList<string> paths)
        {
            DirectDeleteOutcome outcome = new DirectDeleteOutcome();
            for (int i = 0; i < paths.Count; i++)
            {
                string error;
                if (!DirectDeleteHelper.TryDeleteFile(paths[i], out error))
                {
                    outcome.Failed.Add(paths[i]);
                    if (outcome.Errors.Count < 3)
                    {
                        outcome.Errors.Add(paths[i] + "：" + error);
                    }
                }
            }
            return outcome;
        }
    }
}

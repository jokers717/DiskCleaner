using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class DefragPage : UserControl, INavPage
    {
        private readonly AppServices _services;
        private readonly DefragService _defrag = new DefragService();
        private readonly WrapPanel _drivePanel = new WrapPanel();
        private readonly TextBlock _driveDetail = Ui.Text(string.Empty, 12.5, "MutedBrush", false);
        private readonly TextBlock _statusText = Ui.Text("请选择磁盘并开始分析。", 12, "MutedBrush", false);
        private readonly TextBlock _analysisText = Ui.Text("尚未分析。", 12.5, "TextBrush", false);
        private readonly TextBlock _recommendationText = Ui.Text(string.Empty, 12, "MutedBrush", false);
        private readonly TextBox _outputBox = new TextBox();
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly List<RadioButton> _driveButtons = new List<RadioButton>();
        private Button _analyzeButton;
        private Button _optimizeButton;
        private List<DriveInfoModel> _drives = new List<DriveInfoModel>();
        private char _selectedLetter;
        private bool _hasSelection;
        private bool _suppressSelection;
        private bool _busy;
        private bool _navigated;
        private DefragVolumeInfo _volumeInfo;
        private DefragAnalysis _lastAnalysis;

        public DefragPage(AppServices services)
        {
            _services = services;
            StackPanel page = new StackPanel();
            page.Margin = new Thickness(24, 22, 24, 24);
            page.Children.Add(Ui.PageHeader("碎片清理",
                "分析磁盘碎片并调用 Windows 优化磁盘。固态硬盘只发送 TRIM 指令，不做传统碎片整理；所有操作都不会删除个人文件。"));

            StackPanel notice = new StackPanel();
            notice.Children.Add(Ui.SectionHeader("这是什么", null));
            TextBlock noticeText = Ui.Text(
                "机械硬盘（HDD）长期使用后，文件可能被分散存放在不同位置，导致打开变慢。碎片清理先分析碎片率，再按需优化。\n" +
                "固态硬盘（SSD）不需要整理碎片；Windows 的“优化”会发送 TRIM 指令，帮助 SSD 保持性能。\n" +
                "建议在电脑接通电源时进行优化；优化可能需要几分钟，过程中可继续使用电脑，但请不要关闭程序或断电。",
                12, "MutedBrush", false);
            noticeText.LineHeight = 20;
            notice.Children.Add(noticeText);
            TextBlock trimNotice = Ui.Text(
                "TRIM 是 SSD 的一项维护指令，不做传统意义上的碎片整理，Windows 的“优化驱动器”和计划任务本来就会定期发送 TRIM，因此再手动运行一次通常不会带来明显的提升。",
                12, "RedBrush", true);
            trimNotice.LineHeight = 20;
            trimNotice.Margin = new Thickness(0, 8, 0, 0);
            notice.Children.Add(trimNotice);
            Button optimizeSettingsButton = Ui.Button("打开 Windows 优化驱动器设置", "SecondaryButton", OnOpenOptimizeSettingsClick);
            optimizeSettingsButton.Margin = new Thickness(0, 10, 0, 0);
            optimizeSettingsButton.HorizontalAlignment = HorizontalAlignment.Left;
            optimizeSettingsButton.ToolTip = "打开 Windows 的“优化驱动器”界面，可查看或修改按计划优化磁盘的设置。";
            AutomationProperties.SetAutomationId(optimizeSettingsButton, "OpenWindowsOptimizeButton");
            notice.Children.Add(optimizeSettingsButton);
            Border noticeCard = Ui.Card(notice, 16);
            noticeCard.Margin = new Thickness(0, 0, 0, 14);
            page.Children.Add(noticeCard);

            StackPanel driveSection = new StackPanel();
            driveSection.Children.Add(Ui.SectionHeader("选择磁盘", "仅列出固定磁盘，移动磁盘、U 盘和网络位置不会被处理。"));
            driveSection.Children.Add(_drivePanel);
            _driveDetail.Margin = new Thickness(0, 12, 0, 0);
            _driveDetail.LineHeight = 20;
            driveSection.Children.Add(_driveDetail);
            Border driveCard = Ui.Card(driveSection, 16);
            driveCard.Margin = new Thickness(0, 0, 0, 14);
            page.Children.Add(driveCard);

            StackPanel actionSection = new StackPanel();
            actionSection.Children.Add(Ui.SectionHeader("分析与优化", "建议先分析；碎片文件达到 1000 个或碎片率超过 10% 时再优化。"));
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            _analyzeButton = Ui.Button("分析所选磁盘", "PrimaryButton", OnAnalyzeClick);
            _analyzeButton.MinWidth = 130;
            AutomationProperties.SetAutomationId(_analyzeButton, "DefragAnalyzeButton");
            buttons.Children.Add(_analyzeButton);
            _optimizeButton = Ui.Button("优化所选磁盘", "SecondaryButton", OnOptimizeClick);
            _optimizeButton.MinWidth = 130;
            _optimizeButton.Margin = new Thickness(8, 0, 0, 0);
            AutomationProperties.SetAutomationId(_optimizeButton, "DefragOptimizeButton");
            buttons.Children.Add(_optimizeButton);
            actionSection.Children.Add(buttons);

            _progress.Height = 4;
            _progress.IsIndeterminate = true;
            _progress.Margin = new Thickness(0, 14, 0, 0);
            Ui.UseResource(_progress, ForegroundProperty, "AccentBrush");
            Ui.UseResource(_progress, BackgroundProperty, "BorderBrush");
            _progress.Visibility = Visibility.Collapsed;
            actionSection.Children.Add(_progress);

            _statusText.Margin = new Thickness(0, 12, 0, 0);
            _statusText.LineHeight = 19;
            actionSection.Children.Add(_statusText);
            _analysisText.Margin = new Thickness(0, 12, 0, 0);
            _analysisText.LineHeight = 20;
            actionSection.Children.Add(_analysisText);
            _recommendationText.Margin = new Thickness(0, 6, 0, 0);
            _recommendationText.LineHeight = 20;
            actionSection.Children.Add(_recommendationText);
            Border actionCard = Ui.Card(actionSection, 16);
            actionCard.Margin = new Thickness(0, 0, 0, 14);
            page.Children.Add(actionCard);

            StackPanel outputSection = new StackPanel();
            outputSection.Children.Add(Ui.SectionHeader("Windows 原始输出", "这里显示 defrag.exe 的实际运行结果；如果失败，输出中会包含错误代码。"));
            _outputBox.IsReadOnly = true;
            _outputBox.AcceptsReturn = true;
            _outputBox.TextWrapping = TextWrapping.NoWrap;
            _outputBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _outputBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _outputBox.MinHeight = 180;
            _outputBox.Height = 220;
            _outputBox.FontFamily = new FontFamily("Consolas");
            _outputBox.FontSize = 12;
            Ui.UseResource(_outputBox, TextBox.BackgroundProperty, "BgBrush");
            Ui.UseResource(_outputBox, TextBox.ForegroundProperty, "TextBrush");
            Ui.UseResource(_outputBox, TextBox.BorderBrushProperty, "BorderBrush");
            _outputBox.Padding = new Thickness(10);
            _outputBox.Text = "点击“分析所选磁盘”后，这里将显示 Windows 的原始输出。";
            outputSection.Children.Add(_outputBox);
            page.Children.Add(Ui.Card(outputSection, 16));

            Content = Ui.Scroll(page);
            LoadDrives();
        }

        public void OnNavigatedTo()
        {
            if (!_navigated)
            {
                _navigated = true;
                return;
            }
            if (!_busy) LoadDrives();
        }

        private void OnOpenOptimizeSettingsClick(object sender, RoutedEventArgs e)
        {
            string error;
            if (!ShellService.OpenOptimizeDrives(out error))
            {
                AppDialogs.Error(Window.GetWindow(this), "无法打开 Windows 优化驱动器",
                    string.IsNullOrEmpty(error) ? "系统未能打开优化驱动器窗口。" : error);
            }
        }

        private void LoadDrives()
        {
            if (_busy) return;
            char previous = _selectedLetter;
            bool hadSelection = _hasSelection;
            _suppressSelection = true;
            try
            {
                _drivePanel.Children.Clear();
                _driveButtons.Clear();
                _drives = _services.Drives.GetFixedDrives();
                _hasSelection = false;
                _volumeInfo = null;
                _lastAnalysis = null;
                if (_drives.Count == 0)
                {
                    _drivePanel.Children.Add(Ui.Text("未检测到固定磁盘。", 12, "MutedBrush", false));
                    _driveDetail.Text = string.Empty;
                    _analysisText.Text = "没有可分析的磁盘。";
                    _recommendationText.Text = string.Empty;
                    _statusText.Text = "未检测到固定磁盘。";
                    UpdateActionButtons();
                    return;
                }

                string groupName = "defragDrive_" + Guid.NewGuid().ToString("N");
                for (int i = 0; i < _drives.Count; i++)
                {
                    DriveInfoModel drive = _drives[i];
                    RadioButton button = new RadioButton();
                    Style style = Ui.Style("PillRadio");
                    if (style != null) button.Style = style;
                    button.GroupName = groupName;
                    button.Content = drive.Letter + " 盘 · " + drive.FreeText;
                    button.Tag = drive.Letter;
                    button.Checked += OnDriveChecked;
                    AutomationProperties.SetAutomationId(button, "DefragDrive_" + drive.Letter);
                    AutomationProperties.SetName(button, drive.Letter + " 盘");
                    _drivePanel.Children.Add(button);
                    _driveButtons.Add(button);
                }

                char wanted = hadSelection ? previous : 'C';
                bool found = false;
                for (int i = 0; i < _drives.Count; i++)
                {
                    if (char.ToUpperInvariant(_drives[i].Letter) == char.ToUpperInvariant(wanted))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    wanted = _drives[0].Letter;
                }
                for (int i = 0; i < _driveButtons.Count; i++)
                {
                    RadioButton button = _driveButtons[i];
                    if (button.Tag is char && char.ToUpperInvariant((char)button.Tag) == char.ToUpperInvariant(wanted))
                    {
                        button.IsChecked = true;
                        break;
                    }
                }
                _selectedLetter = char.ToUpperInvariant(wanted);
                _suppressSelection = false;
                SelectDrive(char.ToUpperInvariant(wanted));
            }
            finally
            {
                _suppressSelection = false;
            }
        }

        private void OnDriveChecked(object sender, RoutedEventArgs e)
        {
            if (_suppressSelection || _busy) return;
            RadioButton button = sender as RadioButton;
            if (button == null) return;
            if (!(button.Tag is char)) return;
            char letter = (char)button.Tag;
            if (!_hasSelection || char.ToUpperInvariant(letter) != char.ToUpperInvariant(_selectedLetter))
            {
                SelectDrive(letter);
            }
        }

        private void SelectDrive(char letter)
        {
            _selectedLetter = char.ToUpperInvariant(letter);
            _hasSelection = true;
            _lastAnalysis = null;
            DriveInfoModel drive = FindDrive(_selectedLetter);
            _volumeInfo = drive == null ? null : _defrag.GetVolumeInfo(drive);
            _outputBox.Text = "点击“分析所选磁盘”后，这里将显示 Windows 的原始输出。";
            if (_volumeInfo == null)
            {
                _driveDetail.Text = string.Empty;
                _analysisText.Text = "无法读取该磁盘的信息。";
                _recommendationText.Text = string.Empty;
                _statusText.Text = "无法读取该磁盘的信息。";
                UpdateActionButtons();
                return;
            }

            string usedPercent = _volumeInfo.TotalBytes <= 0
                ? "0"
                : ((double)_volumeInfo.UsedBytes / _volumeInfo.TotalBytes * 100d).ToString("0.#", CultureInfo.InvariantCulture);
            _driveDetail.Text = _selectedLetter + ":  ·  " + _volumeInfo.Label + "  ·  " + _volumeInfo.FileSystem +
                "\n介质类型：" + _volumeInfo.MediaSummary +
                "\n" + _volumeInfo.CapacityText + "  ·  已用 " + SizeUtil.Format(_volumeInfo.UsedBytes) + "（" + usedPercent + "%）";
            _analysisText.Text = "尚未分析 " + _selectedLetter + ":。";
            _recommendationText.Text = DefragService.GetRecommendation(_volumeInfo, null);
            _statusText.Text = _volumeInfo.IsSolidState
                ? "固态硬盘通常无需碎片整理，可直接执行优化以发送 TRIM。"
                : "点击“分析所选磁盘”查看碎片情况。";
            UpdateActionButtons();
        }

        private DriveInfoModel FindDrive(char letter)
        {
            for (int i = 0; i < _drives.Count; i++)
            {
                if (char.ToUpperInvariant(_drives[i].Letter) == char.ToUpperInvariant(letter)) return _drives[i];
            }
            return null;
        }

        private void UpdateActionButtons()
        {
            bool ready = !_busy && _hasSelection && _volumeInfo != null;
            if (_analyzeButton != null) _analyzeButton.IsEnabled = ready;
            if (_optimizeButton != null) _optimizeButton.IsEnabled = ready;
            for (int i = 0; i < _driveButtons.Count; i++)
            {
                _driveButtons[i].IsEnabled = !_busy;
            }
        }

        private void SetBusy(bool busy, string status)
        {
            _busy = busy;
            _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (!string.IsNullOrEmpty(status)) _statusText.Text = status;
            UpdateActionButtons();
        }

        private async void OnAnalyzeClick(object sender, RoutedEventArgs e)
        {
            if (_busy || !_hasSelection || _volumeInfo == null) return;
            char letter = _selectedLetter;
            DefragVolumeInfo volume = _volumeInfo;
            _outputBox.Text = string.Empty;
            _analysisText.Text = "正在分析...";
            _recommendationText.Text = string.Empty;
            SetBusy(true, "正在分析 " + letter + ":，请稍候。");
            DefragResult result = await Task.Run(delegate
            {
                return _defrag.Run(letter, DefragOperation.Analyze, delegate(string line)
                {
                    AppendOutput(line);
                });
            });
            SetBusy(false, result.Summary);
            if (result.Success)
            {
                _lastAnalysis = result.Analysis;
                _analysisText.Text = BuildAnalysisText(letter, result.Analysis);
                _recommendationText.Text = DefragService.GetRecommendation(volume, result.Analysis);
            }
            else
            {
                _analysisText.Text = "分析失败。";
                _recommendationText.Text = string.IsNullOrEmpty(result.Error) ? "请查看下方原始输出。" : result.Error;
            }
        }

        private async void OnOptimizeClick(object sender, RoutedEventArgs e)
        {
            if (_busy || !_hasSelection || _volumeInfo == null) return;
            char letter = _selectedLetter;
            DefragVolumeInfo volume = _volumeInfo;
            string actionText;
            if (volume.IsSolidState)
            {
                actionText = "Windows 将向该固态硬盘发送 TRIM 指令，不会执行传统碎片整理。";
            }
            else if (volume.IsHardDisk)
            {
                actionText = "Windows 将整理该机械硬盘上的碎片文件。";
            }
            else
            {
                actionText = "未识别出磁盘介质类型，Windows 会根据实际磁盘类型自动选择优化方式。";
            }
            if (!AppDialogs.Confirm(Window.GetWindow(this), "优化磁盘 " + letter + ":",
                actionText + "\n\n建议接通电源，优化可能需要几分钟，过程中请不要关闭程序或断电。是否继续？", "开始优化"))
            {
                return;
            }
            _outputBox.Text = string.Empty;
            _analysisText.Text = "正在优化...";
            _recommendationText.Text = string.Empty;
            SetBusy(true, "正在优化 " + letter + ":，请稍候。");
            DefragResult result = await Task.Run(delegate
            {
                return _defrag.Run(letter, DefragOperation.Optimize, delegate(string line)
                {
                    AppendOutput(line);
                });
            });
            SetBusy(false, result.Summary);
            if (result.Success)
            {
                _analysisText.Text = "优化完成。";
                _recommendationText.Text = DefragService.GetRecommendation(volume, _lastAnalysis);
            }
            else
            {
                _analysisText.Text = "优化失败。";
                _recommendationText.Text = string.IsNullOrEmpty(result.Error) ? "请查看下方原始输出。" : result.Error;
            }
        }

        private static string BuildAnalysisText(char letter, DefragAnalysis analysis)
        {
            if (analysis == null || !analysis.Parsed)
            {
                return letter + ": 已调用 Windows 分析，但未能从输出中解析出碎片数据；请查看下方原始输出。";
            }
            StringBuilder builder = new StringBuilder(letter + ": 分析完成");
            if (analysis.FragmentationPercent.HasValue)
            {
                builder.Append("，碎片率 ").Append(analysis.FragmentationPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)).Append("%");
            }
            if (analysis.FragmentedFiles.HasValue)
            {
                builder.Append("，碎片文件 ").Append(analysis.FragmentedFiles.Value.ToString("N0", CultureInfo.InvariantCulture)).Append(" 个");
            }
            if (analysis.AverageFragmentsPerFile.HasValue)
            {
                builder.Append("，平均每文件碎片数 ").Append(analysis.AverageFragmentsPerFile.Value.ToString("0.##", CultureInfo.InvariantCulture));
            }
            return builder.ToString();
        }

        private void AppendOutput(string line)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(delegate { AppendOutput(line); }));
                return;
            }
            if (string.IsNullOrEmpty(line)) return;
            if (_outputBox.Text.Length > 0)
            {
                _outputBox.AppendText(Environment.NewLine);
            }
            _outputBox.AppendText(line);
            _outputBox.ScrollToEnd();
        }
    }
}

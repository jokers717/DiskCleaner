using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class SettingsPage : UserControl, INavPage
    {
        private readonly AppServices _services;
        private readonly CheckBox _autoScan = new CheckBox();
        private readonly CheckBox _includeStore = new CheckBox();
        private readonly CheckBox _showSystem = new CheckBox();
        private readonly CheckBox _confirmNormal = new CheckBox();
        private readonly List<RadioButton> _largeRadios = new List<RadioButton>();
        private readonly List<RadioButton> _dupRadios = new List<RadioButton>();
        private readonly List<RadioButton> _selectionRadios = new List<RadioButton>();
        private readonly List<RadioButton> _deleteRadios = new List<RadioButton>();
        private readonly TextBlock _backupPathText = Ui.Text("", 12.5, "TextBrush", true);
        private readonly TextBox _retentionBox = new TextBox();
        private readonly TextBlock _updateStatus = Ui.Text("", 12, "MutedBrush", false);
        private readonly CheckBox _autoCheckUpdates = new CheckBox();
        private readonly List<RadioButton> _themeRadios = new List<RadioButton>();
        private readonly Border _accentSwatch = new Border();
        private readonly Border _backgroundSwatch = new Border();
        private TextBlock _accentValueText;
        private TextBlock _backgroundValueText;
        private TextBlock _backgroundImageText;
        private TextBlock _themeStatus;
        private bool _appearanceLoading;
        private Button _checkUpdateButton;
        private bool _updateBusy;
        private readonly List<RadioButton> _updateSourceRadios = new List<RadioButton>();
        private bool _updateSourceLoading;
        private AppSettingsSnapshot _savedBaseline;
        private readonly List<string> _pendingBackgroundImageDeletes = new List<string>();
        private bool _restartRequested;

        public SettingsPage(AppServices services)
        {
            _services = services;
            StackPanel page = new StackPanel();
            page.Margin = new Thickness(28, 24, 28, 28);
            Grid header = new Grid();
            header.Margin = new Thickness(0, 0, 0, 18);
            header.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            header.ColumnDefinitions.Add(Ui.Column(GridLength.Auto));
            StackPanel headerText = Ui.PageHeader("设置",
                "调整清理勾选、备份、扫描和权限相关选项。设置保存在当前用户目录，离开设置页面时自动保存。");
            headerText.Margin = new Thickness(0);
            header.Children.Add(headerText);
            Button reset = Ui.Button("恢复默认设置", "SecondaryButton", OnResetClick);
            reset.VerticalAlignment = VerticalAlignment.Top;
            reset.Margin = new Thickness(16, 2, 0, 0);
            AutomationProperties.SetAutomationId(reset, "ResetSettingsButton");
            Grid.SetColumn(reset, 1);
            header.Children.Add(reset);
            page.Children.Add(header);

            page.Children.Add(BuildAppearanceCard());
            page.Children.Add(BuildAdminCard());
            page.Children.Add(BuildSelectionCard());
            page.Children.Add(BuildBackupCard());
            page.Children.Add(BuildScanCard());
            page.Children.Add(BuildThresholdCard());
            page.Children.Add(BuildUpdateCard());
            page.Children.Add(BuildAboutCard());

            LoadControlsFromSettings();
            _savedBaseline = AppSettings.CaptureSnapshot();
            Content = Ui.Scroll(page);
        }

        public void OnNavigatedTo()
        {
            _services.ClearUpdateNotification();
        }

        private FrameworkElement BuildAdminCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("权限", null));
            bool admin = AdminUtil.IsAdministrator();
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Children.Add(Ui.Badge(admin ? "管理员模式" : "标准权限", admin ? "SafeBadgeBgBrush" : "ConfirmBadgeBgBrush",
                admin ? "GreenBrush" : "YellowBrush"));
            TextBlock state = Ui.Text(admin ? "程序正以管理员权限运行" : "程序当前未以管理员权限运行", 12.5, "TextBrush", true);
            state.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(state);
            panel.Children.Add(row);

            TextBlock note = Ui.Text(
                "清理系统缓存、打开部分文件位置或卸载某些应用需要管理员权限。当前为普通权限时，这些操作可能被系统拒绝或显示不完整。\n\n" +
                "可以点击下方按钮以管理员身份重启程序；程序只会清理已列出的垃圾位置，清理前可选直接删除或先保存备份。",
                12, "MutedBrush", false);
            note.LineHeight = 20;
            note.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(note);

            if (!admin)
            {
                Button elevate = Ui.Button("以管理员身份重启", "PrimaryButton", OnElevateClick);
                elevate.Margin = new Thickness(0, 12, 0, 0);
                elevate.HorizontalAlignment = HorizontalAlignment.Left;
                panel.Children.Add(elevate);
            }

            Border card = Ui.Card(panel, 18);
            card.Margin = new Thickness(0, 0, 0, 14);
            return card;
        }

        private FrameworkElement BuildAppearanceCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("主题与背景",
                "选择基础主题，或自定义强调色与背景色；也可以导入本地图片，图片会覆盖窗口背景板。"));

            panel.Children.Add(Ui.Text("基础主题", 12.5, "MutedBrush", false));
            WrapPanel themeRow = new WrapPanel();
            themeRow.Margin = new Thickness(0, 7, 0, 12);
            AddThemePill(themeRow, AppTheme.Black, "黑色");
            AddThemePill(themeRow, AppTheme.White, "白色");
            AddThemePill(themeRow, AppTheme.Blue, "蓝色");
            AddThemePill(themeRow, AppTheme.Red, "红色");
            AddThemePill(themeRow, AppTheme.Custom, "自定义");
            panel.Children.Add(themeRow);

            WrapPanel colorRow = new WrapPanel();
            colorRow.Margin = new Thickness(0, 0, 0, 12);
            StackPanel accentGroup = new StackPanel();
            accentGroup.Orientation = Orientation.Horizontal;
            accentGroup.Margin = new Thickness(0, 0, 24, 0);
            _accentSwatch.Width = 20;
            _accentSwatch.Height = 20;
            _accentSwatch.CornerRadius = new CornerRadius(4);
            _accentSwatch.BorderThickness = new Thickness(1);
            _accentSwatch.VerticalAlignment = VerticalAlignment.Center;
            Ui.UseResource(_accentSwatch, Border.BorderBrushProperty, "BorderBrush");
            accentGroup.Children.Add(_accentSwatch);
            Button accentButton = Ui.Button("选择强调色", "SecondaryButton", OnPickAccentClick);
            accentButton.Margin = new Thickness(8, 0, 0, 0);
            accentGroup.Children.Add(accentButton);
            _accentValueText = Ui.Text("", 12, "MutedBrush", false);
            _accentValueText.Margin = new Thickness(8, 0, 0, 0);
            _accentValueText.VerticalAlignment = VerticalAlignment.Center;
            accentGroup.Children.Add(_accentValueText);
            colorRow.Children.Add(accentGroup);

            StackPanel backgroundGroup = new StackPanel();
            backgroundGroup.Orientation = Orientation.Horizontal;
            _backgroundSwatch.Width = 20;
            _backgroundSwatch.Height = 20;
            _backgroundSwatch.CornerRadius = new CornerRadius(4);
            _backgroundSwatch.BorderThickness = new Thickness(1);
            _backgroundSwatch.VerticalAlignment = VerticalAlignment.Center;
            Ui.UseResource(_backgroundSwatch, Border.BorderBrushProperty, "BorderBrush");
            backgroundGroup.Children.Add(_backgroundSwatch);
            Button backgroundButton = Ui.Button("选择背景色", "SecondaryButton", OnPickBackgroundClick);
            backgroundButton.Margin = new Thickness(8, 0, 0, 0);
            backgroundGroup.Children.Add(backgroundButton);
            _backgroundValueText = Ui.Text("", 12, "MutedBrush", false);
            _backgroundValueText.Margin = new Thickness(8, 0, 0, 0);
            _backgroundValueText.VerticalAlignment = VerticalAlignment.Center;
            backgroundGroup.Children.Add(_backgroundValueText);
            colorRow.Children.Add(backgroundGroup);
            panel.Children.Add(colorRow);

            WrapPanel imageRow = new WrapPanel();
            imageRow.Margin = new Thickness(0, 0, 0, 6);
            TextBlock imageLabel = Ui.Text("窗口背景图片", 12.5, "MutedBrush", false);
            imageLabel.Margin = new Thickness(0, 0, 12, 0);
            imageLabel.VerticalAlignment = VerticalAlignment.Center;
            imageRow.Children.Add(imageLabel);
            Button pickImage = Ui.Button("选择图片", "SecondaryButton", OnPickBackgroundImageClick);
            AutomationProperties.SetAutomationId(pickImage, "PickThemeBackgroundImage");
            imageRow.Children.Add(pickImage);
            Button removeImage = Ui.Button("移除图片", "SecondaryButton", OnRemoveBackgroundImageClick);
            removeImage.Margin = new Thickness(8, 0, 0, 0);
            AutomationProperties.SetAutomationId(removeImage, "RemoveThemeBackgroundImage");
            imageRow.Children.Add(removeImage);
            panel.Children.Add(imageRow);

            _backgroundImageText = Ui.Text("", 12.5, "MutedBrush", false);
            _backgroundImageText.Margin = new Thickness(0, 4, 0, 10);
            _backgroundImageText.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(_backgroundImageText);

            TextBlock note = Ui.Text(
                "背景图片支持 PNG、JPG、JPEG、BMP 和 GIF。导入后图片会覆盖纯色背景，并在下次启动时继续使用。\n" +
                "背景图片会复制到当前用户配置目录，离开这个配置目录或删除配置目录后需要重新导入。",
                11.5, "MutedBrush", false);
            note.LineHeight = 18;
            note.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Add(note);

            _themeStatus = Ui.Text("", 12, "MutedBrush", false);
            _themeStatus.Margin = new Thickness(0, 2, 0, 0);
            _themeStatus.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(_themeStatus);

            Border card = Ui.Card(panel, 18);
            card.Margin = new Thickness(0, 0, 0, 14);
            return card;
        }

        private void AddThemePill(WrapPanel panel, AppTheme value, string label)
        {
            RadioButton radio = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) radio.Style = style;
            radio.GroupName = "settingsTheme";
            radio.Content = label;
            radio.Tag = value;
            AutomationProperties.SetAutomationId(radio, "SettingsTheme_" + value.ToString());
            radio.Checked += OnThemePresetChanged;
            panel.Children.Add(radio);
            _themeRadios.Add(radio);
        }

        private void OnThemePresetChanged(object sender, RoutedEventArgs e)
        {
            if (_appearanceLoading) return;
            RadioButton radio = sender as RadioButton;
            if (radio == null || !(radio.Tag is AppTheme)) return;
            AppTheme selected = (AppTheme)radio.Tag;
            if (selected == AppTheme.Custom && AppSettings.Theme != AppTheme.Custom)
            {
                ThemePalette current = ThemeManager.Current;
                if (current == null) current = ThemeManager.ResolvePalette();
                AppSettings.ThemeAccentColor = ThemeManager.ColorToHex(current.Accent);
                AppSettings.ThemeBackgroundColor = ThemeManager.ColorToHex(current.Bg);
            }
            AppSettings.Theme = selected;
            ApplyAndSaveAppearance();
        }

        private void OnPickAccentClick(object sender, RoutedEventArgs e)
        {
            Color initial;
            if (!ThemeManager.TryParseHex(AppSettings.ThemeAccentColor, out initial))
            {
                initial = ThemeManager.Current != null ? ThemeManager.Current.Accent : Colors.DodgerBlue;
            }
            Color selected;
            if (!ColorPickerWindow.Pick(Window.GetWindow(this), "选择强调色", initial, out selected)) return;
            AppSettings.Theme = AppTheme.Custom;
            AppSettings.ThemeAccentColor = ThemeManager.ColorToHex(selected);
            ApplyAndSaveAppearance();
        }

        private void OnPickBackgroundClick(object sender, RoutedEventArgs e)
        {
            Color initial;
            if (!ThemeManager.TryParseHex(AppSettings.ThemeBackgroundColor, out initial))
            {
                initial = ThemeManager.Current != null ? ThemeManager.Current.Bg : Color.FromRgb(14, 18, 24);
            }
            Color selected;
            if (!ColorPickerWindow.Pick(Window.GetWindow(this), "选择背景色", initial, out selected)) return;
            AppSettings.Theme = AppTheme.Custom;
            AppSettings.ThemeBackgroundColor = ThemeManager.ColorToHex(selected);
            ApplyAndSaveAppearance();
        }

        private void OnPickBackgroundImageClick(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.OpenFileDialog dialog = new System.Windows.Forms.OpenFileDialog())
            {
                dialog.Title = "选择窗口背景图片";
                dialog.Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif|所有文件|*.*";
                dialog.CheckFileExists = true;
                if (!string.IsNullOrEmpty(AppSettings.ThemeBackgroundImage)
                    && System.IO.File.Exists(AppSettings.ThemeBackgroundImage))
                {
                    dialog.InitialDirectory = System.IO.Path.GetDirectoryName(AppSettings.ThemeBackgroundImage);
                }
                else if (System.IO.Directory.Exists(ThemeManager.BackgroundImageDirectory))
                {
                    dialog.InitialDirectory = ThemeManager.BackgroundImageDirectory;
                }
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

                string storedPath;
                string error;
                if (!ThemeManager.ImportBackgroundImage(dialog.FileName, out storedPath, out error))
                {
                    Ui.UseResource(_themeStatus, TextBlock.ForegroundProperty, "RedBrush");
                    _themeStatus.Text = "无法导入背景图片：" + (error ?? "未知错误");
                    return;
                }
                string oldPath = AppSettings.ThemeBackgroundImage;
                AppSettings.ThemeBackgroundImage = storedPath;
                ScheduleBackgroundImageDelete(oldPath);
                ApplyAndSaveAppearance();
            }
        }

        private void OnRemoveBackgroundImageClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(AppSettings.ThemeBackgroundImage))
            {
                Ui.UseResource(_themeStatus, TextBlock.ForegroundProperty, "YellowBrush");
                _themeStatus.Text = "当前没有设置背景图片。";
                return;
            }
            string oldPath = AppSettings.ThemeBackgroundImage;
            AppSettings.ThemeBackgroundImage = string.Empty;
            ScheduleBackgroundImageDelete(oldPath);
            ApplyAndSaveAppearance();
        }

        private void ApplyAndSaveAppearance()
        {
            ThemeManager.Apply();
            string error;
            SettingsSaveErrorKind kind;
            if (!AppSettings.Save(out error, out kind))
            {
                Ui.UseResource(_themeStatus, TextBlock.ForegroundProperty, "RedBrush");
                _themeStatus.Text = "主题已应用，但保存设置失败：" + (error ?? "未知错误");
                UpdateAppearanceDisplay();
                HandleSettingsSaveFailure(error, kind == SettingsSaveErrorKind.AccessDenied);
                return;
            }
            OnSettingsSaved();
            Ui.UseResource(_themeStatus, TextBlock.ForegroundProperty, "GreenBrush");
            _themeStatus.Text = "主题已应用并保存。";
            UpdateAppearanceDisplay();
        }

        private void ScheduleBackgroundImageDelete(string oldPath)
        {
            if (string.IsNullOrWhiteSpace(oldPath)) return;
            if (string.Equals(oldPath, AppSettings.ThemeBackgroundImage, StringComparison.OrdinalIgnoreCase)) return;
            for (int i = 0; i < _pendingBackgroundImageDeletes.Count; i++)
            {
                if (string.Equals(_pendingBackgroundImageDeletes[i], oldPath, StringComparison.OrdinalIgnoreCase)) return;
            }
            _pendingBackgroundImageDeletes.Add(oldPath);
        }

        private void FlushPendingBackgroundImageDeletes()
        {
            for (int i = 0; i < _pendingBackgroundImageDeletes.Count; i++)
            {
                ThemeManager.DeleteBackgroundImageIfOwned(_pendingBackgroundImageDeletes[i]);
            }
            _pendingBackgroundImageDeletes.Clear();
        }

        private void OnSettingsSaved()
        {
            FlushPendingBackgroundImageDeletes();
            _savedBaseline = AppSettings.CaptureSnapshot();
        }

        private static bool SameBackupRoot(string left, string right)
        {
            string a = (left ?? string.Empty).TrimEnd('\\', '/');
            string b = (right ?? string.Empty).TrimEnd('\\', '/');
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private void RevertUnsavedChanges()
        {
            if (_savedBaseline == null) return;
            string failedBackgroundImage = AppSettings.ThemeBackgroundImage;
            string baselineBackup = _savedBaseline.BackupDirectory;
            if (!SameBackupRoot(_services.Backup.Root, baselineBackup))
            {
                string migrateError;
                string normalized;
                if (_services.Backup.ChangeRoot(baselineBackup, out migrateError, out normalized))
                {
                    AppSettings.BackupDirectory = normalized;
                }
                else
                {
                    AppDialogs.Error(Window.GetWindow(this), "无法恢复备份目录",
                        (migrateError ?? "迁移备份目录失败。") + "\n\n其余未保存的设置会恢复为上次保存的值；备份目录仍保持当前状态。");
                    _savedBaseline.BackupDirectory = _services.Backup.Root;
                }
            }
            AppSettings.ApplySnapshot(_savedBaseline);
            AppSettings.BackupDirectory = _services.Backup.Root;
            _pendingBackgroundImageDeletes.Clear();
            if (!string.IsNullOrEmpty(failedBackgroundImage)
                && !string.Equals(failedBackgroundImage, AppSettings.ThemeBackgroundImage, StringComparison.OrdinalIgnoreCase))
            {
                ThemeManager.DeleteBackgroundImageIfOwned(failedBackgroundImage);
            }
            LoadControlsFromSettings();
            ThemeManager.Apply();
            UpdateAppearanceDisplay();
            Ui.UseResource(_themeStatus, TextBlock.ForegroundProperty, "MutedBrush");
            _themeStatus.Text = "已恢复为上次保存的设置。";
        }

        private bool HandleSettingsSaveFailure(string error, bool permissionDenied)
        {
            Window owner = Window.GetWindow(this);
            SettingsSaveFailureChoice choice = AppDialogs.ShowSettingsSaveFailure(owner, error ?? "未知错误", permissionDenied);
            if (choice == SettingsSaveFailureChoice.RestartAsAdmin)
            {
                string restartError;
                if (AdminUtil.RestartElevated(out restartError))
                {
                    _restartRequested = true;
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Normal, new Action(delegate
                    {
                        Application.Current.Shutdown();
                    }));
                }
                else
                {
                    AppDialogs.Error(owner, "提权失败", restartError ?? "无法启动管理员实例。");
                }
                return false;
            }
            if (choice == SettingsSaveFailureChoice.RevertUnsaved)
            {
                RevertUnsavedChanges();
                return true;
            }
            return false;
        }

        private void UpdateAppearanceDisplay()
        {
            Color accent;
            if (!ThemeManager.TryParseHex(AppSettings.ThemeAccentColor, out accent)) accent = Colors.Transparent;
            _accentSwatch.Background = new SolidColorBrush(accent);
            _accentValueText.Text = AppSettings.ThemeAccentColor ?? string.Empty;

            Color background;
            if (!ThemeManager.TryParseHex(AppSettings.ThemeBackgroundColor, out background)) background = Colors.Transparent;
            _backgroundSwatch.Background = new SolidColorBrush(background);
            _backgroundValueText.Text = AppSettings.ThemeBackgroundColor ?? string.Empty;

            _backgroundImageText.Text = string.IsNullOrWhiteSpace(AppSettings.ThemeBackgroundImage)
                ? "当前背景图片：未设置（使用纯色背景）"
                : "当前背景图片：" + AppSettings.ThemeBackgroundImage;
        }

        private FrameworkElement BuildSelectionCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("清理默认勾选方式", "扫描完成后按这里的方式初始化每个清理项。系统级操作和需确认项即使被默认勾选，清理前仍会显示高后果提示并要求确认。"));
            WrapPanel row = new WrapPanel();
            row.Margin = new Thickness(0, 8, 0, 0);
            AddSelectionPill(row, SelectionPolicy.Recommended, "推荐项（安全缓存）");
            AddSelectionPill(row, SelectionPolicy.All, "全部勾选");
            AddSelectionPill(row, SelectionPolicy.None, "全部不勾选");
            panel.Children.Add(row);
            TextBlock note = Ui.Text(
                "推荐项只勾选低风险、可再生成的缓存；全部勾选会把休眠文件、系统还原点等系统级操作也设为默认勾选，全部不勾选则扫描后不预选任何内容。",
                11.5, "MutedBrush", false);
            note.Margin = new Thickness(0, 10, 0, 0);
            note.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(note);
            Border card = Ui.Card(panel, 18);
            card.Margin = new Thickness(0, 0, 0, 14);
            return card;
        }

        private FrameworkElement BuildBackupCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("清理备份", "选择删除方式：直接删除不会创建备份，删除后无法恢复；备份后删除会先复制到磁盘清理器备份文件夹，并保留原始相对路径清单。备份目录按磁盘分别存放，默认保留 30 天后自动清理过期批次。"));
            panel.Children.Add(Ui.Text("默认删除方式", 12.5, "MutedBrush", false));
            WrapPanel deleteRow = new WrapPanel();
            deleteRow.Margin = new Thickness(0, 7, 0, 12);
            AddDeleteStrategyPill(deleteRow, DeleteStrategy.Direct, "直接删除");
            AddDeleteStrategyPill(deleteRow, DeleteStrategy.Backup, "备份后删除");
            panel.Children.Add(deleteRow);
            panel.Children.Add(Ui.Text("当前备份目录", 12.5, "MutedBrush", false));
            _backupPathText.Margin = new Thickness(0, 5, 0, 8);
            _backupPathText.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(_backupPathText);

            StackPanel pathButtons = new StackPanel();
            pathButtons.Orientation = Orientation.Horizontal;
            pathButtons.Margin = new Thickness(0, 0, 0, 12);
            Button changeBackup = Ui.Button("更改备份目录", "SecondaryButton", OnChangeBackupClick);
            pathButtons.Children.Add(changeBackup);
            Button resetBackup = Ui.Button("恢复默认备份位置", "SecondaryButton", OnResetBackupClick);
            resetBackup.Margin = new Thickness(8, 0, 0, 0);
            resetBackup.ToolTip = "恢复为软件安装目录下的 Backup 文件夹，并把现有备份迁移过去";
            pathButtons.Children.Add(resetBackup);
            Button openBackup = Ui.Button("打开备份目录", "SecondaryButton", OnOpenBackupClick);
            openBackup.Margin = new Thickness(8, 0, 0, 0);
            pathButtons.Children.Add(openBackup);
            Button purgeBackup = Ui.Button("清理过期备份", "SecondaryButton", OnPurgeBackupClick);
            purgeBackup.Margin = new Thickness(8, 0, 0, 0);
            pathButtons.Children.Add(purgeBackup);
            panel.Children.Add(pathButtons);

            StackPanel retentionRow = new StackPanel();
            retentionRow.Orientation = Orientation.Horizontal;
            TextBlock retentionLabel = Ui.Text("备份保留天数（1–3650）", 12.5, "MutedBrush", false);
            retentionLabel.VerticalAlignment = VerticalAlignment.Center;
            retentionRow.Children.Add(retentionLabel);
            _retentionBox.Width = 76;
            _retentionBox.Margin = new Thickness(10, 0, 0, 0);
            _retentionBox.VerticalContentAlignment = VerticalAlignment.Center;
            retentionRow.Children.Add(_retentionBox);
            TextBlock retentionHint = Ui.Text(" 超过保留时间的备份批次会在程序启动或离开设置页自动保存时清理。", 11.5, "MutedBrush", false);
            retentionHint.VerticalAlignment = VerticalAlignment.Center;
            retentionRow.Children.Add(retentionHint);
            panel.Children.Add(retentionRow);

            TextBlock note = Ui.Text(
                "更改备份目录时会把旧目录中的备份迁移到新目录，并删除旧目录中由本程序创建的备份文件夹和空目录；修改前请确保新目录位于本机固定磁盘上。",
                11.5, "MutedBrush", false);
            note.Margin = new Thickness(0, 10, 0, 0);
            note.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(note);
            Border card = Ui.Card(panel, 18);
            card.Margin = new Thickness(0, 0, 0, 18);
            return card;
        }

        private FrameworkElement BuildScanCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("扫描与列表默认行为", null));
            _autoScan.Content = "切换扫描磁盘后自动开始当前页面的扫描";
            _autoScan.Margin = new Thickness(0, 4, 0, 10);
            panel.Children.Add(_autoScan);
            _includeStore.Content = "应用卸载列表默认包含商店应用";
            _includeStore.Margin = new Thickness(0, 0, 0, 10);
            panel.Children.Add(_includeStore);
            _showSystem.Content = "应用卸载列表默认显示系统组件和更新";
            _showSystem.Margin = new Thickness(0, 0, 0, 10);
            panel.Children.Add(_showSystem);
            _confirmNormal.Content = "执行普通卸载前始终弹出确认框";
            _confirmNormal.Margin = new Thickness(0, 0, 0, 10);
            panel.Children.Add(_confirmNormal);
            Border card = Ui.Card(panel, 18);
            card.Margin = new Thickness(0, 0, 0, 14);
            return card;
        }

        private FrameworkElement BuildThresholdCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("默认扫描阈值", "降低阈值可以找到更多文件，但会增加扫描时间；大文件扫描结果最多显示 500 个，重复文件最多显示 150 组，按可节省空间排序。"));

            panel.Children.Add(Ui.Text("大文件最小大小", 12.5, "MutedBrush", false));
            WrapPanel largeRow = new WrapPanel();
            largeRow.Margin = new Thickness(0, 7, 0, 12);
            AddSizePill(largeRow, _largeRadios, "settingsLargeSize", 100, "100 MB");
            AddSizePill(largeRow, _largeRadios, "settingsLargeSize", 500, "500 MB");
            AddSizePill(largeRow, _largeRadios, "settingsLargeSize", 1024, "1 GB");
            AddSizePill(largeRow, _largeRadios, "settingsLargeSize", 2048, "2 GB");
            panel.Children.Add(largeRow);

            panel.Children.Add(Ui.Text("重复文件最小大小", 12.5, "MutedBrush", false));
            WrapPanel dupRow = new WrapPanel();
            dupRow.Margin = new Thickness(0, 7, 0, 0);
            AddSizePill(dupRow, _dupRadios, "settingsDupSize", 1, "1 MB");
            AddSizePill(dupRow, _dupRadios, "settingsDupSize", 10, "10 MB");
            AddSizePill(dupRow, _dupRadios, "settingsDupSize", 50, "50 MB");
            AddSizePill(dupRow, _dupRadios, "settingsDupSize", 100, "100 MB");
            panel.Children.Add(dupRow);

            Border card = Ui.Card(panel, 18);
            card.Margin = new Thickness(0, 0, 0, 14);
            return card;
        }

        private FrameworkElement BuildAboutCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("关于", null));
            TextBlock text = Ui.Text(
                AppInfo.ProductLine + "\n" +
                AppInfo.Description + "\n\n" +
                "安全说明：只清理已列出的垃圾位置；不会跟随链接或处理云端占位文件；个人文档、桌面、图片、视频等受保护；" +
                "需确认项目和系统级操作默认不勾选；删除方式可选直接删除或备份后删除（默认直接删除，可在设置中修改）。\n\n" +
                "备份目录：" + _services.Backup.Root + "\n\n作者：怪怪咖",
                12, "MutedBrush", false);
            text.LineHeight = 20;
            panel.Children.Add(text);
            Border card = Ui.Card(panel, 18);
            return card;
        }

        private FrameworkElement BuildUpdateCard()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("版本与更新",
                "当前版本：" + AppInfo.VersionLabel + "。启动时会自动检查 GitHub 和夸克网盘两个更新源。"));
            List<UpdateSourceDefinition> sources = UpdateUi.GetFixedUpdateSources();

            panel.Children.Add(Ui.Text("默认更新源（两个链接都会检查）", 12.5, "MutedBrush", false));
            WrapPanel defaultRow = new WrapPanel();
            defaultRow.Margin = new Thickness(0, 7, 0, 10);
            for (int i = 0; i < sources.Count; i++)
            {
                AddUpdateSourcePill(defaultRow, sources[i]);
            }
            panel.Children.Add(defaultRow);

            for (int i = 0; i < sources.Count; i++)
            {
                panel.Children.Add(BuildUpdateSourceRow(sources[i], i));
            }

            _autoCheckUpdates.Content = "启动时自动检查 GitHub 和夸克网盘更新";
            _autoCheckUpdates.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Add(_autoCheckUpdates);

            _updateStatus.Margin = new Thickness(0, 10, 0, 4);
            _updateStatus.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(_updateStatus);
            _checkUpdateButton = Ui.Button("检查更新", "PrimaryButton", OnCheckUpdateClick);
            _checkUpdateButton.HorizontalAlignment = HorizontalAlignment.Left;
            _checkUpdateButton.MinWidth = 110;
            _checkUpdateButton.Margin = new Thickness(0, 8, 0, 0);
            AutomationProperties.SetAutomationId(_checkUpdateButton, "CheckUpdateButton");
            panel.Children.Add(_checkUpdateButton);
            Button releaseNotes = Ui.Button("查看各版本更新内容", "SecondaryButton", OnOpenReleaseNotesClick);
            releaseNotes.HorizontalAlignment = HorizontalAlignment.Left;
            releaseNotes.MinWidth = 150;
            releaseNotes.Margin = new Thickness(0, 8, 0, 0);
            AutomationProperties.SetAutomationId(releaseNotes, "OpenReleaseNotesButton");
            panel.Children.Add(releaseNotes);
            string noteText = "两个更新源都会在启动和手动检查时同时检测；版本相同时使用默认更新源，另一个源版本更高时优先使用新版本。"
                + "GitHub 通常可在程序内下载更新；夸克网盘未登录时可能需要打开分享页手动下载。修改默认源后离开设置页时会自动保存。";
            TextBlock note = Ui.Text(noteText, 11.5, "MutedBrush", false);
            note.Margin = new Thickness(0, 10, 0, 0);
            note.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(note);
            Border card = Ui.Card(panel, 18);
            card.Margin = new Thickness(0, 0, 0, 14);
            return card;
        }

        private FrameworkElement BuildUpdateSourceRow(UpdateSourceDefinition source, int index)
        {
            StackPanel panel = new StackPanel();
            panel.Margin = new Thickness(0, index == 0 ? 0 : 10, 0, 0);
            string sourceName = string.IsNullOrEmpty(source.Name) ? source.TypeLabel : source.Name;
            panel.Children.Add(Ui.Text(sourceName, 12.5, "TextBrush", true));
            string url = source.Url ?? string.Empty;
            TextBlock link = Ui.Text(url, 12, "MutedBrush", false);
            link.Margin = new Thickness(0, 4, 0, 0);
            link.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(link);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 6, 0, 0);
            string capturedUrl = url;
            string capturedName = sourceName;
            Button copy = Ui.Button("复制链接", "SecondaryButton", delegate { CopyUpdateLink(capturedUrl, capturedName); });
            copy.MinWidth = 88;
            AutomationProperties.SetAutomationId(copy, "CopyUpdateSource_" + (source.Id ?? source.Type));
            actions.Children.Add(copy);
            Button open = Ui.Button("打开链接", "SecondaryButton", delegate { OpenUpdateLink(capturedUrl, capturedName); });
            open.Margin = new Thickness(8, 0, 0, 0);
            open.MinWidth = 88;
            AutomationProperties.SetAutomationId(open, "OpenUpdateSource_" + (source.Id ?? source.Type));
            actions.Children.Add(open);
            panel.Children.Add(actions);
            return panel;
        }

        private void AddUpdateSourcePill(WrapPanel panel, UpdateSourceDefinition source)
        {
            RadioButton radio = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) radio.Style = style;
            radio.GroupName = "settingsDefaultUpdateSource";
            radio.Content = string.IsNullOrEmpty(source.Name) ? source.TypeLabel : source.Name;
            radio.Tag = source.Id;
            AutomationProperties.SetAutomationId(radio, "DefaultUpdateSource_" + (source.Id ?? source.Type));
            radio.Checked += OnDefaultUpdateSourceChanged;
            panel.Children.Add(radio);
            _updateSourceRadios.Add(radio);
        }

        private void OnDefaultUpdateSourceChanged(object sender, RoutedEventArgs e)
        {
            if (_updateSourceLoading) return;
            RadioButton radio = sender as RadioButton;
            if (radio == null) return;
            Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "MutedBrush");
            _updateStatus.Text = "已选择“" + Convert.ToString(radio.Content) + "”作为默认更新源，离开设置页时自动保存。";
        }

        private void LoadUpdateSourceSelection()
        {
            _updateSourceLoading = true;
            try
            {
                List<UpdateSourceDefinition> sources = UpdateUi.GetFixedUpdateSources();
                UpdateSourceDefinition selected = UpdateUi.MatchFixedSource(sources, AppSettings.UpdateSource);
                for (int i = 0; i < _updateSourceRadios.Count; i++)
                {
                    string id = Convert.ToString(_updateSourceRadios[i].Tag);
                    _updateSourceRadios[i].IsChecked = selected != null
                        && string.Equals(id, selected.Id, StringComparison.OrdinalIgnoreCase);
                }
            }
            finally
            {
                _updateSourceLoading = false;
            }
        }

        private void AddSizePill(WrapPanel panel, List<RadioButton> list, string groupName, int value, string label)
        {
            RadioButton radio = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) radio.Style = style;
            radio.GroupName = groupName;
            radio.Content = label;
            radio.Tag = value;
            panel.Children.Add(radio);
            list.Add(radio);
        }

        private void AddSelectionPill(WrapPanel panel, SelectionPolicy value, string label)
        {
            RadioButton radio = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) radio.Style = style;
            radio.GroupName = "settingsSelectionMode";
            radio.Content = label;
            radio.Tag = value;
            panel.Children.Add(radio);
            _selectionRadios.Add(radio);
        }

        private void AddDeleteStrategyPill(WrapPanel panel, DeleteStrategy value, string label)
        {
            RadioButton radio = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) radio.Style = style;
            radio.GroupName = "settingsDeleteStrategy";
            radio.Content = label;
            radio.Tag = value;
            panel.Children.Add(radio);
            _deleteRadios.Add(radio);
        }

        private void LoadControlsFromSettings()
        {
            _appearanceLoading = true;
            try
            {
                _autoScan.IsChecked = AppSettings.AutoScanOnDriveChange;
                _includeStore.IsChecked = AppSettings.IncludeStoreApps;
                _showSystem.IsChecked = AppSettings.ShowSystemComponents;
                _confirmNormal.IsChecked = AppSettings.ConfirmBeforeNormalUninstall;
                for (int i = 0; i < _themeRadios.Count; i++)
                {
                    if ((AppTheme)_themeRadios[i].Tag == AppSettings.Theme) _themeRadios[i].IsChecked = true;
                }
                for (int i = 0; i < _largeRadios.Count; i++)
                {
                    if ((int)_largeRadios[i].Tag == AppSettings.LargeMinMegabytes) _largeRadios[i].IsChecked = true;
                }
                for (int i = 0; i < _dupRadios.Count; i++)
                {
                    if ((int)_dupRadios[i].Tag == AppSettings.DuplicateMinMegabytes) _dupRadios[i].IsChecked = true;
                }
                for (int i = 0; i < _selectionRadios.Count; i++)
                {
                    if ((SelectionPolicy)_selectionRadios[i].Tag == AppSettings.DefaultSelectionMode) _selectionRadios[i].IsChecked = true;
                }
                for (int i = 0; i < _deleteRadios.Count; i++)
                {
                    if ((DeleteStrategy)_deleteRadios[i].Tag == AppSettings.DefaultDeleteStrategy) _deleteRadios[i].IsChecked = true;
                }
                _backupPathText.Text = AppSettings.BackupDirectory;
                _retentionBox.Text = AppSettings.BackupRetentionDays.ToString(CultureInfo.InvariantCulture);
                _autoCheckUpdates.IsChecked = AppSettings.AutoCheckUpdates;
                LoadUpdateSourceSelection();
                UpdateAppearanceDisplay();
            }
            finally
            {
                _appearanceLoading = false;
            }
        }

        private void ReadControlsToSettings()
        {
            AppSettings.AutoScanOnDriveChange = _autoScan.IsChecked == true;
            AppSettings.IncludeStoreApps = _includeStore.IsChecked == true;
            AppSettings.ShowSystemComponents = _showSystem.IsChecked == true;
            AppSettings.ConfirmBeforeNormalUninstall = _confirmNormal.IsChecked == true;
            for (int i = 0; i < _largeRadios.Count; i++)
            {
                if (_largeRadios[i].IsChecked == true) AppSettings.LargeMinMegabytes = (int)_largeRadios[i].Tag;
            }
            for (int i = 0; i < _dupRadios.Count; i++)
            {
                if (_dupRadios[i].IsChecked == true) AppSettings.DuplicateMinMegabytes = (int)_dupRadios[i].Tag;
            }
            for (int i = 0; i < _selectionRadios.Count; i++)
            {
                if (_selectionRadios[i].IsChecked == true) AppSettings.DefaultSelectionMode = (SelectionPolicy)_selectionRadios[i].Tag;
            }
            for (int i = 0; i < _deleteRadios.Count; i++)
            {
                if (_deleteRadios[i].IsChecked == true) AppSettings.DefaultDeleteStrategy = (DeleteStrategy)_deleteRadios[i].Tag;
            }
            AppSettings.BackupDirectory = _services.Backup.Root;
            for (int i = 0; i < _updateSourceRadios.Count; i++)
            {
                if (_updateSourceRadios[i].IsChecked == true)
                {
                    AppSettings.UpdateSource = Convert.ToString(_updateSourceRadios[i].Tag);
                }
            }
            AppSettings.AutoCheckUpdates = _autoCheckUpdates.IsChecked == true;
        }

        private void SetUpdateControls(bool enabled)
        {
            if (_checkUpdateButton != null) _checkUpdateButton.IsEnabled = enabled;
        }

        private void OnOpenReleaseNotesClick(object sender, RoutedEventArgs e)
        {
            ReleaseNotesUi.ShowHistory(Window.GetWindow(this));
        }

        private async void OnCheckUpdateClick(object sender, RoutedEventArgs e)
        {
            if (_updateBusy) return;
            _updateBusy = true;
            SetUpdateControls(false);
            Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "MutedBrush");
            _updateStatus.Text = "正在同时检查 GitHub 和夸克网盘更新…";
            try
            {
                UpdateCheckSummary summary = await Task.Run(() => UpdateUi.CheckAll());
                UpdateCheckResult selected = summary.Selected;
                if (selected != null && selected.Package != null && selected.Package.IsNewer)
                {
                    UpdatePackageInfo info = selected.Package;
                    Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "GreenBrush");
                    _updateStatus.Text = "发现新版本 v" + info.VersionText + "（来自" + UpdateSourceDisplayName(selected)
                        + "），正在打开更新窗口…";
                    UpdateWindow window = new UpdateWindow(Window.GetWindow(this), selected);
                    window.ShowDialog();
                    Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "MutedBrush");
                    _updateStatus.Text = "更新窗口已关闭。";
                    return;
                }
                string details = DescribeUpdateChecks(summary);
                if (!summary.AnySucceeded)
                {
                    Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "RedBrush");
                    _updateStatus.Text = "检查更新失败：" + details;
                    AppDialogs.Error(Window.GetWindow(this), "检查更新失败",
                        string.IsNullOrEmpty(details) ? "没有可用的更新源。" : details);
                    return;
                }
                Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty,
                    summary.Errors.Count > 0 ? "YellowBrush" : "GreenBrush");
                _updateStatus.Text = "当前已是最新版本（" + AppInfo.VersionLabel + "）。" + details;
            }
            catch (Exception ex)
            {
                Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "RedBrush");
                _updateStatus.Text = "检查更新失败：" + ex.Message;
                AppDialogs.Error(Window.GetWindow(this), "检查更新或更新失败", ex.Message);
            }
            finally
            {
                _updateBusy = false;
                SetUpdateControls(true);
            }
        }

        private static string UpdateSourceDisplayName(UpdateCheckResult result)
        {
            if (result == null) return "更新源";
            if (result.Source != null && !string.IsNullOrEmpty(result.Source.Name)) return result.Source.Name;
            if (result.Package != null && !string.IsNullOrEmpty(result.Package.SourceName)) return result.Package.SourceName;
            if (result.Package != null && !string.IsNullOrEmpty(result.Package.SourceType)) return result.Package.SourceType;
            return "更新源";
        }

        private static string DescribeUpdateChecks(UpdateCheckSummary summary)
        {
            List<string> parts = new List<string>();
            if (summary != null)
            {
                if (summary.Results != null)
                {
                    for (int i = 0; i < summary.Results.Count; i++)
                    {
                        UpdateCheckResult result = summary.Results[i];
                        if (result == null || result.Package == null) continue;
                        string version = string.IsNullOrEmpty(result.Package.VersionText)
                            ? "未知版本"
                            : "v" + result.Package.VersionText;
                        parts.Add(UpdateSourceDisplayName(result) + "：" + version);
                    }
                }
                if (summary.Errors != null) parts.AddRange(summary.Errors);
            }
            return parts.Count == 0 ? "没有可用的更新源。" : " " + string.Join("；", parts.ToArray());
        }

        private void CopyUpdateLink(string url, string sourceName)
        {
            try
            {
                Clipboard.SetText(url ?? string.Empty);
                Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "GreenBrush");
                _updateStatus.Text = (sourceName ?? "更新") + "链接已复制，可以粘贴到浏览器或夸克网盘。";
            }
            catch (Exception ex)
            {
                Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "RedBrush");
                _updateStatus.Text = "复制更新链接失败：" + ex.Message;
            }
        }

        private void OpenUpdateLink(string url, string sourceName)
        {
            bool usedClient;
            string clientName;
            string error;
            if (!QuarkClientService.OpenUpdateLink(url, out usedClient, out clientName, out error))
            {
                Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "RedBrush");
                _updateStatus.Text = "打开" + (sourceName ?? "更新") + "链接失败：" + (error ?? "未找到可用的浏览器或夸克客户端。");
            }
            else if (usedClient)
            {
                Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "MutedBrush");
                _updateStatus.Text = "已在" + (clientName ?? "夸克") + "中打开" + (sourceName ?? "更新") + "链接。";
            }
            else
            {
                Ui.UseResource(_updateStatus, TextBlock.ForegroundProperty, "MutedBrush");
                _updateStatus.Text = "已在默认浏览器中打开" + (sourceName ?? "更新") + "链接。";
            }
        }

        public bool SaveSettingsOnLeave()
        {
            if (_restartRequested) return true;
            int retentionDays;
            if (!int.TryParse(_retentionBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out retentionDays)
                || retentionDays < 1 || retentionDays > 3650)
            {
                AppDialogs.Error(Window.GetWindow(this), "无法保存设置",
                    "备份保留天数必须是 1 到 3650 之间的整数。请修改后再离开设置页面。");
                _retentionBox.Focus();
                _retentionBox.SelectAll();
                return false;
            }
            AppSettings.BackupRetentionDays = retentionDays;
            ReadControlsToSettings();
            string error;
            SettingsSaveErrorKind kind;
            if (!AppSettings.Save(out error, out kind))
            {
                if (HandleSettingsSaveFailure(error, kind == SettingsSaveErrorKind.AccessDenied))
                {
                    // 已恢复为上次保存的设置，允许继续离开设置页或关闭窗口。
                    return true;
                }
                return false;
            }
            OnSettingsSaved();
            string purgeError;
            _services.Backup.PurgeExpired(AppSettings.BackupRetentionDays, out purgeError);
            if (!string.IsNullOrEmpty(purgeError))
            {
                AppDialogs.Error(Window.GetWindow(this), "设置已保存，但清理过期备份失败", purgeError);
            }
            return true;
        }

        /// <summary>
        /// 在已经启动管理员实例之后调用：尽力保存仍然有效的设置，并阻止关窗流程再次弹出保存失败对话框。
        /// </summary>
        public void PrepareForElevatedRestart()
        {
            if (_restartRequested) return;
            int retentionDays;
            if (int.TryParse(_retentionBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out retentionDays)
                && retentionDays >= 1 && retentionDays <= 3650)
            {
                AppSettings.BackupRetentionDays = retentionDays;
                ReadControlsToSettings();
                string error;
                SettingsSaveErrorKind kind;
                if (AppSettings.Save(out error, out kind))
                {
                    OnSettingsSaved();
                }
            }
            _restartRequested = true;
        }

        private void OnResetClick(object sender, RoutedEventArgs e)
        {
            if (!AppDialogs.Confirm(Window.GetWindow(this), "恢复默认设置",
                "将恢复所有设置为默认值，并切换回默认主题与默认备份目录。\n\n此操作不能撤销。", "恢复默认"))
            {
                return;
            }
            string oldBackup = _services.Backup.Root;
            string oldBackgroundImage = AppSettings.ThemeBackgroundImage;
            string defaultBackup = BackupService.GetDefaultRoot();
            string compareOld = (oldBackup ?? string.Empty).TrimEnd('\\');
            string compareNew = (defaultBackup ?? string.Empty).TrimEnd('\\');
            if (!string.Equals(compareOld, compareNew, StringComparison.OrdinalIgnoreCase))
            {
                string migrateError;
                string normalized;
                if (!_services.Backup.ChangeRoot(defaultBackup, out migrateError, out normalized))
                {
                    AppDialogs.Error(Window.GetWindow(this), "无法恢复默认备份目录", migrateError ?? "迁移备份目录失败。");
                    return;
                }
                defaultBackup = normalized;
            }
            ScheduleBackgroundImageDelete(oldBackgroundImage);
            AppSettings.ThemeBackgroundImage = string.Empty;
            AppSettings.ResetDefaults();
            AppSettings.BackupDirectory = defaultBackup;
            string saveError;
            SettingsSaveErrorKind kind;
            if (!AppSettings.Save(out saveError, out kind))
            {
                LoadControlsFromSettings();
                ThemeManager.Apply();
                if (HandleSettingsSaveFailure(saveError, kind == SettingsSaveErrorKind.AccessDenied))
                {
                    return;
                }
                return;
            }
            OnSettingsSaved();
            LoadControlsFromSettings();
            ThemeManager.Apply();
            AppDialogs.Info(Window.GetWindow(this), "恢复默认设置", "已恢复默认设置并保存。");
        }

        private void OnChangeBackupClick(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择磁盘清理器备份目录（将自动迁移旧备份）";
                dialog.ShowNewFolderButton = true;
                if (System.IO.Directory.Exists(AppSettings.BackupDirectory)) dialog.SelectedPath = AppSettings.BackupDirectory;
                else dialog.SelectedPath = BackupService.GetDefaultRoot();
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                string error;
                string normalized;
                if (!_services.Backup.ChangeRoot(dialog.SelectedPath, out error, out normalized))
                {
                    AppDialogs.Error(Window.GetWindow(this), "无法更改备份目录", error ?? "备份目录不可用或迁移失败。");
                    return;
                }
                AppSettings.BackupDirectory = normalized;
                _backupPathText.Text = normalized;
                string saveError;
                SettingsSaveErrorKind kind;
                if (!AppSettings.Save(out saveError, out kind))
                {
                    HandleSettingsSaveFailure(saveError, kind == SettingsSaveErrorKind.AccessDenied);
                    return;
                }
                OnSettingsSaved();
                AppDialogs.Info(Window.GetWindow(this), "备份目录已更改", "备份目录已更改并完成旧备份迁移。");
            }
        }

        private void OnOpenBackupClick(object sender, RoutedEventArgs e)
        {
            string error;
            if (!_services.Backup.EnsureRoot(out error))
            {
                AppDialogs.Error(Window.GetWindow(this), "无法打开备份目录", error ?? "无法创建备份目录。");
                return;
            }
            if (!ShellService.OpenLocation(_services.Backup.Root, out error))
            {
                AppDialogs.Error(Window.GetWindow(this), "无法打开备份目录", error ?? "资源管理器启动失败。");
            }
        }

        private void OnResetBackupClick(object sender, RoutedEventArgs e)
        {
            string defaultBackup = BackupService.GetDefaultRoot();
            string current = _services.Backup.Root;
            string compareOld = (current ?? string.Empty).TrimEnd('\\');
            string compareNew = (defaultBackup ?? string.Empty).TrimEnd('\\');
            if (string.Equals(compareOld, compareNew, StringComparison.OrdinalIgnoreCase))
            {
                AppDialogs.Info(Window.GetWindow(this), "恢复默认备份位置", "当前已经使用默认备份位置：\n\n" + defaultBackup);
                return;
            }
            if (!AppDialogs.Confirm(Window.GetWindow(this), "恢复默认备份位置",
                "将把备份目录恢复为默认位置（软件安装目录下的 Backup 文件夹），并把当前备份目录中的全部备份迁移到该位置。\n\n默认位置：" + defaultBackup + "\n\n是否继续？", "恢复默认位置"))
            {
                return;
            }
            string error;
            string normalized;
            if (!_services.Backup.ChangeRoot(defaultBackup, out error, out normalized))
            {
                AppDialogs.Error(Window.GetWindow(this), "无法恢复默认备份位置", error ?? "迁移备份目录失败。");
                return;
            }
            AppSettings.BackupDirectory = normalized;
            _backupPathText.Text = normalized;
            string saveError;
            SettingsSaveErrorKind kind;
            if (!AppSettings.Save(out saveError, out kind))
            {
                HandleSettingsSaveFailure(saveError, kind == SettingsSaveErrorKind.AccessDenied);
                return;
            }
            OnSettingsSaved();
            AppDialogs.Info(Window.GetWindow(this), "已恢复默认备份位置", "已恢复默认备份位置并完成旧备份迁移：\n\n" + normalized);
        }

        private void OnPurgeBackupClick(object sender, RoutedEventArgs e)
        {
            string error;
            int purged = _services.Backup.PurgeExpired(AppSettings.BackupRetentionDays, out error);
            if (!string.IsNullOrEmpty(error))
            {
                AppDialogs.Error(Window.GetWindow(this), "清理过期备份失败", error);
                return;
            }
            AppDialogs.Info(Window.GetWindow(this), "清理过期备份", purged > 0
                ? "已清理 " + purged + " 个超过 " + AppSettings.BackupRetentionDays + " 天的备份批次。"
                : "没有需要清理的过期备份批次。");
        }

        private void OnElevateClick(object sender, RoutedEventArgs e)
        {
            if (!AppDialogs.Confirm(Window.GetWindow(this), "以管理员身份重启",
                "将以管理员身份重新启动磁盘清理器，当前窗口会关闭。\n\n管理员权限可以让系统缓存、ProgramData 和其他用户目录中的内容正常读取和清理；程序仍会执行同样的安全校验。",
                "重启并提权"))
            {
                return;
            }
            string error;
            if (AdminUtil.RestartElevated(out error))
            {
                PrepareForElevatedRestart();
                Application.Current.Shutdown();
                return;
            }
            AppDialogs.Error(Window.GetWindow(this), "提权失败", error ?? "无法启动管理员实例。");
        }
    }
}

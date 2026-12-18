using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    /// <summary>
    /// 备份与恢复：列出清理时生成的备份文件，可勾选后一键恢复到原路径。
    /// 文件按“批次 + 原文件夹”分组；展开 / 折叠、全选目录、反选和分批显示规则与清理明细窗口保持一致。
    /// </summary>
    public class BackupPage : UserControl, INavPage
    {
        private const int FolderMoreBatch = 15;
        private const int MoreFileBudget = 500;
        private readonly AppServices _services;
        private readonly List<BackupFolderRow> _folders = new List<BackupFolderRow>();
        private readonly List<BackupFileRow> _allFiles = new List<BackupFileRow>();
        private readonly List<object> _rows = new List<object>();
        private readonly HashSet<string> _expandedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Button> _actionButtons = new List<Button>();
        private readonly ListBox _list;
        private readonly TextBlock _subtitle;
        private readonly TextBlock _selectionText;
        private readonly TextBlock _emptyText;
        private readonly Button _restoreButton;
        private Button _showAllFoldersButton;
        private Button _expandToggleButton;
        private Button _collapseMoreButton;
        private int _visibleFolderLimit = 10;
        private bool _busy;
        private bool _refreshing;
        private readonly List<RadioButton> _deleteRadios = new List<RadioButton>();
        private TextBlock _backupPathText;
        private TextBox _retentionBox;
        private TextBlock _backupSettingsStatus;
        private Border _backupSettingsOverlay;
        private bool _backupSettingsLoading;

        public BackupPage(AppServices services)
        {
            if (services == null) throw new ArgumentNullException("services");
            _services = services;

            Grid outer = new Grid();
            outer.Margin = new Thickness(24, 20, 24, 20);
            outer.RowDefinitions.Add(Ui.Row(GridLength.Auto));
            outer.RowDefinitions.Add(Ui.Row(GridLength.Auto));
            outer.RowDefinitions.Add(Ui.Row(GridLength.Auto));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Star)));
            outer.RowDefinitions.Add(Ui.Row(GridLength.Auto));
            outer.RowDefinitions.Add(Ui.Row(GridLength.Auto));
            outer.RowDefinitions.Add(Ui.Row(GridLength.Auto));

            Grid headerRow = new Grid();
            headerRow.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            headerRow.ColumnDefinitions.Add(Ui.Column(GridLength.Auto));
            StackPanel header = Ui.PageHeader("备份与恢复", "清理时选择了“备份后删除”的文件都会保存在这里。勾选要找回的文件，点击“一键恢复”就能放回原路径。");
            Grid.SetColumn(header, 0);
            headerRow.Children.Add(header);
            Button backupSettings = Ui.Button("备份设置", "SecondaryButton", OnToggleBackupSettingsClick);
            backupSettings.VerticalAlignment = VerticalAlignment.Top;
            backupSettings.Margin = new Thickness(16, 2, 0, 0);
            backupSettings.ToolTip = "展开或收起：默认删除方式、备份目录、备份保留天数";
            AutomationProperties.SetAutomationId(backupSettings, "BackupSettingsToggleButton");
            Grid.SetColumn(backupSettings, 1);
            headerRow.Children.Add(backupSettings);
            Grid.SetRow(headerRow, 0);
            outer.Children.Add(headerRow);

            _subtitle = Ui.Text("", 12.5, "MutedBrush", false);
            _subtitle.TextWrapping = TextWrapping.Wrap;
            _subtitle.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(_subtitle, 1);
            outer.Children.Add(_subtitle);

            Grid selectionBar = new Grid();
            selectionBar.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            selectionBar.ColumnDefinitions.Add(Ui.Column(GridLength.Auto));
            selectionBar.Margin = new Thickness(0, 0, 0, 8);
            StackPanel selectionButtons = new StackPanel();
            selectionButtons.Orientation = Orientation.Horizontal;
            _expandToggleButton = Ui.Link("展开全部", OnExpandToggleClick);
            _expandToggleButton.ToolTip = "展开全部 / 折叠全部（点击循环切换）";
            _collapseMoreButton = Ui.Link("折叠全部", OnCollapseAllClick);
            _collapseMoreButton.ToolTip = "折叠全部目录";
            _collapseMoreButton.Margin = new Thickness(14, 0, 0, 0);
            _collapseMoreButton.Visibility = Visibility.Collapsed;
            Button invert = Ui.Link("反选", OnInvertClick);
            Button clear = Ui.Link("清空选择", OnClearClick);
            invert.Margin = new Thickness(14, 0, 0, 0);
            clear.Margin = new Thickness(14, 0, 0, 0);
            selectionButtons.Children.Add(_expandToggleButton);
            selectionButtons.Children.Add(_collapseMoreButton);
            selectionButtons.Children.Add(invert);
            selectionButtons.Children.Add(clear);
            _actionButtons.Add(_expandToggleButton);
            _actionButtons.Add(_collapseMoreButton);
            _actionButtons.Add(invert);
            _actionButtons.Add(clear);
            Grid.SetColumn(selectionButtons, 0);
            selectionBar.Children.Add(selectionButtons);
            _selectionText = Ui.Text("", 12.5, "TextBrush", true);
            _selectionText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_selectionText, 1);
            selectionBar.Children.Add(_selectionText);
            Grid.SetRow(selectionBar, 2);
            outer.Children.Add(selectionBar);

            Border listCard = new Border();
            Style cardStyle = Ui.Style("CardBorder");
            if (cardStyle != null) listCard.Style = cardStyle;
            listCard.Padding = new Thickness(4);
            Grid listHost = new Grid();
            _list = new ListBox();
            Style listStyle = Ui.Style("AppListBox");
            if (listStyle != null) _list.Style = listStyle;
            Style listItemStyle = Ui.Style("AppListItem");
            if (listItemStyle != null) _list.ItemContainerStyle = listItemStyle;
            _list.BorderThickness = new Thickness(0);
            _list.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
            BackupRowTemplateSelector selector = new BackupRowTemplateSelector();
            selector.FileTemplate = BuildFileTemplate();
            selector.FolderTemplate = BuildFolderTemplate();
            selector.MoreTemplate = BuildMoreTemplate();
            _list.ItemTemplateSelector = selector;
            listHost.Children.Add(_list);
            _emptyText = Ui.Text("还没有备份文件。\n使用“备份后删除”清理文件后，备份会出现在这里，可随时勾选恢复。", 13, "MutedBrush", false);
            _emptyText.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyText.VerticalAlignment = VerticalAlignment.Center;
            _emptyText.TextAlignment = TextAlignment.Center;
            _emptyText.LineHeight = 22;
            _emptyText.Visibility = Visibility.Collapsed;
            listHost.Children.Add(_emptyText);
            listCard.Child = listHost;
            Grid.SetRow(listCard, 3);
            outer.Children.Add(listCard);
            _backupSettingsOverlay = BuildBackupSettingsOverlay();
            Grid.SetRow(_backupSettingsOverlay, 3);
            outer.Children.Add(_backupSettingsOverlay);

            TextBlock hint = Ui.Text(
                "文件按备份批次和原文件夹归类，点击文件夹行可以展开或收起；勾选文件夹右侧的 □ 可以选择该目录下的全部文件。\n" +
                "恢复会把文件复制回原路径（覆盖同名文件），再从备份中移除该文件；只有因恢复而变空的备份文件夹才会被自动删除，同目录里还有其他备份文件时不动。\n" +
                "备份目录：" + _services.Backup.Root,
                11.5, "MutedBrush", false);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.LineHeight = 18;
            hint.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(hint, 4);
            outer.Children.Add(hint);

            _showAllFoldersButton = Ui.Link("显示全部目录", OnShowAllFoldersClick);
            _showAllFoldersButton.HorizontalAlignment = HorizontalAlignment.Left;
            _showAllFoldersButton.Margin = new Thickness(0, 4, 0, 0);
            _showAllFoldersButton.Visibility = Visibility.Collapsed;
            Grid.SetRow(_showAllFoldersButton, 5);
            outer.Children.Add(_showAllFoldersButton);

            Grid footer = new Grid();
            footer.Margin = new Thickness(0, 10, 0, 0);
            footer.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            footer.ColumnDefinitions.Add(Ui.Column(GridLength.Auto));
            StackPanel footerLinks = new StackPanel();
            footerLinks.Orientation = Orientation.Horizontal;
            Button openBackup = Ui.Link("打开备份目录", OnOpenBackupClick);
            openBackup.VerticalAlignment = VerticalAlignment.Center;
            Button refresh = Ui.Link("刷新列表", OnRefreshClick);
            refresh.Margin = new Thickness(16, 0, 0, 0);
            footerLinks.Children.Add(openBackup);
            footerLinks.Children.Add(refresh);
            _actionButtons.Add(openBackup);
            _actionButtons.Add(refresh);
            Grid.SetColumn(footerLinks, 0);
            footer.Children.Add(footerLinks);
            _restoreButton = Ui.Button("一键恢复", "PrimaryButton", OnRestoreSelectedClick);
            _restoreButton.MinWidth = 120;
            _restoreButton.ToolTip = "把勾选的备份文件恢复到原路径，并从备份中移除";
            Grid.SetColumn(_restoreButton, 1);
            footer.Children.Add(_restoreButton);
            Grid.SetRow(footer, 6);
            outer.Children.Add(footer);

            Content = outer;
            LoadBackupSettingsFromSettings();
            RefreshList();
        }

        public void OnNavigatedTo()
        {
            LoadBackupSettingsFromSettings();
            if (!_busy) RefreshList();
        }

        private DataTemplate BuildFileTemplate()
        {
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(DockPanel));
            row.SetValue(FrameworkElement.MarginProperty, new Thickness(26, 6, 6, 6));
            row.SetValue(DockPanel.LastChildFillProperty, true);

            FrameworkElementFactory date = new FrameworkElementFactory(typeof(TextBlock));
            date.SetBinding(TextBlock.TextProperty, new Binding("BackedUpText"));
            date.SetValue(TextBlock.FontSizeProperty, 11.5);
            date.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyMutedTextForeground));
            date.SetValue(FrameworkElement.WidthProperty, 110.0);
            date.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
            date.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            date.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            date.SetValue(DockPanel.DockProperty, Dock.Right);
            row.AppendChild(date);

            FrameworkElementFactory size = new FrameworkElementFactory(typeof(TextBlock));
            size.SetBinding(TextBlock.TextProperty, new Binding("SizeText"));
            size.SetValue(TextBlock.FontSizeProperty, 12.0);
            size.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyTextForeground));
            size.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            size.SetValue(FrameworkElement.WidthProperty, 82.0);
            size.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
            size.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            size.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            size.SetValue(DockPanel.DockProperty, Dock.Right);
            row.AppendChild(size);

            FrameworkElementFactory icon = new FrameworkElementFactory(typeof(Image));
            icon.SetValue(FrameworkElement.WidthProperty, 18.0);
            icon.SetValue(FrameworkElement.HeightProperty, 18.0);
            icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 1, 6, 0));
            icon.SetBinding(Image.SourceProperty, new Binding("OriginalPath") { Converter = new FileIconConverter() });
            icon.SetValue(DockPanel.DockProperty, Dock.Left);
            row.AppendChild(icon);

            FrameworkElementFactory check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding("IsSelected") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
            check.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 1, 8, 0));
            check.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnFileCheckChanged));
            check.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnFileCheckChanged));
            check.SetValue(DockPanel.DockProperty, Dock.Left);
            row.AppendChild(check);

            FrameworkElementFactory textPanel = new FrameworkElementFactory(typeof(StackPanel));
            textPanel.SetValue(StackPanel.OrientationProperty, Orientation.Vertical);
            textPanel.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetBinding(TextBlock.TextProperty, new Binding("Name"));
            name.SetBinding(FrameworkElement.ToolTipProperty, new Binding("OriginalPath"));
            name.SetValue(TextBlock.FontSizeProperty, 12.5);
            name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            name.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyTextForeground));
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            textPanel.AppendChild(name);

            FrameworkElementFactory path = new FrameworkElementFactory(typeof(TextBlock));
            path.SetBinding(TextBlock.TextProperty, new Binding("OriginalPath"));
            path.SetBinding(FrameworkElement.ToolTipProperty, new Binding("OriginalPath"));
            path.SetValue(TextBlock.FontSizeProperty, 11.0);
            path.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyMutedTextForeground));
            path.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            path.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 0));
            textPanel.AppendChild(path);

            row.AppendChild(textPanel);
            DataTemplate template = new DataTemplate();
            template.VisualTree = row;
            return template;
        }

        private DataTemplate BuildFolderTemplate()
        {
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(DockPanel));
            row.SetValue(FrameworkElement.MarginProperty, new Thickness(2));
            row.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            row.SetValue(DockPanel.LastChildFillProperty, true);
            row.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler(OnFolderHeaderClick));

            FrameworkElementFactory check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding("IsChecked") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 4, 0));
            check.SetValue(FrameworkElement.ToolTipProperty, "一键勾选 / 取消该文件夹内的全部文件");
            check.SetValue(DockPanel.DockProperty, Dock.Right);
            check.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnFolderCheckClick));
            row.AppendChild(check);

            FrameworkElementFactory glyph = new FrameworkElementFactory(typeof(TextBlock));
            glyph.SetBinding(TextBlock.TextProperty, new Binding("ToggleGlyph"));
            glyph.SetValue(TextBlock.FontSizeProperty, 13.0);
            glyph.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
            glyph.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            glyph.SetValue(FrameworkElement.WidthProperty, 14.0);
            glyph.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 6, 0));
            glyph.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyMutedTextForeground));
            glyph.SetValue(DockPanel.DockProperty, Dock.Left);
            row.AppendChild(glyph);

            FrameworkElementFactory textPanel = new FrameworkElementFactory(typeof(StackPanel));
            textPanel.SetValue(StackPanel.OrientationProperty, Orientation.Vertical);
            textPanel.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory path = new FrameworkElementFactory(typeof(TextBlock));
            path.SetBinding(TextBlock.TextProperty, new Binding("DirectoryPath"));
            path.SetBinding(FrameworkElement.ToolTipProperty, new Binding("DirectoryPath"));
            path.SetValue(TextBlock.FontSizeProperty, 12.5);
            path.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            path.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            path.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyTextForeground));
            textPanel.AppendChild(path);

            FrameworkElementFactory summary = new FrameworkElementFactory(typeof(TextBlock));
            summary.SetBinding(TextBlock.TextProperty, new Binding("SummaryText"));
            summary.SetValue(TextBlock.FontSizeProperty, 11.0);
            summary.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            summary.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyMutedTextForeground));
            summary.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 0));
            textPanel.AppendChild(summary);

            row.AppendChild(textPanel);
            DataTemplate template = new DataTemplate();
            template.VisualTree = row;
            return template;
        }

        private DataTemplate BuildMoreTemplate()
        {
            FrameworkElementFactory button = new FrameworkElementFactory(typeof(Button));
            button.SetValue(FrameworkElement.StyleProperty, Ui.Style("LinkButton"));
            button.SetBinding(ContentControl.ContentProperty, new Binding("Text"));
            button.SetValue(FrameworkElement.MarginProperty, new Thickness(30, 2, 0, 4));
            button.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            button.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnMoreFilesClick));
            DataTemplate template = new DataTemplate();
            template.VisualTree = button;
            return template;
        }

        private static void ApplyTextForeground(object sender, RoutedEventArgs e)
        {
            TextBlock text = sender as TextBlock;
            if (text != null) text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        }

        private static void ApplyMutedTextForeground(object sender, RoutedEventArgs e)
        {
            TextBlock text = sender as TextBlock;
            if (text != null) text.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        }

        private void RefreshList()
        {
            _refreshing = true;
            try
            {
                _folders.Clear();
                _allFiles.Clear();
                List<BackupEntry> entries;
                try { entries = _services.Backup.ListBackupEntries(); }
                catch { entries = new List<BackupEntry>(); }
                Dictionary<string, BackupFolderRow> map = new Dictionary<string, BackupFolderRow>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < entries.Count; i++)
                {
                    BackupEntry entry = entries[i];
                    string directory = GetDirectoryPath(entry.OriginalPath);
                    string key = (entry.BatchDirectory ?? string.Empty) + "\u0001" + directory;
                    BackupFolderRow folder;
                    if (!map.TryGetValue(key, out folder))
                    {
                        folder = new BackupFolderRow();
                        folder.Key = key;
                        folder.DirectoryPath = directory;
                        folder.BatchName = entry.BatchName;
                        folder.Operation = entry.Operation;
                        folder.Files = new List<BackupFileRow>();
                        folder.IsExpanded = _expandedDirectories.Contains(key);
                        map[key] = folder;
                        _folders.Add(folder);
                    }
                    BackupFileRow file = new BackupFileRow();
                    file.Entry = entry;
                    file.IsSelected = false;
                    folder.Files.Add(file);
                    _allFiles.Add(file);
                }
                long totalBytes = 0;
                for (int i = 0; i < _folders.Count; i++)
                {
                    BackupFolderRow folder = _folders[i];
                    long bytes = 0;
                    for (int f = 0; f < folder.Files.Count; f++) bytes += folder.Files[f].Entry.Size;
                    totalBytes += bytes;
                    folder.SummaryText = "批次 " + folder.BatchName + " · 操作：" + folder.Operation + " · 共 " + folder.Files.Count + " 个文件 · " + SizeUtil.Format(bytes);
                    folder.IsChecked = ComputeChecked(folder.Files);
                }
                RebuildRows();
                UpdateExpandToggleText();
                int visibleFolders = Math.Min(_visibleFolderLimit, _folders.Count);
                bool moreFolders = visibleFolders < _folders.Count;
                _showAllFoldersButton.Visibility = moreFolders ? Visibility.Visible : Visibility.Collapsed;
                if (moreFolders)
                {
                    if (UseMoreMode())
                    {
                        _showAllFoldersButton.Content = "查看更多目录（还有 " + (_folders.Count - visibleFolders) + " 个）";
                        _showAllFoldersButton.ToolTip = "初始显示前 10 个目录；第一次点“查看更多目录”显示到前 15 个，之后每次再多显示 15 个；本次新显示目录合计文件数不能超过 500 个。";
                    }
                    else
                    {
                        _showAllFoldersButton.Content = "显示全部目录（还有 " + (_folders.Count - visibleFolders) + " 个）";
                        _showAllFoldersButton.ToolTip = "显示全部目录";
                    }
                }
                bool empty = _allFiles.Count == 0;
                _list.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                _emptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                _subtitle.Text = empty
                    ? "备份目录中还没有可恢复的文件。"
                    : "共 " + _allFiles.Count + " 个备份文件，合计 " + SizeUtil.Format(totalBytes) + "，分属 " + _folders.Count + " 个目录。";
            }
            finally
            {
                _refreshing = false;
            }
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private static string GetDirectoryPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "(未知目录)";
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) return directory;
            }
            catch
            {
            }
            return path;
        }

        private static bool? ComputeChecked(List<BackupFileRow> files)
        {
            if (files == null || files.Count == 0) return false;
            int selected = 0;
            for (int i = 0; i < files.Count; i++)
            {
                if (files[i].IsSelected) selected++;
            }
            if (selected == 0) return false;
            if (selected == files.Count) return true;
            return null;
        }

        private void RebuildRows()
        {
            _rows.Clear();
            int folderLimit = Math.Min(_visibleFolderLimit, _folders.Count);
            for (int i = 0; i < folderLimit; i++)
            {
                BackupFolderRow folder = _folders[i];
                _rows.Add(folder);
                if (!folder.IsExpanded) continue;
                int fileLimit = folder.ShowAllFiles ? folder.Files.Count : Math.Min(20, folder.Files.Count);
                for (int f = 0; f < fileLimit; f++) _rows.Add(folder.Files[f]);
                if (fileLimit < folder.Files.Count)
                {
                    BackupMoreRow more = new BackupMoreRow();
                    more.Folder = folder;
                    more.Text = "显示全部（还有 " + (folder.Files.Count - fileLimit) + " 个文件）";
                    _rows.Add(more);
                }
            }
            _list.ItemsSource = null;
            _list.ItemsSource = _rows;
        }

        private void OnShowAllFoldersClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            if (UseMoreMode())
            {
                ShowMoreFolders();
                return;
            }
            _visibleFolderLimit = _folders.Count;
            RefreshList();
        }

        private void ShowMoreFolders()
        {
            int current = Math.Min(_visibleFolderLimit, _folders.Count);
            if (current >= _folders.Count) return;
            int target = current < FolderMoreBatch ? FolderMoreBatch : current + FolderMoreBatch;
            if (target > _folders.Count) target = _folders.Count;
            int limit = current;
            int addedFiles = 0;
            for (int i = current; i < target; i++)
            {
                int count = _folders[i].Files.Count;
                if (addedFiles + count > MoreFileBudget) break;
                addedFiles += count;
                limit = i + 1;
            }
            if (limit == current)
            {
                AppDialogs.Info(Window.GetWindow(this), "查看更多目录",
                    "下一个目录包含 " + _folders[current].Files.Count +
                    " 个文件，超过“查看更多”单次最多 500 个文件的限制，因此不会自动显示。\n\n" +
                    "可以先点上方“展开更多”查看已显示的目录；该目录留到文件数较少时再显示。");
                return;
            }
            _visibleFolderLimit = limit;
            RefreshList();
        }

        private void OnMoreFilesClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            Button button = sender as Button;
            BackupMoreRow more = button == null ? null : button.DataContext as BackupMoreRow;
            if (more == null || more.Folder == null) return;
            more.Folder.ShowAllFiles = true;
            RebuildRows();
        }

        private void SyncFolderChecks()
        {
            for (int i = 0; i < _folders.Count; i++)
            {
                BackupFolderRow folder = _folders[i];
                bool? state = ComputeChecked(folder.Files);
                if (folder.IsChecked != state) folder.IsChecked = state;
            }
        }

        private int SelectedCount()
        {
            int count = 0;
            for (int i = 0; i < _allFiles.Count; i++)
            {
                if (_allFiles[i].IsSelected) count++;
            }
            return count;
        }

        private void UpdateSelectionSummary()
        {
            int count = 0;
            long bytes = 0;
            for (int i = 0; i < _allFiles.Count; i++)
            {
                if (_allFiles[i].IsSelected)
                {
                    count++;
                    bytes += _allFiles[i].Entry.Size;
                }
            }
            _selectionText.Text = "已选 " + count + " / " + _allFiles.Count + " 个 · " + SizeUtil.Format(bytes);
            if (_restoreButton != null) _restoreButton.IsEnabled = !_busy && count > 0;
        }

        private void UpdateButtons()
        {
            for (int i = 0; i < _actionButtons.Count; i++) _actionButtons[i].IsEnabled = !_busy;
            _restoreButton.IsEnabled = !_busy && SelectedCount() > 0;
            _list.IsEnabled = !_busy;
        }

        private void OnFileCheckChanged(object sender, RoutedEventArgs e)
        {
            if (_refreshing) return;
            UpdateSelectionSummary();
            UpdateButtons();
            SyncFolderChecks();
        }

        private void SetAllExpanded(bool expanded)
        {
            for (int i = 0; i < _folders.Count; i++)
            {
                _folders[i].IsExpanded = expanded;
                if (expanded) _expandedDirectories.Add(_folders[i].Key);
                else _expandedDirectories.Remove(_folders[i].Key);
            }
            RebuildRows();
            UpdateExpandToggleText();
        }

        private bool AllFoldersExpanded()
        {
            if (_folders.Count == 0) return false;
            for (int i = 0; i < _folders.Count; i++)
            {
                if (!_folders[i].IsExpanded) return false;
            }
            return true;
        }

        private bool UseMoreMode()
        {
            return _allFiles.Count > 500;
        }

        private int NextBudget()
        {
            int used = 0;
            for (int i = 0; i < _folders.Count; i++)
            {
                if (_folders[i].IsExpanded) used += _folders[i].Files.Count;
            }
            return used + 500;
        }

        private void UpdateExpandToggleText()
        {
            if (_expandToggleButton == null) return;
            if (UseMoreMode())
            {
                _expandToggleButton.Content = "展开更多";
                _expandToggleButton.ToolTip = "每次点击最多展开约 500 个文件所在的完整目录；折叠全部后重新从第一批开始";
                if (_collapseMoreButton != null) _collapseMoreButton.Visibility = Visibility.Visible;
                return;
            }
            _expandToggleButton.Content = AllFoldersExpanded() ? "折叠全部" : "展开全部";
            _expandToggleButton.ToolTip = "展开全部 / 折叠全部（点击循环切换）";
            if (_collapseMoreButton != null) _collapseMoreButton.Visibility = Visibility.Collapsed;
        }

        private void ExpandMore()
        {
            int budget = NextBudget();
            int used = 0;
            for (int i = 0; i < _folders.Count; i++)
            {
                if (_folders[i].IsExpanded) used += _folders[i].Files.Count;
            }
            int folderLimit = Math.Min(_visibleFolderLimit, _folders.Count);
            int added = 0;
            for (int i = 0; i < folderLimit && used < budget; i++)
            {
                BackupFolderRow folder = _folders[i];
                if (folder.IsExpanded) continue;
                if (used + folder.Files.Count > budget)
                {
                    if (added == 0)
                    {
                        folder.IsExpanded = true;
                        _expandedDirectories.Add(folder.Key);
                        added++;
                    }
                    break;
                }
                folder.IsExpanded = true;
                _expandedDirectories.Add(folder.Key);
                used += folder.Files.Count;
                added++;
            }
            RebuildRows();
            UpdateExpandToggleText();
        }

        private void OnExpandToggleClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            if (UseMoreMode())
            {
                ExpandMore();
                return;
            }
            SetAllExpanded(!AllFoldersExpanded());
        }

        private void OnCollapseAllClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SetAllExpanded(false);
        }

        private void OnInvertClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _refreshing = true;
            try
            {
                for (int i = 0; i < _allFiles.Count; i++) _allFiles[i].IsSelected = !_allFiles[i].IsSelected;
            }
            finally
            {
                _refreshing = false;
            }
            SyncFolderChecks();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnClearClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _refreshing = true;
            try
            {
                for (int i = 0; i < _allFiles.Count; i++) _allFiles[i].IsSelected = false;
            }
            finally
            {
                _refreshing = false;
            }
            SyncFolderChecks();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnFolderHeaderClick(object sender, MouseButtonEventArgs e)
        {
            if (_busy) return;
            if (IsWithin<CheckBox>(e.OriginalSource as DependencyObject)) return;
            if (IsWithin<Button>(e.OriginalSource as DependencyObject)) return;
            FrameworkElement element = sender as FrameworkElement;
            BackupFolderRow row = element == null ? null : element.DataContext as BackupFolderRow;
            if (row == null) return;
            row.IsExpanded = !row.IsExpanded;
            if (row.IsExpanded) _expandedDirectories.Add(row.Key);
            else _expandedDirectories.Remove(row.Key);
            RebuildRows();
            UpdateExpandToggleText();
        }

        private static bool IsWithin<T>(DependencyObject source) where T : DependencyObject
        {
            DependencyObject current = source;
            while (current != null)
            {
                if (current is T) return true;
                try { current = VisualTreeHelper.GetParent(current); }
                catch { break; }
            }
            return false;
        }

        private void OnFolderCheckClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            CheckBox box = sender as CheckBox;
            BackupFolderRow row = box == null ? null : box.DataContext as BackupFolderRow;
            if (row == null || row.Files.Count == 0) return;
            bool selectAll = ComputeChecked(row.Files) != true;
            _refreshing = true;
            try
            {
                for (int i = 0; i < row.Files.Count; i++) row.Files[i].IsSelected = selectAll;
            }
            finally
            {
                _refreshing = false;
            }
            SyncFolderChecks();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            RefreshList();
        }

        private void OnOpenBackupClick(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Directory.Exists(_services.Backup.Root))
                {
                    AppDialogs.Info(Window.GetWindow(this), "备份目录不存在", "当前还没有备份目录：" + _services.Backup.Root);
                    return;
                }
                Process.Start("explorer.exe", "\"" + _services.Backup.Root + "\"");
            }
            catch (Exception ex)
            {
                AppDialogs.Error(Window.GetWindow(this), "无法打开备份目录", ex.Message);
            }
        }

        private async void OnRestoreSelectedClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            List<BackupFileRow> selected = new List<BackupFileRow>();
            for (int i = 0; i < _allFiles.Count; i++)
            {
                if (_allFiles[i].IsSelected) selected.Add(_allFiles[i]);
            }
            if (selected.Count == 0) return;
            List<BackupEntry> entries = new List<BackupEntry>();
            for (int i = 0; i < selected.Count; i++) entries.Add(selected[i].Entry);
            entries.Sort(delegate(BackupEntry a, BackupEntry b) { return a.BackedUpAt.CompareTo(b.BackedUpAt); });

            string preview = "";
            for (int i = 0; i < selected.Count && i < 5; i++) preview += "\n· " + selected[i].Entry.OriginalPath;
            if (selected.Count > 5) preview += "\n… 以及另外 " + (selected.Count - 5) + " 个文件";
            string message = "将把选中的 " + selected.Count + " 个文件恢复到它们原来的路径：" + preview +
                "\n\n如果原路径已有同名文件，会被备份文件覆盖。恢复成功后，这些文件会从备份中移除，因恢复而变空的备份文件夹会自动清理。\n\n是否继续？";
            if (!AppDialogs.Confirm(Window.GetWindow(this), "一键恢复备份", message, "一键恢复")) return;

            _busy = true;
            UpdateButtons();
            _selectionText.Text = "正在恢复 " + entries.Count + " 个文件…";
            try
            {
                BackupRestoreResult result = await Task.Run(delegate
                {
                    return _services.Backup.RestoreBackupEntries(entries, CancellationToken.None, null);
                });
                _busy = false;
                RefreshList();
                if (result.Failed > 0)
                {
                    string detail = "";
                    for (int i = 0; i < result.Errors.Count && i < 8; i++) detail += (i == 0 ? "" : "\n") + result.Errors[i];
                    if (result.Errors.Count > 8) detail += "\n… 还有 " + (result.Errors.Count - 8) + " 条错误";
                    AppDialogs.Error(Window.GetWindow(this), "部分文件未能恢复",
                        "成功恢复 " + result.Restored + " 个文件，失败 " + result.Failed + " 个。\n\n" + detail);
                }
                else
                {
                    AppDialogs.Info(Window.GetWindow(this), "恢复完成",
                        "已把 " + result.Restored + " 个文件恢复到原路径，并从备份中移除。");
                }
            }
            catch (Exception ex)
            {
                _busy = false;
                AppDialogs.Error(Window.GetWindow(this), "恢复失败", ex.Message);
                RefreshList();
            }
            finally
            {
                _busy = false;
                UpdateSelectionSummary();
                UpdateButtons();
            }
        }

        // ==== 清理备份设置（2026-12-19 从“设置”页移入“备份与恢复”页）====
        private Border BuildBackupSettingsOverlay()
        {
            StackPanel panel = new StackPanel();
            Grid titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            titleRow.ColumnDefinitions.Add(Ui.Column(GridLength.Auto));
            FrameworkElement title = Ui.SectionHeader("清理备份设置",
                "选择删除方式：直接删除不会创建备份，删除后无法恢复；备份后删除会先复制到磁盘清理器备份文件夹，并保留原始相对路径清单。备份目录按磁盘分别存放，默认保留 30 天后自动清理过期批次。");
            Grid.SetColumn(title, 0);
            titleRow.Children.Add(title);
            Button close = Ui.Button("收起设置", "SecondaryButton", OnToggleBackupSettingsClick);
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Margin = new Thickness(16, 2, 0, 0);
            Grid.SetColumn(close, 1);
            titleRow.Children.Add(close);
            panel.Children.Add(titleRow);

            panel.Children.Add(Ui.Text("默认删除方式", 12.5, "MutedBrush", false));
            WrapPanel deleteRow = new WrapPanel();
            deleteRow.Margin = new Thickness(0, 7, 0, 12);
            AddDeleteStrategyPill(deleteRow, DeleteStrategy.Direct, "直接删除");
            AddDeleteStrategyPill(deleteRow, DeleteStrategy.Backup, "备份后删除");
            panel.Children.Add(deleteRow);

            panel.Children.Add(Ui.Text("当前备份目录", 12.5, "MutedBrush", false));
            _backupPathText = Ui.Text("", 12.5, "TextBrush", true);
            _backupPathText.Margin = new Thickness(0, 5, 0, 8);
            _backupPathText.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(_backupPathText);

            WrapPanel pathButtons = new WrapPanel();
            pathButtons.Margin = new Thickness(0, 0, 0, 8);
            Button changeBackup = Ui.Button("更改备份目录", "SecondaryButton", OnChangeBackupClick);
            changeBackup.Margin = new Thickness(0, 0, 8, 8);
            pathButtons.Children.Add(changeBackup);
            Button resetBackup = Ui.Button("恢复默认备份位置", "SecondaryButton", OnResetBackupClick);
            resetBackup.Margin = new Thickness(0, 0, 8, 8);
            resetBackup.ToolTip = "恢复为软件安装目录下的 Backup 文件夹，并把现有备份迁移过去";
            pathButtons.Children.Add(resetBackup);
            Button openBackup = Ui.Button("打开备份目录", "SecondaryButton", OnOpenBackupClick);
            openBackup.Margin = new Thickness(0, 0, 8, 8);
            pathButtons.Children.Add(openBackup);
            Button purgeBackup = Ui.Button("清理过期备份", "SecondaryButton", OnPurgeBackupClick);
            purgeBackup.Margin = new Thickness(0, 0, 8, 8);
            pathButtons.Children.Add(purgeBackup);
            panel.Children.Add(pathButtons);

            StackPanel retentionRow = new StackPanel();
            retentionRow.Orientation = Orientation.Horizontal;
            TextBlock retentionLabel = Ui.Text("备份保留天数（1–3650）", 12.5, "MutedBrush", false);
            retentionLabel.VerticalAlignment = VerticalAlignment.Center;
            retentionRow.Children.Add(retentionLabel);
            _retentionBox = new TextBox();
            _retentionBox.Width = 76;
            _retentionBox.Margin = new Thickness(10, 0, 0, 0);
            _retentionBox.VerticalContentAlignment = VerticalAlignment.Center;
            _retentionBox.LostFocus += OnRetentionBoxLostFocus;
            _retentionBox.KeyDown += OnRetentionBoxKeyDown;
            retentionRow.Children.Add(_retentionBox);
            TextBlock retentionHint = Ui.Text(" 1–3650 的整数；修改后在离开输入框或按回车时自动保存，过期批次会在程序启动和修改保留天数时清理。", 11.5, "MutedBrush", false);
            retentionHint.VerticalAlignment = VerticalAlignment.Center;
            retentionRow.Children.Add(retentionHint);
            panel.Children.Add(retentionRow);

            _backupSettingsStatus = Ui.Text("", 11.5, "MutedBrush", false);
            _backupSettingsStatus.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(_backupSettingsStatus);

            TextBlock note = Ui.Text(
                "更改备份目录时会把旧目录中的备份迁移到新目录，并删除旧目录中由本程序创建的备份文件夹和空目录；修改前请确保新目录位于本机固定磁盘上。",
                11.5, "MutedBrush", false);
            note.Margin = new Thickness(0, 10, 0, 0);
            note.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(note);

            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.Content = panel;
            scroll.Padding = new Thickness(20, 16, 20, 16);
            Border card = Ui.Card(scroll, 18);
            card.Margin = new Thickness(0);
            card.HorizontalAlignment = HorizontalAlignment.Stretch;
            card.VerticalAlignment = VerticalAlignment.Stretch;
            card.Visibility = Visibility.Collapsed;
            return card;
        }

        private void OnToggleBackupSettingsClick(object sender, RoutedEventArgs e)
        {
            if (_backupSettingsOverlay == null) return;
            bool show = _backupSettingsOverlay.Visibility != Visibility.Visible;
            if (show)
            {
                LoadBackupSettingsFromSettings();
                _backupSettingsOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                _backupSettingsOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void AddDeleteStrategyPill(WrapPanel panel, DeleteStrategy value, string label)
        {
            RadioButton radio = new RadioButton();
            Style style = Ui.Style("PillRadio");
            if (style != null) radio.Style = style;
            radio.GroupName = "backupDeleteStrategy";
            radio.Content = label;
            radio.Tag = value;
            radio.Checked += OnDeleteStrategyChecked;
            panel.Children.Add(radio);
            _deleteRadios.Add(radio);
        }

        private void OnDeleteStrategyChecked(object sender, RoutedEventArgs e)
        {
            if (_backupSettingsLoading) return;
            RadioButton radio = sender as RadioButton;
            if (radio == null) return;
            AppSettings.DefaultDeleteStrategy = (DeleteStrategy)radio.Tag;
            SaveBackupSettings("默认删除方式已保存。");
        }

        private void OnRetentionBoxLostFocus(object sender, RoutedEventArgs e)
        {
            ApplyRetentionBox();
        }

        private void OnRetentionBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            ApplyRetentionBox();
            e.Handled = true;
        }

        private void ApplyRetentionBox()
        {
            if (_backupSettingsLoading || _retentionBox == null) return;
            int days;
            if (!int.TryParse(_retentionBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out days)
                || days < 1 || days > 3650)
            {
                Ui.UseResource(_backupSettingsStatus, TextBlock.ForegroundProperty, "RedBrush");
                _backupSettingsStatus.Text = "备份保留天数必须是 1 到 3650 之间的整数，未保存。";
                return;
            }
            if (days == AppSettings.BackupRetentionDays) return;
            AppSettings.BackupRetentionDays = days;
            if (!SaveBackupSettings("备份保留天数已保存。")) return;
            string error;
            int purged = _services.Backup.PurgeExpired(days, out error);
            if (!string.IsNullOrEmpty(error))
            {
                AppDialogs.Error(Window.GetWindow(this), "设置已保存，但清理过期备份失败", error);
                return;
            }
            if (purged > 0)
            {
                RefreshList();
                Ui.UseResource(_backupSettingsStatus, TextBlock.ForegroundProperty, "GreenBrush");
                _backupSettingsStatus.Text = "备份保留天数已保存，并清理了 " + purged + " 个过期批次。";
            }
        }

        private bool SaveBackupSettings(string successText)
        {
            string error;
            SettingsSaveErrorKind kind;
            if (!AppSettings.Save(out error, out kind))
            {
                Ui.UseResource(_backupSettingsStatus, TextBlock.ForegroundProperty, "RedBrush");
                _backupSettingsStatus.Text = "保存备份设置失败：" + (error ?? "未知错误");
                AppDialogs.Error(Window.GetWindow(this), "无法保存备份设置", error ?? "未知错误");
                return false;
            }
            if (_backupSettingsStatus != null)
            {
                Ui.UseResource(_backupSettingsStatus, TextBlock.ForegroundProperty, "GreenBrush");
                _backupSettingsStatus.Text = successText ?? "备份设置已保存。";
            }
            return true;
        }

        private void LoadBackupSettingsFromSettings()
        {
            if (_backupSettingsOverlay == null) return;
            _backupSettingsLoading = true;
            try
            {
                for (int i = 0; i < _deleteRadios.Count; i++)
                {
                    if ((DeleteStrategy)_deleteRadios[i].Tag == AppSettings.DefaultDeleteStrategy) _deleteRadios[i].IsChecked = true;
                }
                if (_backupPathText != null) _backupPathText.Text = _services.Backup.Root;
                if (_retentionBox != null) _retentionBox.Text = AppSettings.BackupRetentionDays.ToString(CultureInfo.InvariantCulture);
                if (_backupSettingsStatus != null && AppSettings.ExistedBeforeLoad)
                {
                    Ui.UseResource(_backupSettingsStatus, TextBlock.ForegroundProperty, "MutedBrush");
                    _backupSettingsStatus.Text = "";
                }
            }
            finally
            {
                _backupSettingsLoading = false;
            }
        }

        private void OnChangeBackupClick(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择磁盘清理器备份目录（将自动迁移旧备份）";
                dialog.ShowNewFolderButton = true;
                if (Directory.Exists(AppSettings.BackupDirectory)) dialog.SelectedPath = AppSettings.BackupDirectory;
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
                if (!SaveBackupSettings("备份目录已更改并保存。")) return;
                RefreshList();
                AppDialogs.Info(Window.GetWindow(this), "备份目录已更改", "备份目录已更改并完成旧备份迁移。");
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
            if (!SaveBackupSettings("已恢复默认备份位置并保存。")) return;
            RefreshList();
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
            if (purged > 0) RefreshList();
            AppDialogs.Info(Window.GetWindow(this), "清理过期备份", purged > 0
                ? "已清理 " + purged + " 个超过 " + AppSettings.BackupRetentionDays + " 天的备份批次。"
                : "没有需要清理的过期备份批次。");
        }

        private sealed class BackupFileRow : INotifyPropertyChanged
        {
            private bool _isSelected;

            public BackupEntry Entry { get; set; }
            public string Name
            {
                get
                {
                    try { return Path.GetFileName(Entry.OriginalPath); }
                    catch { return Entry.OriginalPath; }
                }
            }
            public string OriginalPath { get { return Entry.OriginalPath; } }
            public string SizeText { get { return SizeUtil.Format(Entry.Size); } }
            public string BackedUpText { get { return Entry.BackedUpAt.ToString("MM-dd HH:mm"); } }
            public bool IsSelected
            {
                get { return _isSelected; }
                set
                {
                    if (_isSelected == value) return;
                    _isSelected = value;
                    PropertyChangedEventHandler handler = PropertyChanged;
                    if (handler != null) handler(this, new PropertyChangedEventArgs("IsSelected"));
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;
        }

        private sealed class BackupFolderRow : INotifyPropertyChanged
        {
            private bool _isExpanded;
            private bool? _isChecked;
            private bool _showAllFiles;

            public string Key { get; set; }
            public string DirectoryPath { get; set; }
            public string BatchName { get; set; }
            public string Operation { get; set; }
            public List<BackupFileRow> Files { get; set; }
            public string SummaryText { get; set; }
            public string ToggleGlyph { get { return IsExpanded ? "▾" : "▸"; } }
            public bool IsExpanded
            {
                get { return _isExpanded; }
                set
                {
                    if (_isExpanded == value) return;
                    _isExpanded = value;
                    Raise("IsExpanded");
                    Raise("ToggleGlyph");
                }
            }
            public bool? IsChecked
            {
                get { return _isChecked; }
                set
                {
                    if (_isChecked == value) return;
                    _isChecked = value;
                    Raise("IsChecked");
                }
            }
            public bool ShowAllFiles
            {
                get { return _showAllFiles; }
                set { _showAllFiles = value; }
            }

            public event PropertyChangedEventHandler PropertyChanged;
            private void Raise(string name)
            {
                PropertyChangedEventHandler handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs(name));
            }
        }

        private sealed class BackupMoreRow
        {
            public BackupFolderRow Folder { get; set; }
            public string Text { get; set; }
        }

        private sealed class BackupRowTemplateSelector : DataTemplateSelector
        {
            public DataTemplate FileTemplate { get; set; }
            public DataTemplate FolderTemplate { get; set; }
            public DataTemplate MoreTemplate { get; set; }

            public override DataTemplate SelectTemplate(object item, DependencyObject container)
            {
                if (item is BackupMoreRow) return MoreTemplate;
                if (item is BackupFolderRow) return FolderTemplate;
                return FileTemplate;
            }
        }
    }
}

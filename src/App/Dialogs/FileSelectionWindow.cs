using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class FileSelectionWindow : Window
    {
        private readonly AppServices _services;
        private readonly CleanupItem _item;
        private readonly List<FolderRow> _folders = new List<FolderRow>();
        private readonly List<object> _rows = new List<object>();
        private readonly HashSet<string> _expandedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Button> _actionButtons = new List<Button>();
        private readonly ListBox _list;
        private readonly TextBlock _subtitle;
        private readonly TextBlock _selectionText;
        private readonly TextBlock _emptyText;
        private readonly Button _deleteSelectedButton;
        private Button _showAllFoldersButton;
        private Button _expandToggleButton;
        private Button _collapseMoreButton;
        private const int FolderMoreBatch = 15;
        private const int MoreFileBudget = 500;
        private int _visibleFolderLimit = 10;
        private bool _busy;
        private bool _refreshing;

        public FileSelectionWindow(Window owner, AppServices services, CleanupItem item)
        {
            if (services == null) throw new ArgumentNullException("services");
            if (item == null) throw new ArgumentNullException("item");
            _services = services;
            _item = item;

            Title = "文件明细 - " + item.Name;
            Width = 1120;
            Height = 660;
            MinWidth = 900;
            MinHeight = 500;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) Owner = owner;
            SetResourceReference(BackgroundProperty, "BgBrush");

            Grid outer = new Grid();
            outer.Margin = new Thickness(24, 20, 24, 18);
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Star)));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));

            StackPanel header = new StackPanel();
            header.Children.Add(Ui.Text(item.Name + " · 文件明细", 20, "TextBrush", true));
            _subtitle = Ui.Text("", 12.5, "MutedBrush", false);
            _subtitle.Margin = new Thickness(0, 6, 0, 12);
            _subtitle.TextWrapping = TextWrapping.Wrap;
            header.Children.Add(_subtitle);
            outer.Children.Add(header);

            Grid selectionBar = new Grid();
            selectionBar.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            selectionBar.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));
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
            Grid.SetRow(selectionBar, 1);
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
            RowTemplateSelector selector = new RowTemplateSelector();
            selector.FileTemplate = BuildRowTemplate();
            selector.FolderTemplate = BuildFolderTemplate();
            selector.MoreTemplate = BuildMoreTemplate();
            _list.ItemTemplateSelector = selector;
            listHost.Children.Add(_list);
            _emptyText = Ui.Text("该项目已没有文件。", 13, "MutedBrush", false);
            _emptyText.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyText.VerticalAlignment = VerticalAlignment.Center;
            _emptyText.Visibility = Visibility.Collapsed;
            listHost.Children.Add(_emptyText);
            listCard.Child = listHost;
            Grid.SetRow(listCard, 2);
            outer.Children.Add(listCard);

            TextBlock hint = Ui.Text(
                "文件按所在文件夹归类。点击文件夹行可展开或收起；折叠时勾选文件夹行右侧的 √ 可一键勾选该文件夹内的全部文件，再次点击取消勾选。",
                11.5, "MutedBrush", false);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(hint, 3);
            outer.Children.Add(hint);

            _showAllFoldersButton = Ui.Link("显示全部目录", OnShowAllFoldersClick);
            _showAllFoldersButton.HorizontalAlignment = HorizontalAlignment.Left;
            _showAllFoldersButton.Margin = new Thickness(0, 4, 0, 0);
            _showAllFoldersButton.Visibility = Visibility.Collapsed;
            Grid.SetRow(_showAllFoldersButton, 6);
            outer.Children.Add(_showAllFoldersButton);

            _subtitle.Text = item.Name + " · 共 " + item.FileCount + " 个文件，合计 " + item.BytesText;
            TextBlock backupNote = Ui.Text(
                "默认直接删除不创建备份；也可以在删除确认窗口选择备份后删除。备份目录：" + _services.Backup.Root +
                "（默认保留 " + AppSettings.BackupRetentionDays + " 天，可在“设置 → 打开备份目录”找回）",
                11.5, "MutedBrush", false);
            backupNote.TextWrapping = TextWrapping.Wrap;
            backupNote.Margin = new Thickness(0, 6, 0, 0);
            Grid.SetRow(backupNote, 4);
            outer.Children.Add(backupNote);

            StackPanel footer = new StackPanel();
            footer.Orientation = Orientation.Horizontal;
            footer.HorizontalAlignment = HorizontalAlignment.Right;
            footer.Margin = new Thickness(0, 10, 0, 0);
            Button openBackup = Ui.Link("打开备份目录", OnOpenBackupClick);
            openBackup.Margin = new Thickness(0, 0, 16, 0);
            openBackup.VerticalAlignment = VerticalAlignment.Center;
            _actionButtons.Add(openBackup);
            footer.Children.Add(openBackup);
            _deleteSelectedButton = Ui.Button("删除已勾选", "DangerButton", OnDeleteSelectedClick);
            _deleteSelectedButton.Margin = new Thickness(0, 0, 12, 0);
            _actionButtons.Add(_deleteSelectedButton);
            footer.Children.Add(_deleteSelectedButton);
            Button close = Ui.Button("关闭", "PrimaryButton", OnCloseClick);
            close.MinWidth = 88;
            _actionButtons.Add(close);
            footer.Children.Add(close);
            Grid.SetRow(footer, 5);
            outer.Children.Add(footer);

            Content = outer;

            RefreshList();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                return;
            }
            base.OnClosing(e);
        }

        private DataTemplate BuildRowTemplate()
        {
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(DockPanel));
            row.SetValue(FrameworkElement.MarginProperty, new Thickness(26, 6, 6, 6));
            row.SetValue(DockPanel.LastChildFillProperty, true);

            FrameworkElementFactory delete = new FrameworkElementFactory(typeof(Button));
            delete.SetValue(FrameworkElement.StyleProperty, Ui.Style("LinkButton"));
            delete.SetValue(ContentControl.ContentProperty, "删除");
            delete.SetValue(FrameworkElement.WidthProperty, 44.0);
            delete.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            delete.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            delete.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyRedActionForeground));
            delete.SetValue(DockPanel.DockProperty, Dock.Right);
            delete.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnDeleteFileClick));
            row.AppendChild(delete);

            FrameworkElementFactory locate = new FrameworkElementFactory(typeof(Button));
            locate.SetValue(FrameworkElement.StyleProperty, Ui.Style("LinkButton"));
            locate.SetValue(ContentControl.ContentProperty, "定位");
            locate.SetValue(FrameworkElement.ToolTipProperty, "在文件资源管理器中打开并选中该文件");
            locate.SetValue(FrameworkElement.WidthProperty, 42.0);
            locate.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            locate.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            locate.SetValue(DockPanel.DockProperty, Dock.Right);
            locate.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnLocateFileClick));
            row.AppendChild(locate);

            FrameworkElementFactory date = new FrameworkElementFactory(typeof(TextBlock));
            date.SetBinding(TextBlock.TextProperty, new Binding("LastWriteText"));
            date.SetValue(TextBlock.FontSizeProperty, 11.5);
            date.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyMutedTextForeground));
            date.SetValue(FrameworkElement.WidthProperty, 112.0);
            date.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
            date.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            date.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            date.SetValue(DockPanel.DockProperty, Dock.Right);
            row.AppendChild(date);

            FrameworkElementFactory size = new FrameworkElementFactory(typeof(TextBlock));
            size.SetBinding(TextBlock.TextProperty, new Binding("SizeText"));
            size.SetValue(TextBlock.FontSizeProperty, 12.0);
            size.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyTextForeground));
            size.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            size.SetValue(FrameworkElement.WidthProperty, 78.0);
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
            icon.SetBinding(Image.SourceProperty, new Binding("Path") { Converter = new FileIconConverter() });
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
            name.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Path"));
            name.SetValue(TextBlock.FontSizeProperty, 12.5);
            name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            name.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ApplyTextForeground));
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            textPanel.AppendChild(name);

            FrameworkElementFactory path = new FrameworkElementFactory(typeof(TextBlock));
            path.SetBinding(TextBlock.TextProperty, new Binding("Path"));
            path.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Path"));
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

            FrameworkElementFactory open = new FrameworkElementFactory(typeof(Button));
            open.SetValue(FrameworkElement.StyleProperty, Ui.Style("LinkButton"));
            open.SetValue(ContentControl.ContentProperty, "打开位置");
            open.SetValue(FrameworkElement.ToolTipProperty, "在文件资源管理器中打开该文件夹");
            open.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            open.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            open.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 0, 0));
            open.SetValue(DockPanel.DockProperty, Dock.Right);
            open.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnOpenFolderClick));
            row.AppendChild(open);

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

        private void RefreshList()
        {
            _refreshing = true;
            try
            {
                _folders.Clear();
                Dictionary<string, FolderRow> map = new Dictionary<string, FolderRow>(StringComparer.OrdinalIgnoreCase);
                List<ScannedFile> files = _item.Files;
                for (int i = 0; i < files.Count; i++)
                {
                    ScannedFile file = files[i];
                    string directory = GetDirectoryPath(file.Path);
                    FolderRow folder;
                    if (!map.TryGetValue(directory, out folder))
                    {
                        folder = new FolderRow();
                        folder.DirectoryPath = directory;
                        folder.Files = new List<ScannedFile>();
                        folder.IsExpanded = _expandedDirectories.Contains(directory);
                        map[directory] = folder;
                        _folders.Add(folder);
                    }
                    folder.Files.Add(file);
                }
                for (int i = 0; i < _folders.Count; i++)
                {
                    FolderRow folder = _folders[i];
                    long bytes = 0;
                    for (int f = 0; f < folder.Files.Count; f++) bytes += folder.Files[f].Size;
                    folder.SummaryText = "共 " + folder.Files.Count + " 个文件 · " + SizeUtil.Format(bytes);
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
                        _showAllFoldersButton.ToolTip = "初始显示前 10 个目录；第一次点“查看更多目录”显示到前 15 个，之后每次再多显示 15 个（不足 15 个时显示剩余目录）。每次最多新增 15 个目录，且本次新显示目录合计文件数不能超过 500 个（以完整目录为单位，放不下的目录留到下一次，不自动展开）。";
                    }
                    else
                    {
                        _showAllFoldersButton.Content = "显示全部目录（还有 " + (_folders.Count - visibleFolders) + " 个）";
                        _showAllFoldersButton.ToolTip = "显示全部目录";
                    }
                }
                bool empty = files.Count == 0;
                _list.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                _emptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                _subtitle.Text = _item.Name + " · 共 " + _item.FileCount + " 个文件，合计 " + _item.BytesText;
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

        private static bool? ComputeChecked(List<ScannedFile> files)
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
                FolderRow folder = _folders[i];
                _rows.Add(folder);
                if (!folder.IsExpanded) continue;
                int fileLimit = folder.ShowAllFiles ? folder.Files.Count : Math.Min(20, folder.Files.Count);
                for (int f = 0; f < fileLimit; f++) _rows.Add(folder.Files[f]);
                if (fileLimit < folder.Files.Count)
                {
                    MoreRow more = new MoreRow();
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

        // 文件数较多（UseMoreMode）时：“查看更多目录”不是一次显示全部目录，
        // 而是第一次显示到前 15 个目录，之后每次再多显示 15 个目录。
        // 和“展开更多”一样受单次 500 个文件的预算约束：本次新显示目录中的文件总数
        // 不能超过 500；下一个目录放不下时停止（以完整目录为单位，向下取整，留到下一次）。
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
                // 下一个目录本身就超过单次 500 个文件的限制，不自动展开它。
                AppDialogs.Info(this, "查看更多目录",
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
            MoreRow more = button == null ? null : button.DataContext as MoreRow;
            if (more == null || more.Folder == null) return;
            more.Folder.ShowAllFiles = true;
            RebuildRows();
        }

        private void SyncFolderChecks()
        {
            for (int i = 0; i < _folders.Count; i++)
            {
                FolderRow folder = _folders[i];
                bool? state = ComputeChecked(folder.Files);
                if (folder.IsChecked != state) folder.IsChecked = state;
            }
        }

        private void UpdateSelectionSummary()
        {
            _selectionText.Text = "已选 " + _item.SelectedCount + " / " + _item.FileCount + " 个 · " + _item.SelectedBytesText;
        }

        private void UpdateButtons()
        {
            for (int i = 0; i < _actionButtons.Count; i++) _actionButtons[i].IsEnabled = !_busy;
            _deleteSelectedButton.IsEnabled = !_busy && _item.SelectedCount > 0;
            _list.IsEnabled = !_busy;
        }

        private void OnFileCheckChanged(object sender, RoutedEventArgs e)
        {
            if (_refreshing) return;
            UpdateSelectionSummary();
            UpdateButtons();
            SyncFolderChecks();
        }

        private void OnExpandAllClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SetAllExpanded(true);
        }

        private void OnCollapseAllClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SetAllExpanded(false);
        }

        private void SetAllExpanded(bool expanded)
        {
            for (int i = 0; i < _folders.Count; i++)
            {
                _folders[i].IsExpanded = expanded;
                if (expanded) _expandedDirectories.Add(_folders[i].DirectoryPath);
                else _expandedDirectories.Remove(_folders[i].DirectoryPath);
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

        private int _expandedBudget;

        private bool UseMoreMode()
        {
            return _item.FileCount > 500;
        }

        // 单次点击最多新增约 500 个文件对应的完整目录；按当前已展开的文件数重新计算，
        // 折叠全部后计数自然归零，下一次“展开更多”重新从第一批开始。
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
                _expandToggleButton.ToolTip = "每次点击最多展开约 500 个文件所在的完整目录（以整个目录为单位取整，放不下的目录留到下一次）；折叠全部后重新从第一批开始";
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
                FolderRow folder = _folders[i];
                if (folder.IsExpanded) continue;
                if (used + folder.Files.Count > budget)
                {
                    // 以完整目录为单位取整：放不下的目录留到下一次。
                    // 如果它是本轮第一个可展开的目录（单个目录就超过 500 个文件），
                    // 仍然单独展开它一次，避免“展开更多”永远卡住不动。
                    if (added == 0)
                    {
                        folder.IsExpanded = true;
                        _expandedDirectories.Add(folder.DirectoryPath);
                        added++;
                    }
                    break;
                }
                folder.IsExpanded = true;
                _expandedDirectories.Add(folder.DirectoryPath);
                used += folder.Files.Count;
                added++;
            }
            _expandedBudget = budget;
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

        private void OnFolderHeaderClick(object sender, MouseButtonEventArgs e)
        {
            if (_busy) return;
            if (IsWithin<CheckBox>(e.OriginalSource as DependencyObject)) return;
            if (IsWithin<Button>(e.OriginalSource as DependencyObject)) return;
            FrameworkElement element = sender as FrameworkElement;
            FolderRow row = element == null ? null : element.DataContext as FolderRow;
            if (row == null) return;
            ToggleFolder(row);
        }

        private static bool IsWithin<T>(DependencyObject source) where T : DependencyObject
        {
            DependencyObject current = source;
            while (current != null)
            {
                if (current is T) return true;
                try
                {
                    current = VisualTreeHelper.GetParent(current);
                }
                catch
                {
                    break;
                }
            }
            return false;
        }

        private void ToggleFolder(FolderRow row)
        {
            if (row == null) return;
            row.IsExpanded = !row.IsExpanded;
            if (row.IsExpanded) _expandedDirectories.Add(row.DirectoryPath);
            else _expandedDirectories.Remove(row.DirectoryPath);
            RebuildRows();
            UpdateExpandToggleText();
        }

        private void OnFolderCheckClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            CheckBox box = sender as CheckBox;
            FolderRow row = box == null ? null : box.DataContext as FolderRow;
            if (row == null || row.Files.Count == 0) return;
            bool selectAll = ComputeChecked(row.Files) != true;
            _item.SetDirectorySelection(row.Files[0].Path, selectAll);
            SyncFolderChecks();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            FolderRow row = button == null ? null : button.DataContext as FolderRow;
            if (row == null) return;
            string error;
            if (!ShellService.OpenLocation(row.DirectoryPath, out error) && !string.IsNullOrEmpty(error))
            {
                AppDialogs.Error(this, "无法打开文件夹", error);
            }
        }

        private void OnSelectAllClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _item.SetAllFilesSelected(true);
            SyncFolderChecks();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnInvertClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _item.InvertFilesSelection();
            SyncFolderChecks();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnClearClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _item.SetAllFilesSelected(false);
            SyncFolderChecks();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnLocateFileClick(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            ScannedFile file = button == null ? null : button.DataContext as ScannedFile;
            if (file == null) return;
            string error;
            if (!ShellService.OpenLocation(file.Path, out error))
            {
                AppDialogs.Error(this, "无法打开文件位置", error);
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            Close();
        }

        private void OnOpenBackupClick(object sender, RoutedEventArgs e)
        {
            string error;
            if (!_services.Backup.EnsureRoot(out error))
            {
                AppDialogs.Error(this, "无法打开备份目录", error);
                return;
            }
            if (!ShellService.OpenLocation(_services.Backup.Root, out error))
            {
                AppDialogs.Error(this, "无法打开备份目录", error);
            }
        }

        private async void OnDeleteFileClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            Button button = sender as Button;
            ScannedFile file = button == null ? null : button.DataContext as ScannedFile;
            if (file == null) return;
            DeleteStrategy strategy;
            bool confirm = AppDialogs.ConfirmDelete(this, "删除单个文件",
                "将从文件中删除：\n\n" + file.Path + "\n\n请选择删除方式。",
                "删除", true, out strategy);
            if (!confirm) return;

            _busy = true;
            UpdateButtons();
            _selectionText.Text = "正在删除所选文件…";
            try
            {
                CleanResult result = await Task.Run(delegate
                {
                    return _services.Cleaner.CleanFiles(_item, new List<ScannedFile> { file }, CancellationToken.None, null, strategy);
                });
                if (result.Deleted > 0 || !File.Exists(file.Path))
                {
                    _item.RemoveFiles(new List<ScannedFile> { file });
                    RefreshList();
                }
                else
                {
                    string message = result.FailureSummaries.Count > 0
                        ? string.Join("\n", result.FailureSummaries.ToArray())
                        : "未能删除该文件，可能正被其他程序占用或没有权限。";
                    AppDialogs.Error(this, "删除失败", message);
                    RefreshList();
                }
            }
            catch (Exception ex)
            {
                AppDialogs.Error(this, "删除失败", ex.Message);
            }
            finally
            {
                _busy = false;
                UpdateButtons();
                UpdateSelectionSummary();
            }
        }

        private async void OnDeleteSelectedClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            List<ScannedFile> selected = _item.GetSelectedFiles();
            if (selected.Count == 0)
            {
                AppDialogs.Info(this, "未选择文件", "请先勾选要删除的文件。");
                return;
            }
            long bytes = 0;
            for (int i = 0; i < selected.Count; i++) bytes += selected[i].Size;
            string message = "将删除已勾选的 " + selected.Count + " 个文件"
                + (bytes > 0 ? "，约 " + SizeUtil.Format(bytes) : "") + "。\n\n"
                + "请选择删除方式。";
            DeleteStrategy strategy;
            if (!AppDialogs.ConfirmDelete(this, "删除已勾选文件", message, "删除", true, out strategy)) return;

            _busy = true;
            UpdateButtons();
            _selectionText.Text = "正在删除已勾选的 " + selected.Count + " 个文件…";
            try
            {
                CleanResult result = await Task.Run(delegate
                {
                    return _services.Cleaner.CleanFiles(_item, selected, CancellationToken.None, null, strategy);
                });
                List<ScannedFile> completed = new List<ScannedFile>();
                for (int i = 0; i < selected.Count; i++)
                {
                    if (!File.Exists(selected[i].Path)) completed.Add(selected[i]);
                }
                if (completed.Count > 0)
                {
                    _item.RemoveFiles(completed);
                    RefreshList();
                }
                if (result.FailureSummaries.Count > 0)
                {
                    string failedText = "已删除 " + result.Deleted + " 个文件。\n\n以下文件未能删除：\n"
                        + string.Join("\n", result.FailureSummaries.ToArray());
                    AppDialogs.Error(this, "部分文件未能删除", failedText);
                }
                else if (result.Deleted == 0)
                {
                    AppDialogs.Error(this, "删除失败", "未能删除所选文件，可能正被其他程序占用或没有权限。");
                }
                RefreshList();
            }
            catch (Exception ex)
            {
                AppDialogs.Error(this, "删除失败", ex.Message);
            }
            finally
            {
                _busy = false;
                UpdateButtons();
                UpdateSelectionSummary();
            }
        }

        private static void ApplyRedActionForeground(object sender, RoutedEventArgs e)
        {
            Ui.UseResource(sender as FrameworkElement, Control.ForegroundProperty, "RedBrush");
        }

        private static void ApplyMutedTextForeground(object sender, RoutedEventArgs e)
        {
            Ui.UseResource(sender as FrameworkElement, TextBlock.ForegroundProperty, "MutedBrush");
        }

        private static void ApplyTextForeground(object sender, RoutedEventArgs e)
        {
            Ui.UseResource(sender as FrameworkElement, TextBlock.ForegroundProperty, "TextBrush");
        }

        private sealed class FolderRow : INotifyPropertyChanged
        {
            private bool _isExpanded;
            private bool? _isChecked;

            public event PropertyChangedEventHandler PropertyChanged;

            public string DirectoryPath { get; set; }
            public List<ScannedFile> Files { get; set; }
            public string SummaryText { get; set; }
            public bool ShowAllFiles { get; set; }

            public bool IsExpanded
            {
                get { return _isExpanded; }
                set
                {
                    if (_isExpanded == value) return;
                    _isExpanded = value;
                    OnPropertyChanged("IsExpanded");
                    OnPropertyChanged("ToggleGlyph");
                }
            }

            public string ToggleGlyph { get { return _isExpanded ? "▾" : "▸"; } }

            public bool? IsChecked
            {
                get { return _isChecked; }
                set
                {
                    if (_isChecked == value) return;
                    _isChecked = value;
                    OnPropertyChanged("IsChecked");
                }
            }

            private void OnPropertyChanged(string name)
            {
                PropertyChangedEventHandler handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs(name));
            }
        }

        private sealed class RowTemplateSelector : DataTemplateSelector
        {
            public DataTemplate FolderTemplate { get; set; }
            public DataTemplate FileTemplate { get; set; }
            public DataTemplate MoreTemplate { get; set; }

            public override DataTemplate SelectTemplate(object item, DependencyObject container)
            {
                if (item is FolderRow) return FolderTemplate;
                if (item is MoreRow) return MoreTemplate;
                return FileTemplate;
            }
        }

        private sealed class MoreRow
        {
            public FolderRow Folder { get; set; }
            public string Text { get; set; }
        }
    }
}

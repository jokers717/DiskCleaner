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
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class FileSelectionWindow : Window
    {
        private const int InitialVisibleCount = 15;

        private readonly AppServices _services;
        private readonly CleanupItem _item;
        private readonly List<ScannedFile> _visibleFiles = new List<ScannedFile>();
        private readonly List<Button> _actionButtons = new List<Button>();
        private readonly ListBox _list;
        private readonly TextBlock _subtitle;
        private readonly TextBlock _selectionText;
        private readonly TextBlock _emptyText;
        private readonly Button _moreButton;
        private readonly Button _deleteSelectedButton;
        private bool _showAll;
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
            Button selectAll = Ui.Link("同目录全选", OnSelectAllClick);
            selectAll.ToolTip = "一键勾选列表中所有文件夹里的垃圾文件";
            Button invert = Ui.Link("反选", OnInvertClick);
            Button clear = Ui.Link("清空选择", OnClearClick);
            invert.Margin = new Thickness(14, 0, 0, 0);
            clear.Margin = new Thickness(14, 0, 0, 0);
            selectionButtons.Children.Add(selectAll);
            selectionButtons.Children.Add(invert);
            selectionButtons.Children.Add(clear);
            _actionButtons.Add(selectAll);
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
            _list.ItemTemplate = BuildRowTemplate();
            listHost.Children.Add(_list);
            _emptyText = Ui.Text("该项目已没有文件。", 13, "MutedBrush", false);
            _emptyText.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyText.VerticalAlignment = VerticalAlignment.Center;
            _emptyText.Visibility = Visibility.Collapsed;
            listHost.Children.Add(_emptyText);
            listCard.Child = listHost;
            Grid.SetRow(listCard, 2);
            outer.Children.Add(listCard);

            StackPanel moreArea = new StackPanel();
            moreArea.Orientation = Orientation.Horizontal;
            moreArea.Margin = new Thickness(0, 8, 0, 0);
            _moreButton = Ui.Link("查看更多", OnMoreClick);
            moreArea.Children.Add(_moreButton);
            Grid.SetRow(moreArea, 3);
            outer.Children.Add(moreArea);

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
            row.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 7, 6, 7));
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

        private void RefreshList()
        {
            _refreshing = true;
            try
            {
                _visibleFiles.Clear();
                int count = _showAll ? _item.Files.Count : Math.Min(InitialVisibleCount, _item.Files.Count);
                for (int i = 0; i < count; i++) _visibleFiles.Add(_item.Files[i]);
                _list.ItemsSource = null;
                _list.ItemsSource = _visibleFiles;
                bool empty = _item.Files.Count == 0;
                _list.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                _emptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                _moreButton.Visibility = (!_showAll && _item.Files.Count > InitialVisibleCount)
                    ? Visibility.Visible : Visibility.Collapsed;
                if (_moreButton.Visibility == Visibility.Visible)
                {
                    _moreButton.Content = "查看更多（还有 " + (_item.Files.Count - InitialVisibleCount) + " 个未显示）";
                }
                _subtitle.Text = _item.Name + " · 共 " + _item.FileCount + " 个文件，合计 " + _item.BytesText;
                UpdateSelectionSummary();
            }
            finally
            {
                _refreshing = false;
            }
            UpdateButtons();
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
        }

        private void OnSelectAllClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _item.SetAllFilesSelected(true);
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnInvertClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _item.InvertFilesSelection();
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnClearClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _item.SetAllFilesSelected(false);
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private void OnMoreClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _showAll = true;
            RefreshList();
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
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class ThoroughUninstallWindow : Window
    {
        private readonly AppServices _services;
        private readonly InstalledApp _app;
        private Button _launchButton;
        private Button _scanButton;
        private Button _cleanButton;
        private Button _closeButton;
        private readonly TextBlock _launchStatus = Ui.Text("尚未启动卸载程序。", 12, "MutedBrush", false);
        private readonly TextBlock _scanStatus = Ui.Text("尚未检测卸载结果。", 12, "MutedBrush", false);
        private readonly TextBlock _selectionSummary = Ui.Text("尚未扫描残留。", 12.5, "TextBrush", true);
        private readonly ProgressBar _busyBar = new ProgressBar();
        private readonly StackPanel _residuePanel = new StackPanel();
        private List<ResidueRow> _rows = new List<ResidueRow>();
        private bool _busy;
        private bool _scanDone;
        private bool _cleaned;

        public ThoroughUninstallWindow(Window owner, AppServices services, InstalledApp app)
        {
            _services = services;
            _app = app;
            Title = "彻底卸载 · " + app.Name;
            Width = 920;
            Height = 720;
            MinWidth = 820;
            MinHeight = 600;
            ShowInTaskbar = false;
            Owner = owner;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "BgBrush");
            ResizeMode = ResizeMode.CanResize;

            Grid root = new Grid();
            root.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Star)));
            root.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));

            StackPanel page = new StackPanel();
            page.Margin = new Thickness(24, 22, 24, 22);
            page.Children.Add(Ui.PageHeader("彻底卸载 " + _app.Name,
                "先完成官方卸载，再检查可确认归属的残留。整个过程不会在程序仍安装时删除其文件或注册表项。"));
            page.Children.Add(BuildAppCard());
            page.Children.Add(BuildStepOne());
            page.Children.Add(BuildStepTwo());
            page.Children.Add(BuildStepThree());

            ScrollViewer scroll = Ui.Scroll(page);
            root.Children.Add(scroll);

            Border footer = new Border();
            footer.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            footer.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            Grid footerGrid = new Grid();
            footerGrid.Margin = new Thickness(24, 12, 24, 12);
            footerGrid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            footerGrid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));
            Button openLogs = Ui.Link("打开日志与注册表备份目录", null);
            openLogs.HorizontalAlignment = HorizontalAlignment.Left;
            openLogs.Click += delegate
            {
                try
                {
                    if (!Directory.Exists(_services.Log.DirectoryPath)) Directory.CreateDirectory(_services.Log.DirectoryPath);
                }
                catch
                {
                }
                AppDialogs.OpenLocation(this, _services.Log.DirectoryPath);
            };
            Grid.SetColumn(openLogs, 0);
            footerGrid.Children.Add(openLogs);
            _closeButton = Ui.Button("关闭", "SecondaryButton", delegate { Close(); });
            _closeButton.MinWidth = 88;
            Grid.SetColumn(_closeButton, 1);
            footerGrid.Children.Add(_closeButton);
            footer.Child = footerGrid;
            Grid.SetRow(footer, 1);
            root.Children.Add(footer);
            Content = root;

            _busyBar.Height = 4;
            _busyBar.Margin = new Thickness(0, 8, 0, 0);
            _busyBar.Visibility = Visibility.Collapsed;
            UpdateSelectionSummary();
            UpdateButtons();
        }

        private Border BuildCard(UIElement content)
        {
            Border card = new Border();
            Style style = Ui.Style("CardBorder");
            if (style != null) card.Style = style;
            card.Padding = new Thickness(16);
            card.Margin = new Thickness(0, 0, 0, 14);
            card.Child = content;
            return card;
        }

        private FrameworkElement BuildAppCard()
        {
            StackPanel panel = new StackPanel();
            StackPanel titleRow = new StackPanel();
            titleRow.Orientation = Orientation.Horizontal;
            titleRow.Children.Add(Ui.Text(_app.Name, 16, "TextBrush", true));
            Border badge = Ui.Badge(_app.SourceLabel, "AccentBrush", "BgBrush");
            badge.Margin = new Thickness(10, 0, 0, 0);
            titleRow.Children.Add(badge);
            panel.Children.Add(titleRow);

            TextBlock meta = Ui.Text(_app.PublisherText + " · " + _app.VersionText + " · " + _app.SizeText, 12, "MutedBrush", false);
            meta.Margin = new Thickness(0, 7, 0, 0);
            panel.Children.Add(meta);
            TextBlock location = Ui.Text("安装位置：" + _app.InstallLocationText, 12, "MutedBrush", false);
            location.Margin = new Thickness(0, 4, 0, 0);
            panel.Children.Add(location);
            TextBlock usage = Ui.Text("使用记录：" + _app.UsageText, 12, "MutedBrush", false);
            usage.Margin = new Thickness(0, 4, 0, 0);
            panel.Children.Add(usage);
            return BuildCard(panel);
        }

        private FrameworkElement BuildStepOne()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("第 1 步：运行官方卸载程序",
                _app.IsStoreApp
                    ? "通过系统 Remove-AppxPackage 移除商店应用，可能需要几十秒。"
                    : "先让软件自己的卸载程序完成卸载。卸载向导弹出后，请按提示完成所有页面。"));
            TextBlock description = Ui.Text(
                _app.IsStoreApp
                    ? "商店应用由 Windows 管理包注册信息，不提供交互式卸载向导。移除完成后继续第 2 步。"
                    : "对于 AutoCAD、SOLIDWORKS 等多组件软件，可以只卸载主程序；是否保留共享组件、许可服务和个人数据，请在官方向导中决定。",
                12, "MutedBrush", false);
            description.LineHeight = 19;
            panel.Children.Add(description);
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Margin = new Thickness(0, 12, 0, 0);
            _launchButton = Ui.Button(_app.IsStoreApp ? "移除商店应用" : "启动官方卸载程序", "PrimaryButton", OnLaunchClick);
            _launchButton.MinWidth = 150;
            _launchButton.IsEnabled = _app.CanUninstall;
            row.Children.Add(_launchButton);
            panel.Children.Add(row);
            _launchStatus.Margin = new Thickness(0, 10, 0, 0);
            _launchStatus.LineHeight = 19;
            panel.Children.Add(_launchStatus);
            return BuildCard(panel);
        }

        private FrameworkElement BuildStepTwo()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("第 2 步：检测卸载结果并扫描残留",
                "只有系统不再检测到该程序后，才允许扫描残留。"));
            TextBlock description = Ui.Text(
                "扫描范围仅包括本工具能够通过规则确认归属的当前用户配置目录、开始菜单快捷方式，以及 HKCU 下可确认的专属配置键。" +
                "不会扫描或删除用户文档、图纸、共享组件、HKLM 系统项或其他软件目录。",
                12, "MutedBrush", false);
            description.LineHeight = 19;
            panel.Children.Add(description);
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Margin = new Thickness(0, 12, 0, 0);
            _scanButton = Ui.Button("检测并扫描残留", "SecondaryButton", OnScanClick);
            _scanButton.MinWidth = 160;
            row.Children.Add(_scanButton);
            panel.Children.Add(row);
            _scanStatus.Margin = new Thickness(0, 10, 0, 0);
            _scanStatus.LineHeight = 19;
            panel.Children.Add(_scanStatus);
            panel.Children.Add(_busyBar);
            return BuildCard(panel);
        }

        private FrameworkElement BuildStepThree()
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(Ui.SectionHeader("第 3 步：选择要清理的高置信度残留",
                "默认不勾选任何项。请逐项确认后再清理。"));
            TextBlock description = Ui.Text(
                "文件或目录可在确认时选择直接删除或备份后删除；选择备份后删除时可在“设置 → 打开备份目录”中找回。HKCU 注册表键始终先通过 reg export 备份到日志目录下的 RegistryBackups，再删除。" +
                "卸载程序留下的 HKLM 项、共享运行库、许可服务和用户创作文件不在自动清理范围内。",
                12, "MutedBrush", false);
            description.LineHeight = 19;
            panel.Children.Add(description);

            _residuePanel.Margin = new Thickness(0, 12, 0, 0);
            TextBlock placeholder = Ui.Text("完成第 2 步后，将在这里显示可清理的残留。", 12.5, "MutedBrush", false);
            placeholder.Margin = new Thickness(0, 6, 0, 6);
            _residuePanel.Children.Add(placeholder);
            panel.Children.Add(_residuePanel);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 12, 0, 0);
            Button selectAll = Ui.Link("全选", OnSelectAllClick);
            selectAll.Margin = new Thickness(0, 0, 14, 0);
            actions.Children.Add(selectAll);
            Button clear = Ui.Link("清空选择", OnClearSelectionClick);
            clear.Margin = new Thickness(0, 0, 18, 0);
            actions.Children.Add(clear);
            _selectionSummary.Margin = new Thickness(0, 0, 14, 0);
            actions.Children.Add(_selectionSummary);
            _cleanButton = Ui.Button("清理所选残留", "DangerButton", OnCleanClick);
            actions.Children.Add(_cleanButton);
            panel.Children.Add(actions);
            return BuildCard(panel);
        }

        private void SetBusy(bool busy, string status)
        {
            _busy = busy;
            _busyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _busyBar.IsIndeterminate = busy;
            if (!string.IsNullOrEmpty(status)) _scanStatus.Text = status;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            if (_launchButton != null) _launchButton.IsEnabled = !_busy && _app.CanUninstall && !_scanDone;
            if (_scanButton != null)
            {
                _scanButton.IsEnabled = !_busy;
                _scanButton.Content = _scanDone ? "重新检测并扫描残留" : "检测并扫描残留";
            }
            if (_closeButton != null) _closeButton.IsEnabled = !_busy;
            UpdateSelectionSummary();
        }

        private void UpdateSelectionSummary()
        {
            bool anyScan = _scanDone;
            int count = 0;
            int registry = 0;
            long bytes = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (!_rows[i].IsSelected) continue;
                count++;
                if (_rows[i].Item.IsRegistry) registry++;
                else bytes += _rows[i].Item.Bytes;
            }
            if (!anyScan)
            {
                _selectionSummary.Text = "尚未扫描残留。";
            }
            else if (_rows.Count == 0)
            {
                _selectionSummary.Text = "未发现可清理的残留。";
            }
            else
            {
                string text = "已选 " + count + " 项";
                if (bytes > 0) text += " · 文件约 " + SizeUtil.Format(bytes);
                if (registry > 0) text += " · 注册表 " + registry + " 项";
                if (_cleaned) text += " · 已完成";
                _selectionSummary.Text = text;
            }
            if (_cleanButton != null)
            {
                _cleanButton.IsEnabled = !_busy && _scanDone && !_cleaned && count > 0;
            }
        }

        private async void OnLaunchClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SetBusy(true, _app.IsStoreApp ? "正在移除商店应用…" : "正在启动卸载程序…");
            _launchStatus.Text = "正在启动卸载程序…";
            string error = null;
            bool ok = false;
            try
            {
                if (_app.IsStoreApp)
                {
                    _launchStatus.Text = "正在通过系统移除商店应用，最多等待 120 秒…";
                    ok = await Task.Run(delegate
                    {
                        string innerError;
                        bool result = _services.Uninstall.LaunchUninstall(_app, out innerError);
                        error = innerError;
                        return result;
                    });
                }
                else
                {
                    string innerError;
                    ok = _services.Uninstall.LaunchUninstall(_app, out innerError);
                    error = innerError;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                ok = false;
            }
            SetBusy(false, null);
            if (!ok)
            {
                _launchStatus.Text = "启动卸载程序失败。";
                AppDialogs.Error(this, "无法启动卸载程序",
                    (error ?? "未能启动卸载程序。") + "\n\n卸载入口：" + _app.UninstallPreview);
                return;
            }
            if (_app.IsStoreApp)
            {
                _launchStatus.Text = "商店应用已移除。请继续第 2 步检测并扫描残留。";
            }
            else
            {
                _services.Log.Write("卸载", _app.Name, 0, "已启动", "彻底卸载：启动官方卸载程序");
                _launchStatus.Text = "已启动卸载程序。请在官方向导中完成所有页面，然后返回本窗口点击第 2 步。";
            }
            UpdateButtons();
        }

        private async void OnScanClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SetBusy(true, "正在检测程序是否仍已安装…");
            bool installed = true;
            string error = null;
            try
            {
                installed = await Task.Run(delegate { return _services.Uninstall.IsStillInstalled(_app); });
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            if (error != null)
            {
                SetBusy(false, "检测卸载结果失败。");
                AppDialogs.Error(this, "检测失败", error);
                return;
            }
            if (installed)
            {
                SetBusy(false, "仍检测到该程序已安装。");
                AppDialogs.Info(this, "尚未检测到卸载完成",
                    "系统仍检测到“" + _app.Name + "”处于已安装状态。\n\n" +
                    "请先完成第 1 步的官方卸载向导（包括最后的“完成”或“结束”页面），然后再次点击第 2 步。\n\n" +
                    "在程序仍处于已安装状态时，本工具不会删除它的目录或注册表配置。");
                return;
            }

            SetBusy(true, "正在扫描高置信度残留…");
            ResidueReport report = null;
            try
            {
                report = await Task.Run(delegate { return _services.Residue.ScanResidues(_app); });
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            if (error != null)
            {
                SetBusy(false, "扫描残留失败。");
                AppDialogs.Error(this, "扫描失败", error);
                return;
            }
            SetBusy(false, null);
            _scanDone = true;
            _cleaned = false;
            _rows = new List<ResidueRow>();
            if (report != null && report.Items != null)
            {
                for (int i = 0; i < report.Items.Count; i++)
                {
                    _rows.Add(new ResidueRow(report.Items[i]));
                }
            }
            RenderResidues();
            if (_rows.Count == 0)
            {
                _scanStatus.Text = "卸载已完成。未发现可由本工具安全识别的残留。";
            }
            else
            {
                long bytes = report == null ? 0 : report.TotalBytes;
                _scanStatus.Text = "卸载已完成。发现 " + _rows.Count + " 项高置信度残留" +
                    (bytes > 0 ? "（文件约 " + SizeUtil.Format(bytes) + "）" : "") + "，请在第 3 步逐项核对。";
            }
            UpdateButtons();
        }

        private void RenderResidues()
        {
            _residuePanel.Children.Clear();
            if (_rows.Count == 0)
            {
                TextBlock empty = Ui.Text("没有发现可清理的残留项。", 12.5, "MutedBrush", false);
                empty.Margin = new Thickness(0, 6, 0, 6);
                _residuePanel.Children.Add(empty);
                return;
            }
            for (int i = 0; i < _rows.Count; i++)
            {
                ResidueRow row = _rows[i];
                ResidueItem item = row.Item;
                Border border = new Border();
                border.SetResourceReference(Border.BackgroundProperty, "BgBrush");
                border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                border.BorderThickness = new Thickness(1);
                border.CornerRadius = new CornerRadius(6);
                border.Padding = new Thickness(10, 8, 10, 8);
                border.Margin = new Thickness(0, 0, 0, 8);

                Grid grid = new Grid();
                grid.DataContext = row;
                grid.ColumnDefinitions.Add(Ui.Column(new GridLength(28)));
                grid.ColumnDefinitions.Add(Ui.Column(new GridLength(82)));
                grid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
                grid.ColumnDefinitions.Add(Ui.Column(new GridLength(104)));

                CheckBox check = new CheckBox();
                check.VerticalAlignment = VerticalAlignment.Center;
                check.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsSelected")
                {
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });
                check.Click += OnResidueCheckClick;
                grid.Children.Add(check);

                Border badge = Ui.Badge(item.IsRegistry ? "注册表" : "文件", item.IsRegistry ? "YellowBrush" : "AccentBrush", "BgBrush");
                badge.HorizontalAlignment = HorizontalAlignment.Left;
                badge.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(badge, 1);
                grid.Children.Add(badge);

                StackPanel info = new StackPanel();
                TextBlock path = Ui.Text(item.Path, 12, "TextBrush", true);
                path.TextTrimming = TextTrimming.CharacterEllipsis;
                path.ToolTip = item.Path;
                info.Children.Add(path);
                TextBlock detail = Ui.Text(item.Kind + " · " + item.Detail, 11, "MutedBrush", false);
                detail.Margin = new Thickness(0, 3, 0, 0);
                detail.LineHeight = 17;
                info.Children.Add(detail);
                Grid.SetColumn(info, 2);
                grid.Children.Add(info);

                string sizeText = item.IsRegistry
                    ? "HKCU"
                    : SizeUtil.Format(item.Bytes) + (item.FileCount > 0 ? " · " + item.FileCount + " 个文件" : "");
                TextBlock size = Ui.Text(sizeText, 11.5, "MutedBrush", false);
                size.VerticalAlignment = VerticalAlignment.Center;
                size.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(size, 3);
                grid.Children.Add(size);

                border.Child = grid;
                _residuePanel.Children.Add(border);
            }
        }

        private void OnResidueCheckClick(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(UpdateSelectionSummary));
        }

        private void OnSelectAllClick(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < _rows.Count; i++) _rows[i].IsSelected = true;
            UpdateSelectionSummary();
        }

        private void OnClearSelectionClick(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < _rows.Count; i++) _rows[i].IsSelected = false;
            UpdateSelectionSummary();
        }

        private async void OnCleanClick(object sender, RoutedEventArgs e)
        {
            if (_busy || !_scanDone || _cleaned) return;
            List<ResidueItem> selected = new List<ResidueItem>();
            int registryCount = 0;
            int fileCount = 0;
            long bytes = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (!_rows[i].IsSelected) continue;
                selected.Add(_rows[i].Item);
                if (_rows[i].Item.IsRegistry) registryCount++;
                else
                {
                    fileCount++;
                    bytes += _rows[i].Item.Bytes;
                }
            }
            if (selected.Count == 0)
            {
                AppDialogs.Info(this, "没有选中残留", "请先勾选要清理的残留项。");
                return;
            }
            DeleteStrategy strategy = DeleteStrategy.Backup;
            string message =
                "将清理以下残留：\n\n" +
                "• 文件/目录 " + fileCount + " 项" + (bytes > 0 ? "，约 " + SizeUtil.Format(bytes) : "") +
                (fileCount > 0 ? "：请选择删除方式；" : "；") + "\n" +
                "• 当前用户 HKCU 注册表项 " + registryCount + " 个：始终先通过 reg export 备份到日志目录，再删除。\n\n" +
                "不会处理 HKLM 注册表项、共享组件、用户文档、图纸或其他软件目录。\n\n" +
                "是否继续？";
            bool confirmed;
            if (fileCount > 0)
            {
                confirmed = AppDialogs.ConfirmDelete(this, "清理所选残留", message, "清理残留", true, out strategy);
            }
            else
            {
                confirmed = AppDialogs.Confirm(this, "清理所选残留", message, "清理残留", true);
            }
            if (!confirmed) return;

            SetBusy(true, "正在清理所选残留…");
            CleanResidueResult result = null;
            string fatal = null;
            try
            {
                ResidueItem[] captured = selected.ToArray();
                result = await Task.Run(delegate
                {
                    return _services.Residue.CleanResidues(_app, captured, delegate(string progressText)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_busy && !string.IsNullOrEmpty(progressText)) _scanStatus.Text = progressText;
                        }));
                    }, strategy);
                });
            }
            catch (Exception ex)
            {
                fatal = ex.Message;
            }
            if (fatal != null)
            {
                SetBusy(false, "清理残留失败。");
                AppDialogs.Error(this, "清理失败", fatal);
                return;
            }
            _cleaned = result != null && result.Failed == 0 && !result.Canceled;
            SetBusy(false, null);
            _scanStatus.Text = _cleaned ? "残留清理完成。" : "残留清理已执行，但存在失败项或已取消，请查看结果。";
            UpdateButtons();
            AppDialogs.Info(this, "残留清理结果", BuildResultText(result, strategy));
        }

        private static string BuildResultText(CleanResidueResult result, DeleteStrategy strategy)
        {
            if (result == null) return "没有返回清理结果。";
            StringBuilder text = new StringBuilder();
            if (result.DeletedFiles > 0)
            {
                if (strategy == DeleteStrategy.Direct)
                {
                    text.AppendLine("已直接删除：约 " + SizeUtil.Format(result.BytesDeleted) + "，涉及 " + result.DeletedFiles + " 个文件");
                }
                else
                {
                    text.AppendLine("已备份并删除：约 " + SizeUtil.Format(result.BytesRecycled) + "，涉及 " + result.DeletedFiles + " 个文件");
                }
            }
            text.AppendLine("已删除 HKCU 注册表键（删除前已 reg export 备份）：" + result.DeletedRegistryKeys + " 个");
            text.AppendLine("失败：" + result.Failed + " 项" + (result.Canceled ? " · 已取消" : ""));
            int shown = 0;
            for (int i = 0; i < result.Messages.Count && shown < 8; i++)
            {
                string line = result.Messages[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                text.AppendLine("· " + line);
                shown++;
            }
            if (result.Messages.Count > shown) text.AppendLine("· ……");
            if (result.FailureSummaries.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("失败详情：");
                for (int i = 0; i < result.FailureSummaries.Count && i < 6; i++)
                {
                    text.AppendLine("· " + result.FailureSummaries[i]);
                }
                if (result.FailureSummaries.Count > 6) text.AppendLine("· ……");
            }
            return text.ToString();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                AppDialogs.Info(this, "请稍候", "当前操作尚未完成，请等待完成后再关闭窗口。");
                return;
            }
            base.OnClosing(e);
        }
    }
}

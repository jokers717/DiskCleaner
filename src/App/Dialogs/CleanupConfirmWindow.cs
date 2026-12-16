using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class CleanupConfirmWindow : Window
    {
        public bool Confirmed { get; private set; }
        public DeleteStrategy Strategy { get; private set; }

        private readonly CheckBox _ackC;
        private readonly CheckBox _ackRisk;
        private readonly CheckBox _ackSystem;
        private readonly CheckBox _ackChat;
        private readonly Button _confirmButton;
        private readonly TextBlock _strategyNote;
        private readonly string _backupRoot;

        public CleanupConfirmWindow(Window owner, IList<CleanupItem> items, string backupRoot)
        {
            if (items == null) throw new ArgumentNullException("items");
            Title = "确认清理";
            Width = 660;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 760;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) Owner = owner;
            SetResourceReference(BackgroundProperty, "BgBrush");

            bool needC = false;
            bool needRisk = false;
            bool needSystem = false;
            bool needChat = false;
            bool hasFileItems = false;
            long totalBytes = 0;
            int totalFiles = 0;
            for (int i = 0; i < items.Count; i++)
            {
                CleanupItem item = items[i];
                totalBytes += item.Kind == RuleKind.Files ? item.SelectedBytes : item.Bytes;
                totalFiles += item.Kind == RuleKind.Files ? item.SelectedCount : 1;
                if (item.Kind == RuleKind.System) needSystem = true;
                else
                {
                    hasFileItems = true;
                    if (item.Risk == RiskLevel.Confirm) needRisk = true;
                }
                if (item.RequiresCheckConfirmation) needChat = true;
                if (item.Rule == null || item.Rule.Targets == null) continue;
                for (int t = 0; t < item.Rule.Targets.Count; t++)
                {
                    if (PathService.GetDriveLetter(item.Rule.Targets[t].Root) == 'C') needC = true;
                }
            }

            Grid outer = new Grid();
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Star)));
            outer.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));

            StackPanel content = new StackPanel();
            content.Margin = new Thickness(24, 22, 24, 10);
            content.Children.Add(Ui.Text("确认清理", 20, "TextBrush", true));
            TextBlock summary = Ui.Text(
                "即将清理 " + items.Count + " 项，预计释放 " + SizeUtil.Format(totalBytes) + "（" + totalFiles + " 个条目）。请先核对清理范围。",
                13, "TextBrush", false);
            summary.Margin = new Thickness(0, 8, 0, 14);
            content.Children.Add(summary);

            Strategy = AppSettings.DefaultDeleteStrategy;
            _backupRoot = backupRoot;
            _strategyNote = null;
            if (hasFileItems)
            {
                StackPanel modePanel = new StackPanel();
                modePanel.Margin = new Thickness(0, 0, 0, 14);
                modePanel.Children.Add(Ui.Text("删除方式", 12.5, "MutedBrush", false));
                WrapPanel modeRow = new WrapPanel();
                modeRow.Margin = new Thickness(0, 6, 0, 0);
                RadioButton direct = new RadioButton();
                Style modeStyle = Ui.Style("PillRadio");
                if (modeStyle != null) direct.Style = modeStyle;
                direct.GroupName = "cleanupDeleteStrategy";
                direct.Content = "直接删除";
                direct.IsChecked = Strategy == DeleteStrategy.Direct;
                modeRow.Children.Add(direct);
                RadioButton backup = new RadioButton();
                if (modeStyle != null) backup.Style = modeStyle;
                backup.GroupName = "cleanupDeleteStrategy";
                backup.Content = "备份后删除";
                backup.IsChecked = Strategy == DeleteStrategy.Backup;
                modeRow.Children.Add(backup);
                modePanel.Children.Add(modeRow);
                _strategyNote = Ui.Text("", 11.5, "MutedBrush", false);
                _strategyNote.Margin = new Thickness(0, 7, 0, 0);
                _strategyNote.TextWrapping = TextWrapping.Wrap;
                modePanel.Children.Add(_strategyNote);
                direct.Checked += delegate
                {
                    Strategy = DeleteStrategy.Direct;
                    UpdateStrategyNote();
                };
                backup.Checked += delegate
                {
                    Strategy = DeleteStrategy.Backup;
                    UpdateStrategyNote();
                };
                content.Children.Add(modePanel);
            }

            Border listCard = new Border();
            Style cardStyle = Ui.Style("CardBorder");
            if (cardStyle != null) listCard.Style = cardStyle;
            listCard.Padding = new Thickness(14, 10, 14, 10);
            StackPanel itemPanel = new StackPanel();
            for (int i = 0; i < items.Count; i++)
            {
                CleanupItem item = items[i];
                Grid row = new Grid();
                row.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
                row.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));
                row.Margin = new Thickness(0, i == 0 ? 0 : 8, 0, 0);

                StackPanel left = new StackPanel();
                TextBlock name = Ui.Text(item.Name, 13, "TextBrush", true);
                left.Children.Add(name);
                string rootText = item.Kind == RuleKind.System ? "系统级操作，不走文件备份" : "文件清理项目";
                if (item.Rule != null && item.Rule.Targets != null && item.Rule.Targets.Count > 0)
                {
                    List<string> roots = new List<string>();
                    for (int t = 0; t < item.Rule.Targets.Count; t++)
                    {
                        if (!string.IsNullOrWhiteSpace(item.Rule.Targets[t].Root)) roots.Add(item.Rule.Targets[t].Root);
                    }
                    if (roots.Count > 0) rootText = string.Join("；", roots.ToArray());
                }
                TextBlock root = Ui.Text(rootText, 11.5, "MutedBrush", false);
                root.Margin = new Thickness(0, 3, 0, 0);
                left.Children.Add(root);
                if (item.Kind == RuleKind.Files)
                {
                    TextBlock selectedInfo = Ui.Text(
                        "已选 " + item.SelectedCount + " 个文件，共 " + item.FileCount + " 个",
                        11.5, "MutedBrush", false);
                    selectedInfo.Margin = new Thickness(0, 3, 0, 0);
                    left.Children.Add(selectedInfo);
                }
                if (!string.IsNullOrEmpty(item.CheckWarning))
                {
                    TextBlock warning = Ui.Text(item.CheckWarning, 11.5, "YellowBrush", false);
                    warning.Margin = new Thickness(0, 3, 0, 0);
                    left.Children.Add(warning);
                }
                row.Children.Add(left);

                long shownBytes = item.Kind == RuleKind.Files ? item.SelectedBytes : item.Bytes;
                TextBlock bytes = Ui.Text(SizeUtil.Format(shownBytes), 13, item.IsConfirm ? "YellowBrush" : "GreenBrush", true);
                bytes.Margin = new Thickness(12, 0, 0, 0);
                bytes.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetColumn(bytes, 1);
                row.Children.Add(bytes);
                itemPanel.Children.Add(row);
            }
            listCard.Child = itemPanel;
            content.Children.Add(listCard);

            if (needC || needRisk || needSystem || needChat)
            {
                TextBlock warningTitle = Ui.Text("安全确认", 13, "YellowBrush", true);
                warningTitle.Margin = new Thickness(0, 16, 0, 6);
                content.Children.Add(warningTitle);
            }

            _ackC = null;
            if (needC)
            {
                _ackC = new CheckBox();
                _ackC.Content = "我确认清理 C 盘中的所选项目，并了解系统保护目录、用户个人文件夹不会被规则引擎触碰";
                _ackC.Margin = new Thickness(0, 0, 0, 5);
                _ackC.Checked += delegate { UpdateConfirmState(); };
                _ackC.Unchecked += delegate { UpdateConfirmState(); };
                content.Children.Add(_ackC);
            }

            _ackRisk = null;
            if (needRisk)
            {
                _ackRisk = new CheckBox();
                _ackRisk.Content = "我已核对“需确认清理项”的范围，并理解可能带来的影响";
                _ackRisk.Margin = new Thickness(0, 0, 0, 5);
                _ackRisk.Checked += delegate { UpdateConfirmState(); };
                _ackRisk.Unchecked += delegate { UpdateConfirmState(); };
                content.Children.Add(_ackRisk);
            }

            _ackChat = null;
            if (needChat)
            {
                _ackChat = new CheckBox();
                _ackChat.Content = "我已核对聊天缓存、聊天文件或接收文件的范围，并了解所选删除方式及其后果";
                _ackChat.Margin = new Thickness(0, 0, 0, 5);
                _ackChat.Checked += delegate { UpdateConfirmState(); };
                _ackChat.Unchecked += delegate { UpdateConfirmState(); };
                content.Children.Add(_ackChat);
            }

            _ackSystem = null;
            if (needSystem)
            {
                _ackSystem = new CheckBox();
                _ackSystem.Content = "我了解所选系统级操作的影响，并已阅读上面的后果说明；执行后可能无法恢复";
                _ackSystem.Margin = new Thickness(0, 0, 0, 5);
                _ackSystem.Checked += delegate { UpdateConfirmState(); };
                _ackSystem.Unchecked += delegate { UpdateConfirmState(); };
                content.Children.Add(_ackSystem);
            }

            TextBlock note = Ui.Text("", 11.5, "MutedBrush", false);
            note.Margin = new Thickness(0, 14, 0, 0);
            note.TextWrapping = TextWrapping.Wrap;
            content.Children.Add(note);
            _strategyNote = _strategyNote ?? note;
            UpdateStrategyNote();

            ScrollViewer scroll = Ui.Scroll(content);
            outer.Children.Add(scroll);

            StackPanel footer = new StackPanel();
            footer.Orientation = Orientation.Horizontal;
            footer.HorizontalAlignment = HorizontalAlignment.Right;
            footer.Margin = new Thickness(24, 8, 24, 20);

            Button cancel = Ui.Button("取消", "SecondaryButton", null);
            cancel.MinWidth = 88;
            cancel.Click += delegate { Confirmed = false; DialogResult = false; };
            footer.Children.Add(cancel);

            _confirmButton = Ui.Button("确认清理", "DangerButton", null);
            _confirmButton.MinWidth = 104;
            _confirmButton.Margin = new Thickness(10, 0, 0, 0);
            _confirmButton.Click += delegate { Confirmed = true; DialogResult = true; };
            footer.Children.Add(_confirmButton);

            Grid.SetRow(footer, 1);
            outer.Children.Add(footer);
            Content = outer;

            UpdateConfirmState();
        }

        private void UpdateStrategyNote()
        {
            if (_strategyNote == null) return;
            if (Strategy == DeleteStrategy.Direct)
            {
                _strategyNote.Text = "文件类项目会直接删除，不会创建备份，删除后无法恢复。系统级操作不走备份；清理日志会记录操作结果与原始路径。";
                return;
            }
            string backupNote = string.IsNullOrEmpty(_backupRoot)
                ? "文件类项目删除前会先进入磁盘清理器备份目录（可在设置中打开备份文件夹找回）。"
                : "文件类项目删除前会先备份到：" + _backupRoot + "（可在“设置 → 打开备份目录”中找回）。";
            _strategyNote.Text = backupNote + "备份默认保留 " + AppSettings.BackupRetentionDays +
                " 天。系统级操作不走备份；清理日志会记录操作结果与原始路径。";
        }

        private void UpdateConfirmState()
        {
            bool ready = true;
            if (_ackC != null && _ackC.IsChecked != true) ready = false;
            if (_ackRisk != null && _ackRisk.IsChecked != true) ready = false;
            if (_ackSystem != null && _ackSystem.IsChecked != true) ready = false;
            if (_ackChat != null && _ackChat.IsChecked != true) ready = false;
            if (_confirmButton != null) _confirmButton.IsEnabled = ready;
        }
    }
}

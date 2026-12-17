using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public enum SettingsSaveFailureChoice
    {
        RevertUnsaved,
        RestartAsAdmin,
        Stay
    }

    public enum StartupElevationChoice
    {
        ContinueStandard,
        RestartAsAdmin
    }

    public static class AppDialogs
    {
        public static Window OwnerOrMain(Window owner)
        {
            if (owner != null) return owner;
            if (Application.Current != null) return Application.Current.MainWindow;
            return null;
        }

        public static void Info(Window owner, string title, string message)
        {
            MessageWindow window = new MessageWindow(OwnerOrMain(owner), title, message, false, "知道了", "取消", false);
            window.ShowDialog();
        }

        public static void Error(Window owner, string title, string message)
        {
            MessageWindow window = new MessageWindow(OwnerOrMain(owner), title, message, false, "关闭", "取消", false);
            window.ShowDialog();
        }

        public static bool Confirm(Window owner, string title, string message, string confirmText)
        {
            return Confirm(owner, title, message, confirmText, false);
        }

        public static bool Confirm(Window owner, string title, string message, string confirmText, bool danger)
        {
            MessageWindow window = new MessageWindow(OwnerOrMain(owner), title, message, true, confirmText, "取消", danger);
            bool? result = window.ShowDialog();
            return result == true && window.Confirmed;
        }

        public static bool ConfirmDelete(Window owner, string title, string message, string confirmText, bool danger, out DeleteStrategy strategy)
        {
            MessageWindow window = new MessageWindow(OwnerOrMain(owner), title, message, true, confirmText, "取消", danger,
                true, AppSettings.DefaultDeleteStrategy);
            bool? result = window.ShowDialog();
            strategy = window.Strategy;
            return result == true && window.Confirmed;
        }

        public static SettingsSaveFailureChoice ShowSettingsSaveFailure(Window owner, string detail, bool permissionDenied)
        {
            SettingsSaveFailureWindow window = new SettingsSaveFailureWindow(OwnerOrMain(owner), detail, permissionDenied);
            window.ShowDialog();
            return window.Choice;
        }

        public static StartupElevationChoice ShowStartupElevation(Window owner)
        {
            StartupElevationWindow window = new StartupElevationWindow(OwnerOrMain(owner));
            window.ShowDialog();
            return window.Choice;
        }

        public static void OpenLocation(Window owner, string path)
        {
            string error;
            if (!ShellService.OpenLocation(path, out error))
            {
                Info(owner, "无法打开原始位置", "原始路径：\n" + path + "\n\n" + (string.IsNullOrEmpty(error) ? "路径可能已被删除或当前不可访问。" : error));
            }
        }

        public static void ShowCleanupLocations(Window owner, CleanupItem item)
        {
            if (item == null) return;
            if (item.Rule != null && item.Rule.Kind == RuleKind.RecycleBin)
            {
                string recycleError;
                if (!ShellService.OpenRecycleBin(out recycleError))
                {
                    Info(owner, "无法打开系统回收站", (string.IsNullOrEmpty(recycleError) ? "系统未能打开回收站。" : recycleError)
                        + "\n\nWindows 的回收站是系统虚拟文件夹，不是普通磁盘目录；各磁盘被删除的文件统一显示在这里。");
                }
                return;
            }
            List<PathListRow> rows = new List<PathListRow>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (item.Roots != null)
            {
                for (int i = 0; i < item.Roots.Count; i++)
                {
                    RootSummary root = item.Roots[i];
                    if (string.IsNullOrWhiteSpace(root.Path) || !seen.Add(root.Path)) continue;
                    PathListRow row = new PathListRow();
                    row.Path = root.Path;
                    row.Detail = root.Exists
                        ? "预计可清理 " + SizeUtil.Format(root.Bytes) + " · " + root.FileCount + " 个文件"
                        : "该位置当前不存在或无法访问";
                    rows.Add(row);
                }
            }
            if (rows.Count == 0 && item.Rule != null && item.Rule.Targets != null)
            {
                for (int i = 0; i < item.Rule.Targets.Count; i++)
                {
                    CleanupTarget target = item.Rule.Targets[i];
                    if (string.IsNullOrWhiteSpace(target.Root) || !seen.Add(target.Root)) continue;
                    PathListRow row = new PathListRow();
                    row.Path = target.Root;
                    row.Detail = string.IsNullOrEmpty(target.Label) ? "规则原始位置（尚未扫描到文件）" : target.Label;
                    rows.Add(row);
                }
            }
            if (rows.Count == 0)
            {
                Info(owner, "没有可定位的位置", "当前清理项没有配置原始位置，或尚未扫描到任何文件。");
                return;
            }
            if (rows.Count == 1)
            {
                OpenLocation(owner, rows[0].Path);
                return;
            }
            PathListWindow window = new PathListWindow(OwnerOrMain(owner), "清理项原始位置", item.Name + " · 共 " + rows.Count + " 个位置", rows);
            window.ShowDialog();
        }
    }

    public class MessageWindow : Window
    {
        public bool Confirmed { get; private set; }
        public DeleteStrategy Strategy { get; private set; }

        public MessageWindow(Window owner, string title, string message, bool showCancel, string confirmText, string cancelText, bool danger)
            : this(owner, title, message, showCancel, confirmText, cancelText, danger, false, DeleteStrategy.Direct)
        {
        }

        public MessageWindow(Window owner, string title, string message, bool showCancel, string confirmText, string cancelText, bool danger,
            bool showDeleteMode, DeleteStrategy defaultStrategy)
        {
            Strategy = defaultStrategy;
            Title = title;
            Width = 520;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) Owner = owner;
            SetResourceReference(BackgroundProperty, "SurfaceBrush");

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(24);

            TextBlock heading = Ui.Text(title, 18, "TextBrush", true);
            heading.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(heading);

            TextBlock body = Ui.Text(message, 13, "TextBrush", false);
            body.LineHeight = 22;
            body.Margin = new Thickness(0, 0, 0, 22);
            root.Children.Add(body);

            if (showDeleteMode)
            {
                StackPanel modePanel = new StackPanel();
                modePanel.Margin = new Thickness(0, 0, 0, 18);
                modePanel.Children.Add(Ui.Text("删除方式", 12.5, "MutedBrush", false));
                WrapPanel modeRow = new WrapPanel();
                modeRow.Margin = new Thickness(0, 7, 0, 0);
                RadioButton direct = new RadioButton();
                Style pillStyle = Ui.Style("PillRadio");
                if (pillStyle != null) direct.Style = pillStyle;
                direct.GroupName = "DeleteStrategy";
                direct.Content = "直接删除";
                direct.IsChecked = defaultStrategy == DeleteStrategy.Direct;
                modeRow.Children.Add(direct);
                RadioButton backup = new RadioButton();
                if (pillStyle != null) backup.Style = pillStyle;
                backup.GroupName = "DeleteStrategy";
                backup.Content = "备份后删除";
                backup.IsChecked = defaultStrategy == DeleteStrategy.Backup;
                modeRow.Children.Add(backup);
                modePanel.Children.Add(modeRow);
                TextBlock hint = Ui.Text(defaultStrategy == DeleteStrategy.Direct
                    ? "直接删除不会创建备份，删除后无法恢复。"
                    : "备份后删除会先复制到磁盘清理器备份文件夹，可在“设置 → 打开备份目录”中找回。",
                    11.5, "MutedBrush", false);
                hint.Margin = new Thickness(0, 8, 0, 0);
                hint.TextWrapping = TextWrapping.Wrap;
                modePanel.Children.Add(hint);
                direct.Checked += delegate
                {
                    Strategy = DeleteStrategy.Direct;
                    hint.Text = "直接删除不会创建备份，删除后无法恢复。";
                };
                backup.Checked += delegate
                {
                    Strategy = DeleteStrategy.Backup;
                    hint.Text = "备份后删除会先复制到磁盘清理器备份文件夹，可在“设置 → 打开备份目录”中找回。";
                };
                root.Children.Add(modePanel);
            }

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;

            Button confirmButton = Ui.Button(confirmText, danger ? "DangerButton" : "PrimaryButton", null);
            confirmButton.IsDefault = true;
            confirmButton.MinWidth = 88;
            confirmButton.Click += delegate {
                Confirmed = true; DialogResult = true; };
            buttons.Children.Add(confirmButton);

            if (showCancel)
            {
                Button cancelButton = Ui.Button(cancelText, "SecondaryButton", null);
                cancelButton.IsCancel = true;
                cancelButton.MinWidth = 88;
                cancelButton.Margin = new Thickness(0, 0, 10, 0);
                cancelButton.Click += delegate {
                    Confirmed = false; DialogResult = false; };
                buttons.Children.Insert(0, cancelButton);
            }

            root.Children.Add(buttons);
            Content = root;
        }
    }

    public class StartupElevationWindow : Window
    {
        public StartupElevationChoice Choice { get; private set; }

        public StartupElevationWindow(Window owner)
        {
            Choice = StartupElevationChoice.ContinueStandard;
            Title = "是否以管理员身份运行磁盘清理器？";
            Width = 600;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) Owner = owner;
            SetResourceReference(BackgroundProperty, "SurfaceBrush");

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(26);

            TextBlock heading = Ui.Text("是否以管理员身份运行磁盘清理器？", 18, "TextBrush", true);
            heading.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(heading);

            TextBlock why = Ui.Text(
                "部分清理和扫描功能需要管理员权限：受保护的 Windows 缓存、ProgramData 与其他用户配置目录，以及 HKLM 中的卸载信息，在标准权限下可能无法读取或处理。",
                13, "TextBrush", false);
            why.LineHeight = 22;
            why.TextWrapping = TextWrapping.Wrap;
            root.Children.Add(why);

            TextBlock choices = Ui.Text(
                "点击“以管理员身份重启”后，Windows 会显示 UAC 确认窗口，同意后会以管理员身份重新打开磁盘清理器。",
                13, "TextBrush", false);
            choices.LineHeight = 22;
            choices.TextWrapping = TextWrapping.Wrap;
            choices.Margin = new Thickness(0, 10, 0, 12);
            root.Children.Add(choices);

            TextBlock note = Ui.Text("即使以管理员身份运行，程序仍只处理规则声明的路径并执行同样的安全校验。", 11.5, "MutedBrush", false);
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 0, 0, 20);
            root.Children.Add(note);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;

            Button standardButton = Ui.Button("以标准权限继续", "SecondaryButton", null);
            standardButton.IsCancel = true;
            standardButton.MinWidth = 120;
            AutomationProperties.SetAutomationId(standardButton, "StartupElevation_StandardButton");
            standardButton.Click += delegate
            {
                Choice = StartupElevationChoice.ContinueStandard;
                DialogResult = false;
            };
            buttons.Children.Add(standardButton);

            Button elevateButton = Ui.Button("以管理员身份重启", "PrimaryButton", null);
            elevateButton.IsDefault = true;
            elevateButton.MinWidth = 140;
            elevateButton.Margin = new Thickness(10, 0, 0, 0);
            AutomationProperties.SetAutomationId(elevateButton, "StartupElevation_ElevateButton");
            elevateButton.Click += delegate
            {
                Choice = StartupElevationChoice.RestartAsAdmin;
                DialogResult = true;
            };
            buttons.Children.Add(elevateButton);

            root.Children.Add(buttons);
            Content = root;
        }
    }

    public class SettingsSaveFailureWindow : Window
    {
        public SettingsSaveFailureChoice Choice { get; private set; }

        public SettingsSaveFailureWindow(Window owner, string detail, bool permissionDenied)
        {
            Choice = SettingsSaveFailureChoice.Stay;
            Title = permissionDenied ? "权限不足，无法保存设置" : "无法保存设置";
            Width = 580;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) Owner = owner;
            SetResourceReference(BackgroundProperty, "SurfaceBrush");

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(24);

            TextBlock heading = Ui.Text(Title, 18, "TextBrush", true);
            heading.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(heading);

            string message = permissionDenied
                ? "无法保存设置：权限不足。\n\n请关闭本程序后，右键选择“以管理员身份运行”重新启动磁盘清理器。\n\n本次在设置页所做的更改尚未保存。点击“恢复刚才的更改”可以撤销未保存的改动并继续使用软件；点击“取消”会留在设置页，本次更改仍保留在界面中。"
                : "保存设置时发生错误，本次更改尚未保存。\n\n点击“恢复刚才的更改”可以撤销未保存的改动并继续使用软件；点击“取消”会留在设置页，本次更改仍保留在界面中。";
            TextBlock body = Ui.Text(message, 13, "TextBrush", false);
            body.LineHeight = 22;
            body.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(body);

            if (!string.IsNullOrWhiteSpace(detail))
            {
                TextBlock detailText = Ui.Text("错误详情：" + detail, 11.5, "MutedBrush", false);
                detailText.LineHeight = 18;
                detailText.Margin = new Thickness(0, 0, 0, 16);
                root.Children.Add(detailText);
            }

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 6, 0, 0);

            Button stayButton = Ui.Button("取消", "SecondaryButton", null);
            stayButton.IsCancel = true;
            stayButton.MinWidth = 88;
            AutomationProperties.SetAutomationId(stayButton, "SettingsSaveFailure_StayButton");
            stayButton.Click += delegate
            {
                Choice = SettingsSaveFailureChoice.Stay;
                DialogResult = false;
            };
            buttons.Children.Add(stayButton);

            if (permissionDenied)
            {
                Button restartButton = Ui.Button("以管理员身份重启", "SecondaryButton", null);
                restartButton.MinWidth = 132;
                restartButton.Margin = new Thickness(10, 0, 0, 0);
                AutomationProperties.SetAutomationId(restartButton, "SettingsSaveFailure_RestartButton");
                restartButton.Click += delegate
                {
                    Choice = SettingsSaveFailureChoice.RestartAsAdmin;
                    DialogResult = true;
                };
                buttons.Children.Add(restartButton);
            }

            Button revertButton = Ui.Button("恢复刚才的更改", "PrimaryButton", null);
            revertButton.IsDefault = true;
            revertButton.MinWidth = 132;
            revertButton.Margin = new Thickness(10, 0, 0, 0);
            AutomationProperties.SetAutomationId(revertButton, "SettingsSaveFailure_RevertButton");
            revertButton.Click += delegate
            {
                Choice = SettingsSaveFailureChoice.RevertUnsaved;
                DialogResult = true;
            };
            buttons.Children.Add(revertButton);

            root.Children.Add(buttons);
            Content = root;
        }
    }

    public class PathListRow
    {
        public string Path { get; set; }
        public string Detail { get; set; }
    }

    public class PathListWindow : Window
    {
        public PathListWindow(Window owner, string title, string subtitle, IList<PathListRow> rows)
        {
            Title = title;
            Width = 720;
            Height = 520;
            MinWidth = 600;
            MinHeight = 380;
            ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) Owner = owner;
            SetResourceReference(BackgroundProperty, "BgBrush");

            Grid grid = new Grid();
            grid.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));
            grid.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Star)));
            grid.RowDefinitions.Add(Ui.Row(new GridLength(1, GridUnitType.Auto)));

            StackPanel header = new StackPanel();
            header.Margin = new Thickness(24, 22, 24, 12);
            header.Children.Add(Ui.Text(title, 20, "TextBrush", true));
            TextBlock sub = Ui.Text(subtitle, 12, "MutedBrush", false);
            sub.Margin = new Thickness(0, 5, 0, 0);
            header.Children.Add(sub);
            grid.Children.Add(header);

            StackPanel list = new StackPanel();
            list.Margin = new Thickness(24, 0, 24, 12);
            for (int i = 0; i < rows.Count; i++)
            {
                PathListRow row = rows[i];
                Border card = new Border();
                Style style = Ui.Style("CardBorder");
                if (style != null) card.Style = style;
                card.Padding = new Thickness(14, 12, 14, 12);
                card.Margin = new Thickness(0, 0, 0, 10);

                Grid rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
                rowGrid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Auto)));

                StackPanel textPanel = new StackPanel();
                TextBlock pathText = Ui.Text(row.Path, 12.5, "TextBrush", false);
                pathText.TextWrapping = TextWrapping.Wrap;
                pathText.FontFamily = new FontFamily("Consolas");
                textPanel.Children.Add(pathText);
                TextBlock detail = Ui.Text(row.Detail, 12, "MutedBrush", false);
                detail.Margin = new Thickness(0, 4, 0, 0);
                textPanel.Children.Add(detail);
                rowGrid.Children.Add(textPanel);

                string capturedPath = row.Path;
                Button open = Ui.Button("在资源管理器中打开", "SecondaryButton", null);
                open.MinWidth = 132;
                open.Margin = new Thickness(14, 0, 0, 0);
                open.VerticalAlignment = VerticalAlignment.Center;
                open.Click += delegate { AppDialogs.OpenLocation(this, capturedPath); };
                Grid.SetColumn(open, 1);
                rowGrid.Children.Add(open);

                card.Child = rowGrid;
                list.Children.Add(card);
            }

            ScrollViewer scroll = Ui.Scroll(list);
            Grid.SetRow(scroll, 1);
            grid.Children.Add(scroll);

            StackPanel footer = new StackPanel();
            footer.Margin = new Thickness(24, 8, 24, 20);
            footer.HorizontalAlignment = HorizontalAlignment.Right;
            Button close = Ui.Button("关闭", "PrimaryButton", null);
            close.MinWidth = 88;
            close.Click += delegate { Close(); };
            footer.Children.Add(close);
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            Content = grid;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public static class ReleaseNotesUi
    {
        public static void ShowAfterUpdateIfNeeded(Window owner)
        {
            Version currentVersion = AppInfo.Version;
            string currentText = UpdateService.VersionLabel(currentVersion);
            string previousText = (AppSettings.LastRunVersion ?? string.Empty).Trim();
            Version previousVersion = null;
            if (previousText.Length > 0)
            {
                try { previousVersion = UpdateService.ParseVersion(previousText); }
                catch { previousVersion = null; }
            }
            bool shouldShow = AppSettings.ExistedBeforeLoad
                && (previousVersion == null || previousVersion < currentVersion);

            AppSettings.LastRunVersion = currentText;
            string saveError;
            AppSettings.Save(out saveError);
            if (!shouldShow) return;

            string error;
            List<ReleaseNoteEntry> all = ReleaseNotesCatalog.Load(AppInfo.AppDirectory, out error);
            List<ReleaseNoteEntry> selected;
            if (previousVersion != null)
            {
                selected = ReleaseNotesCatalog.SelectRange(all, previousVersion, currentVersion);
            }
            else
            {
                selected = new List<ReleaseNoteEntry>();
                ReleaseNoteEntry currentEntry = ReleaseNotesCatalog.Find(all, currentVersion);
                if (currentEntry != null) selected.Add(currentEntry);
            }
            if (selected.Count == 0)
            {
                ReleaseNoteEntry fallback = BuildFallback(currentVersion);
                if (fallback != null) selected.Add(fallback);
            }
            if (selected.Count == 0) return;

            ReleaseNotesWindow window = new ReleaseNotesWindow(owner, selected, false, currentVersion);
            window.ShowDialog();
        }

        public static void ShowHistory(Window owner)
        {
            string error;
            List<ReleaseNoteEntry> entries = ReleaseNotesCatalog.Load(AppInfo.AppDirectory, out error);
            if (entries.Count == 0)
            {
                AppDialogs.Info(owner, "版本更新内容", string.IsNullOrEmpty(error) ? "暂无版本更新内容记录。" : error);
                return;
            }
            ReleaseNotesWindow window = new ReleaseNotesWindow(owner, entries, true, AppInfo.Version);
            window.ShowDialog();
        }

        private static ReleaseNoteEntry BuildFallback(Version version)
        {
            string notes = string.Empty;
            try
            {
                string path = Path.Combine(AppInfo.AppDirectory, UpdateService.DefaultManifestName);
                if (File.Exists(path))
                {
                    UpdatePackageInfo manifest = UpdateService.ParseManifest(File.ReadAllText(path), path);
                    if (manifest != null && manifest.Version == version) notes = manifest.Notes ?? string.Empty;
                }
            }
            catch
            {
            }
            notes = notes.Trim();
            if (notes.Length == 0)
            {
                notes = "已完成更新，当前版本为 " + UpdateService.VersionLabel(version) + "。未找到本次版本的详细更新说明。";
            }
            return ReleaseNotesCatalog.CreateFallback(version, notes);
        }
    }

    public sealed class ReleaseNotesWindow : Window
    {
        private readonly List<ReleaseNoteEntry> _entries;
        private readonly bool _historyMode;
        private readonly Version _currentVersion;
        private readonly StackPanel _notesHost = new StackPanel();
        private string _selectedVersionText;

        public ReleaseNotesWindow(Window owner, List<ReleaseNoteEntry> entries, bool historyMode, Version currentVersion)
        {
            _entries = entries ?? new List<ReleaseNoteEntry>();
            _historyMode = historyMode;
            _currentVersion = currentVersion;
            Title = historyMode
                ? "版本更新内容 · " + AppInfo.ProductName
                : "更新完成 · " + AppInfo.ProductName + " " + AppInfo.VersionLabel;
            if (owner != null) Owner = owner;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 680;
            MinHeight = 280;
            MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 80);
            ShowInTaskbar = false;
            SetResourceReference(BackgroundProperty, "BgBrush");
            Content = BuildContent();
        }

        private FrameworkElement BuildContent()
        {
            StackPanel root = new StackPanel();
            root.Margin = new Thickness(24, 22, 24, 20);
            if (_historyMode)
            {
                root.Children.Add(Ui.PageHeader("各版本更新内容", "选择版本查看该版本的具体更新内容。"));
                WrapPanel versions = new WrapPanel();
                versions.Margin = new Thickness(0, 0, 0, 12);
                ReleaseNoteEntry initial = null;
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_currentVersion != null && _entries[i].Version == _currentVersion)
                    {
                        initial = _entries[i];
                        break;
                    }
                }
                if (initial == null && _entries.Count > 0) initial = _entries[0];
                RadioButton initialRadio = null;
                for (int i = 0; i < _entries.Count; i++)
                {
                    ReleaseNoteEntry entry = _entries[i];
                    RadioButton radio = new RadioButton();
                    Style style = Ui.Style("PillRadio");
                    if (style != null) radio.Style = style;
                    radio.GroupName = "releaseNotesVersion";
                    radio.Content = entry.DisplayVersion;
                    radio.Tag = entry.VersionText;
                    AutomationProperties.SetAutomationId(radio, "ReleaseNotesVersion_" + entry.VersionText);
                    radio.Checked += OnVersionChecked;
                    versions.Children.Add(radio);
                    if (entry == initial) initialRadio = radio;
                }
                root.Children.Add(versions);
                if (initial != null) _selectedVersionText = initial.VersionText;
                if (initialRadio != null) initialRadio.IsChecked = true;
            }
            else
            {
                root.Children.Add(Ui.PageHeader("更新完成",
                    "已更新到 " + AppInfo.VersionLabel + "。本次版本更新内容如下："));
            }

            Border card = Ui.Card(_notesHost, 16);
            card.Margin = new Thickness(0, 0, 0, 14);
            root.Children.Add(card);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            Button close = Ui.Button(_historyMode ? "关闭" : "我知道了", "PrimaryButton", OnCloseClick);
            close.IsDefault = true;
            close.MinWidth = 104;
            AutomationProperties.SetAutomationId(close, _historyMode ? "ReleaseNotesClose" : "ReleaseNotesAcknowledge");
            buttons.Children.Add(close);
            root.Children.Add(buttons);

            if (!_historyMode)
            {
                _notesHost.Children.Clear();
                for (int i = 0; i < _entries.Count; i++)
                {
                    AddEntry(_entries[i], i > 0);
                }
            }
            else if (_selectedVersionText != null)
            {
                RenderSelectedVersion(_selectedVersionText);
            }
            return Ui.Scroll(root);
        }

        private void OnVersionChecked(object sender, RoutedEventArgs e)
        {
            RadioButton radio = sender as RadioButton;
            if (radio == null) return;
            string versionText = radio.Tag as string;
            if (versionText == null) return;
            _selectedVersionText = versionText;
            RenderSelectedVersion(versionText);
        }

        private void RenderSelectedVersion(string versionText)
        {
            if (_notesHost == null) return;
            _notesHost.Children.Clear();
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].VersionText, versionText, StringComparison.OrdinalIgnoreCase))
                {
                    AddEntry(_entries[i], false);
                    return;
                }
            }
            _notesHost.Children.Add(Ui.Text("该版本没有记录更新内容。", 12.5, "MutedBrush", false));
        }

        private void AddEntry(ReleaseNoteEntry entry, bool addDivider)
        {
            if (entry == null) return;
            if (addDivider)
            {
                Border divider = new Border();
                divider.Height = 1;
                Ui.UseResource(divider, Border.BackgroundProperty, "BorderBrush");
                divider.Margin = new Thickness(0, 16, 0, 14);
                _notesHost.Children.Add(divider);
            }
            bool isCurrent = _currentVersion != null && entry.Version != null && entry.Version == _currentVersion;
            TextBlock heading = Ui.Text(entry.DisplayHeading + (isCurrent ? "（当前版本）" : ""),
                14.5, "TextBrush", true);
            _notesHost.Children.Add(heading);
            string date = (entry.Date ?? string.Empty).Trim();
            if (date.Length > 0)
            {
                TextBlock dateText = Ui.Text(date, 11.5, "MutedBrush", false);
                dateText.Margin = new Thickness(0, 3, 0, 0);
                _notesHost.Children.Add(dateText);
            }
            string summary = (entry.Summary ?? string.Empty).Trim();
            if (summary.Length > 0)
            {
                TextBlock summaryText = Ui.Text(summary, 12.5, "TextBrush", true);
                summaryText.LineHeight = 20;
                summaryText.Margin = new Thickness(0, 8, 0, 0);
                _notesHost.Children.Add(summaryText);
            }
            bool hasItems = false;
            if (entry.Items != null)
            {
                for (int i = 0; i < entry.Items.Count; i++)
                {
                    string item = (entry.Items[i] ?? string.Empty).Trim();
                    if (item.Length == 0) continue;
                    hasItems = true;
                    AddBullet(item);
                }
            }
            if (summary.Length == 0 && !hasItems)
            {
                TextBlock empty = Ui.Text("该版本没有记录详细更新内容。", 12.5, "MutedBrush", false);
                empty.Margin = new Thickness(0, 6, 0, 0);
                _notesHost.Children.Add(empty);
            }
        }

        private void AddBullet(string text)
        {
            Grid row = new Grid();
            row.Margin = new Thickness(0, 6, 0, 0);
            row.ColumnDefinitions.Add(Ui.Column(new GridLength(16)));
            row.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            TextBlock bullet = Ui.Text("•", 12.5, "AccentBrush", true);
            bullet.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(bullet);
            TextBlock label = Ui.Text(text, 12.5, "TextBrush", false);
            label.LineHeight = 20;
            label.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            _notesHost.Children.Add(row);
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}

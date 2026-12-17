using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public sealed class UpdateCheckSummary
    {
        public List<UpdateCheckResult> Results { get; set; }
        public List<string> Errors { get; set; }
        public UpdateCheckResult Selected { get; set; }

        public bool AnySucceeded
        {
            get { return Results != null && Results.Count > 0; }
        }
    }

    public static class UpdateUi
    {
        public static UpdateCheckResult Check(string input)
        {
            return UpdateSourceResolver.Check(input, AppInfo.Version, AppInfo.AppDirectory);
        }

        public static List<UpdateSourceDefinition> GetFixedUpdateSources()
        {
            string error;
            List<UpdateSourceDefinition> configured = UpdateSourceCatalog.Load(AppInfo.AppDirectory, out error);
            List<UpdateSourceDefinition> fallback = UpdateSourceCatalog.CreateFallback();
            List<UpdateSourceDefinition> sources = new List<UpdateSourceDefinition>();
            UpdateSourceDefinition github = UpdateSourceCatalog.FindEnabledByType(configured, "github_release");
            if (github == null) github = UpdateSourceCatalog.FindEnabledByType(fallback, "github_release");
            UpdateSourceDefinition quark = UpdateSourceCatalog.FindEnabledByType(configured, "quark_share");
            if (quark == null) quark = UpdateSourceCatalog.FindEnabledByType(fallback, "quark_share");
            if (github != null) sources.Add(github);
            if (quark != null) sources.Add(quark);
            return sources;
        }

        public static UpdateSourceDefinition MatchFixedSource(List<UpdateSourceDefinition> sources, string input)
        {
            if (sources == null || sources.Count == 0) return null;
            string value = (input ?? string.Empty).Trim();
            if (value.Length == 0) return sources[0];
            for (int i = 0; i < sources.Count; i++)
            {
                UpdateSourceDefinition source = sources[i];
                if (string.Equals((source.Url ?? string.Empty).Trim(), value, StringComparison.OrdinalIgnoreCase)) return source;
                if (string.Equals((source.Id ?? string.Empty).Trim(), value, StringComparison.OrdinalIgnoreCase)) return source;
            }
            return null;
        }

        public static UpdateCheckSummary CheckAll()
        {
            UpdateCheckSummary summary = new UpdateCheckSummary();
            summary.Results = new List<UpdateCheckResult>();
            summary.Errors = new List<string>();
            List<UpdateSourceDefinition> fixedSources = GetFixedUpdateSources();
            List<string> inputs = new List<string>();
            for (int i = 0; i < fixedSources.Count; i++)
            {
                inputs.Add(fixedSources[i].Url);
            }
            string preferred = (AppSettings.UpdateSource ?? string.Empty).Trim();
            UpdateSourceDefinition preferredFixed = MatchFixedSource(fixedSources, preferred);
            if (preferred.Length > 0 && preferredFixed == null) inputs.Add(preferred);
            string preferredForSelection = preferred.Length == 0
                ? (fixedSources.Count > 0 ? fixedSources[0].Url : string.Empty)
                : preferred;

            List<Task<UpdateCheckResult>> tasks = new List<Task<UpdateCheckResult>>();
            for (int i = 0; i < inputs.Count; i++)
            {
                string captured = inputs[i];
                tasks.Add(Task.Run(() => Check(captured)));
            }

            for (int i = 0; i < inputs.Count; i++)
            {
                try
                {
                    summary.Results.Add(tasks[i].Result);
                }
                catch (Exception ex)
                {
                    string detail = ex.Message;
                    AggregateException aggregate = ex as AggregateException;
                    if (aggregate != null)
                    {
                        aggregate = aggregate.Flatten();
                        if (aggregate.InnerExceptions.Count > 0) detail = aggregate.InnerExceptions[0].Message;
                    }
                    UpdateSourceDefinition matched = MatchFixedSource(fixedSources, inputs[i]);
                    string label = matched != null && !string.IsNullOrEmpty(matched.Name)
                        ? matched.Name
                        : "自定义更新源";
                    summary.Errors.Add(label + "：" + detail);
                }
            }
            summary.Selected = UpdateCheckSelection.SelectBest(summary.Results, preferredForSelection);
            return summary;
        }

        public static void ShowFound(Window owner, UpdateCheckResult result)
        {
            UpdateWindow window = new UpdateWindow(owner, result);
            window.ShowDialog();
        }
    }

    public sealed class UpdateWindow : Window
    {
        private readonly UpdatePackageInfo _package;
        private readonly QuarkClientInfo _quarkClient;
        private Button _installButton;
        private TextBlock _status;
        private bool _busy;

        public UpdateWindow(Window owner, UpdateCheckResult result)
        {
            if (result == null || result.Package == null) throw new ArgumentNullException("result");
            _package = result.Package;
            if (QuarkClientService.IsQuarkShareUrl(_package.SourceLink))
            {
                _quarkClient = QuarkClientService.FindClient();
            }
            Title = "发现新版本 · " + AppInfo.ProductName + " v" + _package.VersionText;
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 680;
            SetResourceReference(BackgroundProperty, "BgBrush");
            Content = BuildContent();
        }

        private FrameworkElement BuildContent()
        {
            StackPanel panel = new StackPanel();
            panel.Margin = new Thickness(24, 22, 24, 22);
            panel.Children.Add(Ui.PageHeader("发现新版本 v" + _package.VersionText,
                "当前版本 " + AppInfo.VersionLabel + "。"));

            string notes = (_package.Notes ?? string.Empty).Trim();
            if (notes.Length > 1800) notes = notes.Substring(0, 1800) + "…";
            string sourceLink = _package.SourceLink ?? string.Empty;
            bool useQuarkClient = _quarkClient != null;

            StackPanel info = new StackPanel();
            if (useQuarkClient)
            {
                TextBlock clientNote = Ui.Text(
                    "已检测到本机" + _quarkClient.DisplayName + "，更新时会直接在客户端中打开更新分享页。",
                    12, "MutedBrush", false);
                clientNote.TextWrapping = TextWrapping.Wrap;
                clientNote.Margin = new Thickness(0, 0, 0, 4);
                info.Children.Add(clientNote);
            }
            if (notes.Length > 0)
            {
                TextBlock note = Ui.Text("更新说明：\n" + notes, 12, "MutedBrush", false);
                note.TextWrapping = TextWrapping.Wrap;
                note.LineHeight = 18;
                info.Children.Add(note);
            }

            if (!_package.DownloadAvailable)
            {
                TextBlock warning = Ui.Text(
                    "\n程序内无法自动下载更新包。请打开更新链接手动下载新版本。",
                    12, "YellowBrush", false);
                warning.TextWrapping = TextWrapping.Wrap;
                warning.Margin = new Thickness(0, 10, 0, 0);
                info.Children.Add(warning);
            }
            else if (string.IsNullOrEmpty(_package.Sha256) && !useQuarkClient)
            {
                TextBlock warning = Ui.Text(
                    "\n本次更新包未提供完整性校验信息，程序会在安装前检查压缩包结构。",
                    11.5, "YellowBrush", false);
                warning.TextWrapping = TextWrapping.Wrap;
                info.Children.Add(warning);
            }

            if (IsHttpLink(sourceLink))
            {
                StackPanel links = new StackPanel();
                links.Orientation = Orientation.Horizontal;
                links.Margin = new Thickness(0, 12, 0, 0);
                Button open = Ui.Button(useQuarkClient ? "在" + _quarkClient.DisplayName + "中打开" : "打开下载页", "SecondaryButton", OnOpenLinkClick);
                links.Children.Add(open);
                Button copy = Ui.Button("复制链接", "SecondaryButton", OnCopyLinkClick);
                copy.Margin = new Thickness(8, 0, 0, 0);
                links.Children.Add(copy);
                info.Children.Add(links);
            }
            Border card = Ui.Card(info, 16);
            card.Margin = new Thickness(0, 0, 0, 14);
            panel.Children.Add(card);

            _status = Ui.Text("", 12, "MutedBrush", false);
            _status.TextWrapping = TextWrapping.Wrap;
            _status.Margin = new Thickness(0, 0, 0, 12);
            panel.Children.Add(_status);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            Button later = Ui.Button("稍后再说", "SecondaryButton", OnLaterClick);
            buttons.Children.Add(later);
            if (_package.DownloadAvailable && !string.IsNullOrEmpty(_package.ResolvedPackageSource))
            {
                _installButton = Ui.Button(useQuarkClient ? "用" + _quarkClient.DisplayName + "更新" : "立即更新", "PrimaryButton", OnInstallClick);
                _installButton.Margin = new Thickness(8, 0, 0, 0);
                _installButton.MinWidth = 100;
                buttons.Children.Add(_installButton);
            }
            else if (IsHttpLink(_package.SourceLink))
            {
                Button open = Ui.Button(useQuarkClient ? "用" + _quarkClient.DisplayName + "打开" : "打开下载页", "PrimaryButton", OnOpenLinkClick);
                open.Margin = new Thickness(8, 0, 0, 0);
                open.MinWidth = 100;
                buttons.Children.Add(open);
            }
            panel.Children.Add(buttons);
            return Ui.Scroll(panel);
        }

        private static bool IsHttpLink(string value)
        {
            return !string.IsNullOrEmpty(value)
                && (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        }

        private void OnLaterClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnOpenLinkClick(object sender, RoutedEventArgs e)
        {
            bool usedClient;
            string clientName;
            string error;
            if (!QuarkClientService.OpenUpdateLink(_package.SourceLink, out usedClient, out clientName, out error))
            {
                AppDialogs.Error(this, "无法打开更新链接", error ?? "未找到可用的浏览器或夸克客户端。");
                return;
            }
            Ui.UseResource(_status, TextBlock.ForegroundProperty, "GreenBrush");
            if (usedClient)
            {
                _status.Text = "已在" + (clientName ?? "夸克") + "中打开更新分享页，请在客户端中下载新版本。";
            }
            else
            {
                _status.Text = "已在默认浏览器中打开更新链接，请在浏览器中下载新版本。";
            }
        }

        private void OnCopyLinkClick(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(_package.SourceLink ?? string.Empty);
                Ui.UseResource(_status, TextBlock.ForegroundProperty, "GreenBrush");
                _status.Text = "已复制更新链接，可在浏览器或夸克网盘中打开。";
            }
            catch (Exception ex)
            {
                AppDialogs.Error(this, "复制失败", ex.Message);
            }
        }

        private async void OnInstallClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            if (TryOpenInLocalQuarkClient()) return;
            _busy = true;
            if (_installButton != null) _installButton.IsEnabled = false;
            Ui.UseResource(_status, TextBlock.ForegroundProperty, "MutedBrush");
            _status.Text = "正在下载更新包…";
            try
            {
                UpdatePackageInfo package = _package;
                string staging = await Task.Run(() => UpdateService.PrepareUpdate(package, AppInfo.AppDirectory, null));
                if (!AppDialogs.Confirm(this, "安装更新",
                    "更新包已下载到暂存目录：v" + package.VersionText + "。\n\n点击“立即更新”后程序会退出，更新器会替换程序文件并自动重新启动。",
                    "立即更新", false))
                {
                    _status.Text = "已取消安装更新，更新包保留在暂存目录。";
                    return;
                }
                string error;
                if (!UpdateService.LaunchApplyUpdate(package, staging, AppInfo.AppDirectory, Process.GetCurrentProcess().Id, out error))
                {
                    throw new InvalidOperationException("无法启动更新器：" + (error ?? "未知错误"));
                }
                Ui.UseResource(_status, TextBlock.ForegroundProperty, "GreenBrush");
                _status.Text = "更新器已启动，正在退出程序…";
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                Ui.UseResource(_status, TextBlock.ForegroundProperty, "RedBrush");
                _status.Text = "更新失败：" + ex.Message;
                AppDialogs.Error(this, "更新失败", ex.Message);
            }
            finally
            {
                _busy = false;
                if (_installButton != null) _installButton.IsEnabled = true;
            }
        }

        private bool TryOpenInLocalQuarkClient()
        {
            if (_package == null || !QuarkClientService.IsQuarkShareUrl(_package.SourceLink)) return false;
            QuarkClientInfo client = QuarkClientService.FindClient();
            if (client == null) return false;
            string error;
            if (QuarkClientService.StartShare(client, _package.SourceLink, out error))
            {
                Ui.UseResource(_status, TextBlock.ForegroundProperty, "GreenBrush");
                _status.Text = "已在" + client.DisplayName + "中打开更新分享页，请在客户端中下载新版本。";
                return true;
            }
            string browserError;
            if (ShellService.OpenUrl(_package.SourceLink, out browserError))
            {
                Ui.UseResource(_status, TextBlock.ForegroundProperty, "YellowBrush");
                _status.Text = "无法启动" + client.DisplayName + "，已改用默认浏览器打开更新分享页。";
                return true;
            }
            Ui.UseResource(_status, TextBlock.ForegroundProperty, "RedBrush");
            _status.Text = "无法打开更新链接：" + (browserError ?? error ?? "未知错误");
            AppDialogs.Error(this, "无法打开更新链接", browserError ?? error ?? "未找到可用的浏览器或夸克客户端。");
            return true;
        }
    }
}

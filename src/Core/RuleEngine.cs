using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    public class RuleEngine
    {
        private readonly PathService _paths;
        private readonly WeChatQqRuleProvider _weChatProvider;
        private readonly AppJunkRuleProvider _appJunkProvider;
        private List<CleanupRule> _allRules;

        public RuleEngine(PathService paths)
        {
            _paths = paths;
            _weChatProvider = new WeChatQqRuleProvider(paths);
            _appJunkProvider = new AppJunkRuleProvider(paths);
        }

        public List<CleanupRule> BuildAllRules()
        {
            if (_allRules != null) return _allRules;
            List<CleanupRule> rules = new List<CleanupRule>();

            List<CleanupTarget> nvidia = new List<CleanupTarget>();
            AddTargetIfExists(nvidia, Path.Combine(_paths.LocalAppData, "NVIDIA", "DXCache"));
            AddTargetIfExists(nvidia, Path.Combine(_paths.LocalAppData, "NVIDIA", "GLCache"));
            AddTargetIfExists(nvidia, Path.Combine(_paths.LocalAppData, "NVIDIA", "ComputeCache"));
            AddTargetIfExists(nvidia, Path.Combine(_paths.LocalAppData, "NVIDIA Corporation", "NV_Cache"));
            AddRuleIfTargets(rules, "nvidia", "NVIDIA缓存", "清理 NVIDIA 着色器与图形驱动缓存，不影响驱动与游戏存档；下次运行会自动重建。",
                "系统", "\uE7FC", "#4DA3FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, nvidia);

            List<CleanupTarget> temp = new List<CleanupTarget>();
            AddTargetIfExists(temp, _paths.TempPath, null, true, 7);
            AddRuleIfTargets(rules, "temp", "临时文件", "清理超过 7 天的用户临时文件，正在使用、安装包和文档类文件会自动跳过。",
                "系统", "\uE74D", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, temp);

            List<CleanupTarget> edge = new List<CleanupTarget>();
            string edgeData = Path.Combine(_paths.LocalAppData, "Microsoft", "Edge", "User Data");
            BuildChromiumTargets(edge, edgeData);
            AddRuleIfTargets(rules, "edge", "Edge浏览器缓存", "清理 Edge 网页缓存、代码缓存与 GPU 缓存，不会退出账号或删除收藏夹。",
                "浏览器", "\uE774", "#4DA3FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, edge);

            List<CleanupTarget> chrome = new List<CleanupTarget>();
            string chromeData = Path.Combine(_paths.LocalAppData, "Google", "Chrome", "User Data");
            BuildChromiumTargets(chrome, chromeData);
            AddRuleIfTargets(rules, "chrome", "Chrome浏览器缓存", "清理 Chrome 网页缓存、代码缓存与 GPU 缓存，不会删除收藏夹或密码。",
                "浏览器", "\uE774", "#FFB454", RiskLevel.Safe, DeleteMode.Permanent, false, null, chrome);

            List<CleanupTarget> wps = new List<CleanupTarget>();
            string wpsRoot = Path.Combine(_paths.RoamingAppData, "Kingsoft", "office6");
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "cache"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "clscache"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "mediacache"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "log"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "photo", "cache"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "pdf", "temp"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "wps-cdisk-cleaner", "cache"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "wps-cdisk-cleaner", "temp"));
            AddTargetIfExists(wps, Path.Combine(wpsRoot, "wps-cdisk-cleaner", "userlog"));
            AddRuleIfTargets(rules, "wps", "WPS缓存", "仅清理 WPS 缓存、缩略图缓存与日志，不碰 templates、备份和云文档；建议先退出 WPS。",
                "WPS", "\uE7C3", "#FF8E5E", RiskLevel.Safe, DeleteMode.Permanent, false, null, wps);

            List<CleanupTarget> lenovoStore = new List<CleanupTarget>();
            string storeRoot = Path.Combine(_paths.LocalAppData, "Lenovo", "LeAppStore");
            AddTargetIfExists(lenovoStore, Path.Combine(storeRoot, "LStoreSoftsCache"));
            AddTargetIfExists(lenovoStore, Path.Combine(storeRoot, "MsgCache"));
            AddTargetIfExists(lenovoStore, Path.Combine(storeRoot, "storecache"));
            AddTargetIfExists(lenovoStore, Path.Combine(_paths.LocalAppData, "Lenovo", "LeAppStore_tempwork"), null, true, 1);
            AddRuleIfTargets(rules, "lenovo_store", "联想应用商店缓存", "清理联想应用商店下载/页面缓存与一天前的临时文件，不影响已安装应用。",
                "Lenovo", "\uE719", "#B18CFF", RiskLevel.Safe, DeleteMode.Permanent, false, null, lenovoStore);

            List<CleanupTarget> lenovoBrowser = new List<CleanupTarget>();
            BuildChromiumTargets(lenovoBrowser, Path.Combine(_paths.LocalAppData, "Lenovo", "SLBrowser", "User Data"));
            AddRuleIfTargets(rules, "lenovo_browser", "联想浏览器缓存", "清理联想浏览器网页、代码与 GPU 缓存，不删除收藏夹、历史记录与账号。",
                "Lenovo", "\uE774", "#4ADE80", RiskLevel.Safe, DeleteMode.Permanent, false, null, lenovoBrowser);

            List<CleanupTarget> lenovoManager = new List<CleanupTarget>();
            AddTargetIfExists(lenovoManager, Path.Combine(_paths.LocalAppData, "Lenovo", "devicecenter", "cefcache"));
            AddRuleIfTargets(rules, "lenovo_manager", "联想电脑管家缓存", "清理联想电脑管家内置页面缓存，不影响驱动、防护与已安装应用。",
                "Lenovo", "\uE713", "#8FA7C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, lenovoManager);

            List<CleanupTarget> steam = new List<CleanupTarget>();
            AddTargetIfExists(steam, Path.Combine(_paths.LocalAppData, "Steam", "htmlcache"));
            AddRuleIfTargets(rules, "steam", "Steam缓存", "清理 Steam 客户端内置网页缓存，不影响游戏文件、下载与账号。",
                "Steam", "\uE7FC", "#4DA3FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, steam);

            List<CleanupTarget> d3d = new List<CleanupTarget>();
            AddTargetIfExists(d3d, Path.Combine(_paths.LocalAppData, "D3DSCache"));
            AddRuleIfTargets(rules, "d3d", "DirectX缓存", "清理 DirectX 着色器缓存，显卡驱动会在需要时自动重建。",
                "系统", "\uE7FC", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, d3d);

            List<CleanupTarget> thumbnail = new List<CleanupTarget>();
            AddTargetIfExists(thumbnail, Path.Combine(_paths.LocalAppData, "Microsoft", "Windows", "Explorer"),
                new string[] { "thumbcache_*.db" }, false, 0, null, true);
            AddRuleIfTargets(rules, "thumbnail", "缩略图缓存", "清理资源管理器缩略图缓存 thumbcache_*.db（会自动重建），被占用的文件会自动跳过。",
                "系统", "\uE91B", "#FFB454", RiskLevel.Safe, DeleteMode.Permanent, false, null, thumbnail);

            List<CleanupTarget> inet = new List<CleanupTarget>();
            AddTargetIfExists(inet, Path.Combine(_paths.LocalAppData, "Microsoft", "Windows", "INetCache"));
            AddRuleIfTargets(rules, "inetcache", "Internet 缓存", "清理系统 Internet 缓存（INetCache），不影响已安装更新与系统文件。",
                "系统", "\uE774", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, inet);

            List<CleanupTarget> netease = new List<CleanupTarget>();
            string neteaseRoot = Path.Combine(_paths.LocalAppData, "Netease", "CloudMusic");
            AddTargetIfExists(netease, Path.Combine(neteaseRoot, "Cache"));
            AddTargetIfExists(netease, Path.Combine(neteaseRoot, "Temp"));
            AddTargetIfExists(netease, Path.Combine(neteaseRoot, "TempD"));
            AddRuleIfTargets(rules, "netease", "网易云音乐缓存（需确认）", "网易云音乐缓存可能包含离线播放内容或草稿，删除前可在确认窗口选择直接删除或备份后删除，请确认后清理。",
                "网易云", "\uE8D6", "#FF6B7A", RiskLevel.Confirm, DeleteMode.Recycle, false, null, netease);

            string windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            List<CleanupTarget> windowsTemp = new List<CleanupTarget>();
            AddTargetIfExists(windowsTemp, Path.Combine(windowsDirectory, "Temp"), null, true, 7);
            AddRuleIfTargets(rules, "windows_temp", "Windows 临时文件", "清理 Windows 系统临时目录中超过 7 天的旧文件；正在使用、系统保护及安装包类文件会跳过。",
                "系统", "\uE74D", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, windowsTemp);

            List<CleanupTarget> windowsUpdate = new List<CleanupTarget>();
            AddTargetIfExists(windowsUpdate, Path.Combine(windowsDirectory, "SoftwareDistribution", "Download"),
                null, true, 1, null, true);
            AddRuleIfTargets(rules, "windows_update", "Windows 更新下载缓存", "清理 Windows 更新已下载的安装包和临时文件，至少保留 1 天；系统需要时会重新下载。",
                "系统", "\uE896", "#4DA3FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, windowsUpdate);

            List<CleanupTarget> windowsLogs = new List<CleanupTarget>();
            AddTargetIfExists(windowsLogs, Path.Combine(windowsDirectory, "Logs"),
                new string[] { "*.log", "*.etl" }, true, 3);
            AddTargetIfExists(windowsLogs, Path.Combine(windowsDirectory, "SoftwareDistribution", "Logs"),
                new string[] { "*.log" }, true, 3);
            AddRuleIfTargets(rules, "windows_logs", "Windows 更新与系统日志", "清理超过 3 天的 Windows 系统日志和更新日志，不删除配置、注册表或程序文件。",
                "系统", "\uE7BA", "#8FA7C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, windowsLogs);

            List<CleanupTarget> crashReports = new List<CleanupTarget>();
            AddTargetIfExists(crashReports, Path.Combine(windowsDirectory, "Minidump"), new string[] { "*.dmp" }, true, 0);
            AddTargetIfExists(crashReports, Path.Combine(_paths.LocalAppData, "CrashDumps"),
                new string[] { "*.dmp" }, true, 0);
            AddTargetIfExists(crashReports, Path.Combine(_paths.LocalAppData, "Microsoft", "Windows", "WER", "ReportArchive"),
                null, true, 7, null, true);
            AddTargetIfExists(crashReports, Path.Combine(_paths.LocalAppData, "Microsoft", "Windows", "WER", "ReportQueue"),
                null, true, 7, null, true);
            AddRuleIfTargets(rules, "crash_reports", "错误报告与崩溃转储（需确认）", "清理 Windows 错误报告、WER 错误归档和崩溃转储 *.dmp；这些内容可能包含故障现场信息，默认不勾选。",
                "系统", "\uE783", "#FFB454", RiskLevel.Confirm, DeleteMode.Permanent, false, null, crashReports);

            rules.Add(BuildSystemRule("system_hibernate", "休眠文件", "关闭 Windows 休眠并删除 hiberfil.sys。会同时影响“快速启动”；完成后如需恢复休眠，请在管理员终端运行 powercfg /hibernate on。",
                SystemCleanupService.HibernateAction, "\uE708", "#FFB454",
                "高后果操作：将关闭休眠并删除 hiberfil.sys，系统的快速启动/休眠功能会失效；程序不会直接删除该文件，而是调用 powercfg /hibernate off。"));
            rules.Add(BuildSystemRule("system_restore", "系统还原点与卷影副本", "删除 C 盘全部系统还原点和卷影副本。删除后无法通过还原点恢复系统，历史文件版本也会丢失，请谨慎操作。",
                SystemCleanupService.RestorePointsAction, "\uE777", "#FF6B7A",
                "高后果操作：将删除 C 盘所有系统还原点与卷影副本（vssadmin delete shadows /for=C: /all），删除后无法恢复旧还原点和历史版本。"));

            rules.AddRange(_weChatProvider.BuildRules());
            _allRules = rules;
            return _allRules;
        }

        public List<CleanupRule> BuildRulesForDrive(char drive)
        {
            char letter = char.ToUpperInvariant(drive);
            List<CleanupRule> results = new List<CleanupRule>();
            List<CleanupRule> all = BuildAllRules();
            for (int i = 0; i < all.Count; i++)
            {
                CleanupRule rule = all[i];
                if (rule.Id == "wechat_safe" || rule.Id == "wechat_media" || rule.Id == "qq_safe" || rule.Id == "qq_media") continue;
                if (rule.Kind == RuleKind.RecycleBin) continue;
                if (rule.Kind == RuleKind.System)
                {
                    if (letter == 'C') results.Add(rule.CloneWithTargets(new List<CleanupTarget>()));
                    continue;
                }
                List<CleanupTarget> targets = new List<CleanupTarget>();
                for (int t = 0; t < rule.Targets.Count; t++)
                {
                    if (PathService.GetDriveLetter(rule.Targets[t].Root) == letter)
                    {
                        targets.Add(rule.Targets[t]);
                    }
                }
                if (targets.Count == 0) continue;
                results.Add(rule.CloneWithTargets(targets));
            }
            if (letter == 'C') results.AddRange(_appJunkProvider.BuildRulesForDrive(letter));
            else results.AddRange(_appJunkProvider.BuildPerAppRulesForDrive(letter));
            // 疑似卸载残留：只对 C 盘 AppData 做保守推断，默认不勾选，提醒复核。
            if (letter == 'C') results.AddRange(new OrphanResidueRuleProvider(_paths).BuildForDrive(letter));
            return results;
        }

        public List<CleanupRule> BuildWeChatRules()
        {
            List<CleanupRule> results = new List<CleanupRule>();
            List<CleanupRule> all = BuildAllRules();
            for (int i = 0; i < all.Count; i++)
            {
                string category = all[i].Category;
                if (string.Equals(category, "微信", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(category, "QQ", StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(all[i]);
                }
            }
            return results;
        }

        public static CleanupRule BuildRecycleBinRule(char drive)
        {
            char letter = char.ToUpperInvariant(drive);
            string root = PathService.GetDriveRoot(letter);
            CleanupRule rule = new CleanupRule();
            rule.Id = "recycle_" + letter;
            rule.Name = "回收站（" + letter + "盘）";
            rule.Description = "清空该盘在 Windows 系统回收站中的内容，清空后无法恢复；清空前需要手动确认并输入确认文字。";
            rule.Category = "回收站";
            rule.Glyph = "\uE74D";
            rule.AccentColor = "#FFB454";
            rule.Risk = RiskLevel.Confirm;
            rule.Kind = RuleKind.RecycleBin;
            rule.DeleteMode = DeleteMode.Recycle;
            rule.RequiresCheckConfirmation = false;
            CleanupTarget target = new CleanupTarget();
            target.Root = root;
            target.Label = "回收站";
            target.Recursive = false;
            rule.Targets.Add(target);
            return rule;
        }

        private static void AddRuleIfTargets(List<CleanupRule> rules, string id, string name, string description, string category,
            string glyph, string accent, RiskLevel risk, DeleteMode mode, bool requiresCheck, string warning, List<CleanupTarget> targets)
        {
            if (targets.Count == 0) return;
            CleanupRule rule = new CleanupRule();
            rule.Id = id;
            rule.Name = name;
            rule.Description = description;
            rule.Category = category;
            rule.Glyph = glyph;
            rule.AccentColor = accent;
            rule.Risk = risk;
            rule.Kind = RuleKind.Files;
            rule.DeleteMode = mode;
            rule.RequiresCheckConfirmation = requiresCheck;
            rule.CheckWarning = warning;
            rule.Targets = targets;
            rules.Add(rule);
        }

        private static CleanupRule BuildSystemRule(string id, string name, string description, string action, string glyph,
            string accent, string warning)
        {
            CleanupRule rule = new CleanupRule();
            rule.Id = id;
            rule.Name = name;
            rule.Description = description;
            rule.Category = "系统";
            rule.Glyph = glyph;
            rule.AccentColor = accent;
            rule.Risk = RiskLevel.Confirm;
            rule.Kind = RuleKind.System;
            rule.DeleteMode = DeleteMode.Permanent;
            rule.RequiresCheckConfirmation = true;
            rule.CheckWarning = warning;
            rule.SystemAction = action;
            return rule;
        }

        private static void AddTargetIfExists(List<CleanupTarget> targets, string path)
        {
            AddTargetIfExists(targets, path, null, true, 0);
        }

        private static void AddTargetIfExists(List<CleanupTarget> targets, string path, string[] patterns, bool recursive, int minAgeDays,
            string[] excludePatterns = null, bool allowPackageFiles = false)
        {
            string normalized = PathService.NormalizePath(path);
            if (normalized.Length == 0 || !Directory.Exists(normalized)) return;
            for (int i = 0; i < targets.Count; i++)
            {
                if (string.Equals(targets[i].Root, normalized, StringComparison.OrdinalIgnoreCase)) return;
            }
            CleanupTarget target = new CleanupTarget();
            target.Root = normalized;
            target.IncludePatterns = patterns;
            target.ExcludePatterns = excludePatterns;
            target.Recursive = recursive;
            target.MinAgeDays = minAgeDays;
            target.AllowPackageFiles = allowPackageFiles;
            targets.Add(target);
        }

        private static void BuildChromiumTargets(List<CleanupTarget> targets, string userDataRoot)
        {
            string root = PathService.NormalizePath(userDataRoot);
            if (root.Length == 0 || !Directory.Exists(root)) return;
            string[] topLevelCaches = new string[]
            {
                "ShaderCache", "GrShaderCache", "GraphiteDawnCache", "DawnGraphiteCache", "DawnWebGPUCache",
                "component_crx_cache", "extensions_crx_cache"
            };
            for (int i = 0; i < topLevelCaches.Length; i++) AddTargetIfExists(targets, Path.Combine(root, topLevelCaches[i]));

            string[] cacheFolders = new string[]
            {
                "Cache", "Code Cache", "GPUCache", "Media Cache", "Service Worker",
                "GrShaderCache", "GraphiteDawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "DawnCache"
            };
            string[] profiles;
            try { profiles = Directory.GetDirectories(root); }
            catch { return; }
            for (int p = 0; p < profiles.Length; p++)
            {
                string profile = profiles[p];
                if (SafetyGuard.IsReparseOrPlaceholder(profile)) continue;
                string profileName = Path.GetFileName(profile);
                if (string.Equals(profileName, "Crashpad", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(profileName, "BrowserMetrics", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(profileName, "ShaderCache", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(profileName, "GrShaderCache", StringComparison.OrdinalIgnoreCase)) continue;
                for (int c = 0; c < cacheFolders.Length; c++)
                {
                    AddTargetIfExists(targets, Path.Combine(profile, cacheFolders[c]));
                }
            }
        }
    }
}

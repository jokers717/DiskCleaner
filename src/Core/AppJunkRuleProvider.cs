using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    /// <summary>
    /// 扫描非 C 盘应用安装目录和下载目录中的可再生垃圾：
    /// 旧日志/崩溃转储、应用缓存、系统临时文件，以及超过 30 天的旧安装包和下载残留。
    /// 微信/QQ 数据由 WeChatQqRuleProvider 专门处理，这里会跳过。
    /// </summary>
    public class AppJunkRuleProvider
    {
        private const int MaxDepth = 5;
        private const int MaxDirectoriesPerContainer = 6000;
        private const int MaxTopLevelContainers = 20;

        private static readonly HashSet<string> CacheDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cache", "caches", "code cache", "gpucache", "shadercache", "grshadercache",
            "graphitedawncache", "dawngraphitecache", "dawnwebgpucache", "dawncache",
            "media cache", "service worker", "crashpad", "cefcache", "htmlcache",
            "storecache", "cache2", "cache data", "cacheddata", "cache-data", "disk cache",
            "temp", "tmp", "临时", "临时文件", "缓存",
            "thumbnailcache", "thumbnail cache", "thumbnail_cache", "thumbnails", "thumbcache", "thumbs", "缩略图", "缩略图缓存"
        };

        private static readonly HashSet<string> LogDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "log", "logs", "logfile", "logfiles", "crash", "crashdumps", "crash dump",
            "crash reports", "crashreports", "dumps", "dumpfiles", "userlog", "debug logs",
            "debuglogs", "error logs", "errorlogs", "trace", "traces", "日志"
        };

        private static readonly HashSet<string> SkippedDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wechat", "weixin", "wechat files", "xwechat_files", "wechatwork", "wxwork",
            "tencent", "tencent files", "qq", "qqnt",
            "backup", "backups", "node_modules", ".git", ".vs", "site-packages", "vendor",
            "obj", "bin", "target", "packages", ".venv", "venv", "build", "dist", "workspace"
        };

        private static readonly HashSet<string> TopLevelSkippedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windows", "windows.old", "$recycle.bin", "system volume information", "$winreagent",
            "recovery", "perflogs", "msocache", "config.msi", "program files", "program files (x86)",
            "programdata", "users", "documents and settings", "windowsapps", "xboxgames",
            "steamlibrary", "deliveryoptimization", "onedrive", "onedrivetemp", "temp", "tmp",
            // 游戏目录体量通常很大，里面的 Cache/Temp 多为引擎资源和反作弊数据，
            // 不能按“应用容器”去扫；游戏路径不纳入通用清理规则（含中英文常见游戏目录名与游戏平台）。
            "game", "games", "gamedata", "game data", "game_data", "gamesdata", "游戏", "游戏目录",
            "游戏数据", "游戏文件", "游戏存档", "steam", "steamapps", "epic games", "epicgames",
            "wegame", "battle.net", "riot games", "gog games", "goggames", "minecraft", "我的世界",
            "msdownld.tmp", "$windows.~bt", "$windows.~ws", "backup", "backups", "wechat", "weixin",
            "wechat files", "xwechat_files", "tencent", "tencent files", "qq", "qqnt", ".tmpdiag",
            "log", "logs", "日志"
        };

        private static readonly string[] LogPatterns = new string[]
        {
            "*.log", "*.log.*", "*.txt", "*.dmp", "*.mdmp", "*.etl", "*.out", "*.err",
            "*.trace", "*.stackdump", "*.bak", "*.old"
        };

        // 缓存清理只收明确的缓存/临时/日志类文件名，避免把字体、模型、压缩包等下载素材当成缓存。
        private static readonly string[] CacheFilePatterns = new string[]
        {
            "*.tmp", "*.temp", "*.cache", "*.log", "*.old", "*.bak", "*.dmp", "*.mdmp", "*.etl",
            // 缩略图是能自动重建的派生图片/索引，按文件名明确带 thumb 或“缩略图”才默认勾选。
            "*thumb*.jpg", "*thumb*.jpeg", "*thumb*.png", "*thumb*.gif", "*thumb*.webp", "*thumb*.bmp", "*thumb*.ico",
            "*thumb*.db", "*thumb*.dat", "*thumb*.cache", "*thumb*.tmp", "*thumb*.db-wal", "*thumb*.db-shm",
            "*.thumb", "*.thumbs", "*缩略图*.*"
        };

        private static readonly string[] InstallerPatterns = new string[]
        {
            "*.exe", "*.msi", "*.msix", "*.msixbundle", "*.appx", "*.appxbundle",
            "*.msp", "*.msu", "*.iso", "*.img", "*.cab",
            "*.zip", "*.rar", "*.7z", "*.tar",
            "*.part", "*.crdownload", "*.downloading", "*.quarkdownload",
            "*.xltd", "*.td", "*.aria2", "*.bc!", "*.!qB", "*.tmp"
        };

        // 借鉴 dsh-disk-cleanup 的“更新残留（updater）”识别：更新器目录里往往是下载好的安装包、
        // 补丁或更新缓存。只收安装包/压缩包/未完成下载类文件，且默认不勾选。
        private static readonly HashSet<string> UpdaterDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "updater", "updater-cache", "update-cache", "updates-cache", "update cache", "updater cache",
            "updatecache", "updatercache", "update", "updates", "pending update", "pendingupdate",
            "更新缓存", "更新残留", "更新包"
        };

        private static readonly string[] UpdaterDirectorySuffixes = new string[]
        {
            "-updater", "_updater", " updater", "-update", "_update", " update", "-updates", "_updates", " updates"
        };

        private readonly PathService _paths;

        public AppJunkRuleProvider(PathService paths)
        {
            _paths = paths;
        }

        public List<CleanupRule> BuildRulesForDrive(char drive)
        {
            char letter = char.ToUpperInvariant(drive);
            string root = PathService.GetDriveRoot(letter);
            if (root.Length == 0) return new List<CleanupRule>();

            List<string> containers = new List<string>();
            string[] containerNames = { "应用", "apps", "Apps", "软件", "Software", "Programs" };
            for (int i = 0; i < containerNames.Length; i++)
            {
                string path = Path.Combine(root, containerNames[i]);
                if (Directory.Exists(path) && !Contains(containers, path)) containers.Add(path);
            }

            List<string> downloads = new List<string>();
            string[] downloadNames = new string[]
            {
                "下载", "Download", "Downloads", "downloads", "LeStoreDownload", "BaiduNetdiskDownload",
                "夸克下载", "迅雷下载", "Drivers", "安装包", "Installers", "installers",
                "LenovoSoftstore\\LeStoreDownload", "应用\\下载", "apps\\downloads", "Apps\\downloads",
                "软件\\下载", "QMDownload"
            };
            for (int i = 0; i < downloadNames.Length; i++)
            {
                string path = Path.Combine(root, downloadNames[i]);
                if (Directory.Exists(path) && !Contains(downloads, path)) downloads.Add(path);
            }
            return BuildRulesForDrive(letter.ToString(), containers, downloads, root, letter != 'C');
        }

        /// <summary>
        /// 供 RuleEngine 和单元测试使用：对指定容器/下载目录生成规则。
        /// </summary>
        public List<CleanupRule> BuildRulesForDrive(string driveLabel, IList<string> appContainers, IList<string> installerDirectories)
        {
            return BuildRulesForDrive(driveLabel, appContainers, installerDirectories, null);
        }

        /// <summary>
        /// 同一入口的可测试重载：driveRoot 非空时额外收集磁盘根目录下的临时文件、
        /// 日志目录、Windows 传递优化缓存和 Steam 着色器缓存。
        /// </summary>
        public List<CleanupRule> BuildRulesForDrive(string driveLabel, IList<string> appContainers, IList<string> installerDirectories, string driveRoot)
        {
            return BuildRulesForDrive(driveLabel, appContainers, installerDirectories, driveRoot, false);
        }

        /// <summary>
        /// 非系统盘默认还会把除系统目录、下载目录和受保护目录外的顶层应用目录纳入日志/缓存扫描，
        /// 以覆盖安装在自选目录（如 E:\应用、E:\game、E:\LocalData）中的软件。
        /// </summary>
        public List<CleanupRule> BuildRulesForDrive(string driveLabel, IList<string> appContainers, IList<string> installerDirectories, string driveRoot, bool includeTopLevelDirectories)
        {
            List<CleanupRule> rules = new List<CleanupRule>();
            string suffix = string.IsNullOrEmpty(driveLabel) ? string.Empty : "_" + driveLabel;

            List<string> scanContainers = new List<string>();
            if (appContainers != null)
            {
                for (int i = 0; i < appContainers.Count; i++)
                {
                    if (!Contains(scanContainers, appContainers[i])) scanContainers.Add(appContainers[i]);
                }
            }
            if (includeTopLevelDirectories && !string.IsNullOrEmpty(driveRoot))
            {
                AddTopLevelContainers(driveRoot, scanContainers, installerDirectories);
            }

            List<CleanupTarget> logs = new List<CleanupTarget>();
            List<CleanupTarget> caches = new List<CleanupTarget>();
            List<CleanupTarget> otherCaches = new List<CleanupTarget>();
            List<CleanupTarget> updaterTargets = new List<CleanupTarget>();
            if (scanContainers.Count > 0)
            {
                for (int i = 0; i < scanContainers.Count; i++)
                {
                    CollectTargets(scanContainers[i], logs, caches, otherCaches, updaterTargets);
                }
            }
            if (installerDirectories != null)
            {
                for (int i = 0; i < installerDirectories.Count; i++)
                {
                    CollectTargets(installerDirectories[i], logs, caches, null, null);
                }
            }

            List<CleanupTarget> systemTemp = new List<CleanupTarget>();
            List<CleanupTarget> deliveryOptimization = BuildDeliveryOptimizationTargets(driveRoot);
            if (!string.IsNullOrEmpty(driveRoot))
            {
                AddDriveRootTargets(driveRoot, logs, caches, systemTemp, otherCaches);
            }

            if (logs.Count > 0)
            {
                rules.Add(MakeRule("app_logs" + suffix, "应用旧日志与崩溃转储",
                    "清理应用目录、下载目录及磁盘根目录 log/logs/CrashDumps 等目录中超过 7 天的日志、崩溃转储和旧文本记录；不会清理配置文件、数据库、文档或程序文件。",
                    "应用日志", "\uE7BA", "#8FA7C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, logs, true, false));
            }
            if (caches.Count > 0)
            {
                rules.Add(MakeRule("app_caches" + suffix, "应用缓存与临时文件",
                    "清理应用目录、下载目录以及 Steam 着色器缓存中超过 7 天的常见缓存/日志/临时后缀文件和缩略图（.tmp、.cache、.log、.old、*thumb*.jpg 等）；缓存目录里的其他文件另列入“缓存中的其他文件（需确认）”，默认不勾选。不会扫描微信和 QQ 的聊天数据。",
                    "应用缓存", "\uE7FC", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, caches, false, false));
            }
            if (otherCaches.Count > 0)
            {
                rules.Add(MakeRule("app_caches_other" + suffix, "缓存中的其他文件（需确认）",
                    "扫描应用缓存/临时目录中超过 7 天的其余文件（图片、音视频、文档、字体、模型、程序或未知文件等）。它们不一定是垃圾，默认不勾选；请点“查看文件”逐项确认后再自行勾选。清理时使用“备份后删除”。",
                    "应用缓存", "\uE7FC", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, otherCaches, false, false));
            }
            if (systemTemp.Count > 0)
            {
                rules.Add(MakeRule("system_temp" + suffix, "系统与软件临时文件",
                    "清理磁盘根目录下 Temp、OneDriveTemp、msdownld.tmp 以及 Windows 传递优化缓存中超过 7 天的临时文件和更新缓存；不涉及系统目录与个人文档。",
                    "临时文件", "\uE74D", "#A7B4C6", RiskLevel.Safe, DeleteMode.Permanent, false, null, systemTemp, true, true));
            }
            if (deliveryOptimization.Count > 0)
            {
                rules.Add(MakeRule("delivery_optimization" + suffix, "Windows 传递优化缓存",
                    "清理磁盘根目录 DeliveryOptimization\\Cache 中超过 7 天的系统更新传递缓存（content.bin 等）；这是 Windows 更新分发用的可重建缓存，删除后系统会按需重新下载，不影响已安装更新。",
                    "系统", "\uE896", "#4DA3FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, deliveryOptimization, false, false));
            }
            if (updaterTargets.Count > 0)
            {
                rules.Add(MakeRule("update_residue" + suffix, "更新残留（需确认）",
                    "扫描应用目录中更新器目录（如 XX-Updater、updater-cache、update-cache）里超过 2 天的安装包、补丁、压缩包与未完成下载。它们通常是更新完成后不再需要的更新包，清理后下次更新需要重新下载；默认不勾选，请确认不是仍需使用的离线安装包，清理时使用“备份后删除”。",
                    "更新残留", "\uE896", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, updaterTargets, false, true));
            }

            List<CleanupTarget> installers = new List<CleanupTarget>();
            if (installerDirectories != null)
            {
                for (int i = 0; i < installerDirectories.Count; i++)
                {
                    // 只认下载目录顶层的安装包/压缩包，不进入解压后的工具、驱动或游戏子目录
                    // （例如 DirectX 修复工具的 Data\C\*.exe、驱动包的 Setup 文件不是“旧安装包”）。
                    AddDirectoryTarget(installers, installerDirectories[i], "旧安装包", InstallerPatterns, false, 30, false, true);
                }
            }
            if (installers.Count > 0)
            {
                rules.Add(MakeRule("old_installers" + suffix, "旧安装包、压缩包与下载残留（需确认）",
                    "扫描下载目录、应用商店下载目录和 Drivers 中超过 30 天的旧安装包、压缩包与未完成的下载文件（exe/msi/zip/rar/7z/iso/part 等）。默认不勾选，清理前可在确认窗口选择直接删除或备份后删除。",
                    "下载残留", "\uE896", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, installers, false, true));
            }
            return rules;
        }

        private static void AddTopLevelContainers(string root, List<string> containers, IList<string> installerDirectories)
        {
            string normalizedRoot = PathService.NormalizePath(root);
            if (normalizedRoot.Length == 0 || !Directory.Exists(normalizedRoot)) return;
            string[] topDirectories;
            try { topDirectories = Directory.GetDirectories(normalizedRoot); }
            catch { return; }
            Array.Sort(topDirectories, StringComparer.OrdinalIgnoreCase);
            int added = 0;
            for (int i = 0; i < topDirectories.Length && added < MaxTopLevelContainers; i++)
            {
                string path = PathService.NormalizePath(topDirectories[i]);
                if (path.Length == 0) continue;
                string name = Path.GetFileName(path);
                if (string.IsNullOrEmpty(name)) continue;
                if (TopLevelSkippedNames.Contains(name)) continue;
                if (SkippedDirectoryNames.Contains(name)) continue;
                if (SafetyGuard.IsReparseOrPlaceholder(path)) continue;
                if (Contains(containers, path) || Contains(installerDirectories, path)) continue;
                containers.Add(path);
                added++;
            }
        }

        private static void AddDriveRootTargets(string root, List<CleanupTarget> logs, List<CleanupTarget> caches, List<CleanupTarget> systemTemp, List<CleanupTarget> otherCaches)
        {
            string normalizedRoot = PathService.NormalizePath(root);
            if (normalizedRoot.Length == 0 || !Directory.Exists(normalizedRoot)) return;
            string[] logDirectories = new string[] { "log", "logs", "日志", "CrashReports", "CrashDumps" };
            for (int i = 0; i < logDirectories.Length; i++)
            {
                AddDirectoryTarget(logs, Path.Combine(normalizedRoot, logDirectories[i]), "应用日志", LogPatterns, true, 7, true, false);
            }
            string[] cacheDirectories = new string[]
            {
                "SteamLibrary\\steamapps\\shadercache",
                "SteamLibrary\\steamapps\\temp",
                "Cache", "cache", "CachedData", "缓存"
            };
            for (int i = 0; i < cacheDirectories.Length; i++)
            {
                // 明确的缓存/临时/日志文件名和缩略图进入默认勾选规则；其余文件进入“需确认”候选规则，默认不勾选。
                AddDirectoryTarget(caches, Path.Combine(normalizedRoot, cacheDirectories[i]), "应用缓存", CacheFilePatterns, true, 7, false, false);
                if (otherCaches != null) AddCandidateTarget(otherCaches, Path.Combine(normalizedRoot, cacheDirectories[i]));
            }
            string[] tempDirectories = new string[]
            {
                "Temp", "tmp", "msdownld.tmp", "OneDriveTemp"
            };
            for (int i = 0; i < tempDirectories.Length; i++)
            {
                AddDirectoryTarget(systemTemp, Path.Combine(normalizedRoot, tempDirectories[i]), "临时文件", CacheFilePatterns, true, 7, false, false);
                if (otherCaches != null) AddCandidateTarget(otherCaches, Path.Combine(normalizedRoot, tempDirectories[i]));
            }
        }

        private static List<CleanupTarget> BuildDeliveryOptimizationTargets(string driveRoot)
        {
            List<CleanupTarget> targets = new List<CleanupTarget>();
            string normalizedRoot = PathService.NormalizePath(driveRoot);
            if (normalizedRoot.Length == 0) return targets;
            // 传递优化缓存的名称是 content.bin / content.phf 等，不是常见的 .tmp/.cache 后缀。
            // 该目录整体都是 Windows 可重建的更新缓存，因此单列成 Safe 规则并放行整目录（至少 7 天）。
            AddDirectoryTarget(targets, Path.Combine(normalizedRoot, "DeliveryOptimization", "Cache"),
                "传递优化缓存", new string[] { "*" }, true, 7, false, true);
            return targets;
        }

        public static bool IsUpdaterDirectoryName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string trimmed = name.Trim();
            if (trimmed.Length == 0) return false;
            if (UpdaterDirectoryNames.Contains(trimmed)) return true;
            string lower = trimmed.ToLowerInvariant();
            for (int i = 0; i < UpdaterDirectorySuffixes.Length; i++)
            {
                if (lower.EndsWith(UpdaterDirectorySuffixes[i], StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private void CollectTargets(string container, List<CleanupTarget> logs, List<CleanupTarget> caches, List<CleanupTarget> otherCaches, List<CleanupTarget> updater)
        {
            string root = PathService.NormalizePath(container);
            if (root.Length == 0 || !Directory.Exists(root)) return;
            if (SafetyGuard.IsReparseOrPlaceholder(root)) return;

            Stack<DirectoryNode> stack = new Stack<DirectoryNode>();
            stack.Push(new DirectoryNode(root, 0));
            int visited = 0;
            while (stack.Count > 0 && visited < MaxDirectoriesPerContainer)
            {
                DirectoryNode node = stack.Pop();
                visited++;
                string name = Path.GetFileName(node.Path);
                if (IsUpdaterDirectoryName(name))
                {
                    if (updater != null)
                    {
                        // 更新器目录只收安装包/压缩包/未完成下载，且至少 2 天前（借鉴 dsh-disk-cleanup），默认需确认。
                        AddDirectoryTarget(updater, node.Path, "更新残留", InstallerPatterns, true, 2, false, true);
                    }
                    continue;
                }
                if (CacheDirectoryNames.Contains(name))
                {
                    // 缓存目录里可能混着应用必需的字体、模型、着色器资源和用户素材。常见缓存/日志/临时后缀
                    // 和缩略图进入默认勾选的规则；其余文件进入“需确认”候选规则，能看到但默认不勾选。
                    AddDirectoryTarget(caches, node.Path, "应用缓存", CacheFilePatterns, true, 7, false, false);
                    if (otherCaches != null) AddCandidateTarget(otherCaches, node.Path);
                    continue;
                }
                if (LogDirectoryNames.Contains(name))
                {
                    AddDirectoryTarget(logs, node.Path, "应用日志", LogPatterns, true, 7, true, false);
                    continue;
                }
                if (node.Depth >= MaxDepth) continue;

                string[] children;
                try { children = Directory.GetDirectories(node.Path); }
                catch { continue; }
                for (int i = 0; i < children.Length; i++)
                {
                    string child = children[i];
                    if (SafetyGuard.IsReparseOrPlaceholder(child)) continue;
                    string childName = Path.GetFileName(child);
                    if (string.IsNullOrEmpty(childName)) continue;
                    if (childName.IndexOf("工作区", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (SkippedDirectoryNames.Contains(childName)) continue;
                    stack.Push(new DirectoryNode(child, node.Depth + 1));
                }
            }
        }

        /// <summary>
        /// 非系统盘按软件（应用容器下的一级目录 / 磁盘顶层应用目录）分别生成日志与缓存规则，
        /// 让每个软件像 C 盘那样单独列出，而不是合并成几条通用规则。
        /// </summary>
        public List<CleanupRule> BuildPerAppRulesForDrive(char drive)
        {
            char letter = char.ToUpperInvariant(drive);
            string root = PathService.GetDriveRoot(letter);
            List<CleanupRule> rules = new List<CleanupRule>();
            if (root.Length == 0) return rules;

            List<string> containers = new List<string>();
            string[] containerNames = { "应用", "apps", "Apps", "软件", "Software", "Programs" };
            for (int i = 0; i < containerNames.Length; i++)
            {
                string path = Path.Combine(root, containerNames[i]);
                if (Directory.Exists(path) && !Contains(containers, path)) containers.Add(path);
            }

            List<string> downloads = new List<string>();
            string[] downloadNames = new string[]
            {
                "下载", "Download", "Downloads", "downloads", "LeStoreDownload", "BaiduNetdiskDownload",
                "夸克下载", "迅雷下载", "Drivers", "安装包", "Installers", "installers",
                "LenovoSoftstore\\LeStoreDownload", "应用\\下载", "apps\\downloads", "Apps\\downloads",
                "软件\\下载", "QMDownload"
            };
            for (int i = 0; i < downloadNames.Length; i++)
            {
                string path = Path.Combine(root, downloadNames[i]);
                if (Directory.Exists(path) && !Contains(downloads, path)) downloads.Add(path);
            }

            List<string> apps = new List<string>();
            for (int i = 0; i < containers.Count; i++)
            {
                string[] children;
                try { children = Directory.GetDirectories(containers[i]); }
                catch { continue; }
                Array.Sort(children, StringComparer.OrdinalIgnoreCase);
                for (int c = 0; c < children.Length; c++)
                {
                    string child = PathService.NormalizePath(children[c]);
                    if (child.Length == 0) continue;
                    string childName = Path.GetFileName(child);
                    if (SkippedDirectoryNames.Contains(childName)) continue;
                    if (SafetyGuard.IsReparseOrPlaceholder(child)) continue;
                    if (Contains(downloads, child) || Contains(apps, child)) continue;
                    apps.Add(child);
                }
            }
            string[] topDirectories;
            try { topDirectories = Directory.GetDirectories(root); }
            catch { topDirectories = new string[0]; }
            Array.Sort(topDirectories, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < topDirectories.Length; i++)
            {
                string path = PathService.NormalizePath(topDirectories[i]);
                if (path.Length == 0) continue;
                string name = Path.GetFileName(path);
                if (string.IsNullOrEmpty(name)) continue;
                if (TopLevelSkippedNames.Contains(name) || SkippedDirectoryNames.Contains(name)) continue;
                if (SafetyGuard.IsReparseOrPlaceholder(path)) continue;
                if (Contains(containers, path) || Contains(downloads, path) || Contains(apps, path)) continue;
                apps.Add(path);
            }

            int index = 0;
            for (int i = 0; i < apps.Count; i++)
            {
                string app = apps[i];
                List<CleanupTarget> logs = new List<CleanupTarget>();
                List<CleanupTarget> caches = new List<CleanupTarget>();
                List<CleanupTarget> otherCaches = new List<CleanupTarget>();
                List<CleanupTarget> updaters = new List<CleanupTarget>();
                CollectTargets(app, logs, caches, otherCaches, updaters);
                if (logs.Count == 0 && caches.Count == 0 && otherCaches.Count == 0 && updaters.Count == 0) continue;
                index++;
                string appName = Path.GetFileName(app);
                if (string.IsNullOrEmpty(appName)) appName = app;
                List<CleanupTarget> targets = new List<CleanupTarget>();
                targets.AddRange(logs);
                targets.AddRange(caches);
                if (targets.Count > 0)
                {
                    rules.Add(MakeRule("app_" + letter + "_" + index, appName + " 日志与缓存",
                        "清理 " + appName + "（" + app + "）中超过 7 天的常见日志、崩溃转储、缓存/临时后缀文件和缩略图；缓存目录里的其他文件另列“需确认”。不会扫描微信和 QQ 数据。",
                        "应用缓存", "\uE7FC", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, targets,
                        logs.Count > 0, false));
                }
                if (otherCaches.Count > 0)
                {
                    rules.Add(MakeRule("app_" + letter + "_" + index + "_other", appName + " 缓存中的其他文件（需确认）",
                        "扫描 " + appName + "（" + app + "）缓存/临时目录中超过 7 天的其余文件（图片、音视频、文档、字体、模型、程序或未知文件等）。它们不一定是垃圾，默认不勾选；请点“查看文件”确认后再自行勾选。清理时使用“备份后删除”。",
                        "应用缓存", "\uE7FC", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, otherCaches, false, false));
                }
                if (updaters.Count > 0)
                {
                    rules.Add(MakeRule("app_" + letter + "_" + index + "_updater", appName + " 更新残留（需确认）",
                        "扫描 " + appName + "（" + app + "）更新器目录（如 XX-Updater、updater-cache、update-cache）里超过 2 天的安装包、补丁、压缩包与未完成下载。它们通常是更新完成后不再需要的更新包，清理后下次更新需要重新下载；默认不勾选，清理时使用“备份后删除”。",
                        "更新残留", "\uE896", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, updaters, false, true));
                }
            }

            List<CleanupTarget> rootLogs = new List<CleanupTarget>();
            List<CleanupTarget> rootCaches = new List<CleanupTarget>();
            List<CleanupTarget> systemTemp = new List<CleanupTarget>();
            List<CleanupTarget> rootOtherCaches = new List<CleanupTarget>();
            AddDriveRootTargets(root, rootLogs, rootCaches, systemTemp, rootOtherCaches);
            List<CleanupTarget> deliveryOptimization = BuildDeliveryOptimizationTargets(root);
            if (rootLogs.Count > 0)
            {
                rules.Add(MakeRule("app_logs_" + letter, "磁盘根目录旧日志", "清理磁盘根目录 log/logs/CrashDumps 等目录中超过 7 天的旧日志。",
                    "应用日志", "\uE7BA", "#8FA7C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, rootLogs, true, false));
            }
            if (rootCaches.Count > 0)
            {
                rules.Add(MakeRule("app_caches_" + letter, "磁盘根目录缓存与临时文件", "清理磁盘根目录 Cache、SteamLibrary 着色器缓存等可再生缓存。",
                    "应用缓存", "\uE7FC", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, rootCaches, false, false));
            }
            if (rootOtherCaches.Count > 0)
            {
                rules.Add(MakeRule("app_root_other_" + letter, "磁盘根目录缓存中的其他文件（需确认）",
                    "扫描磁盘根目录 Cache、Temp 等目录中超过 7 天的其余文件（图片、音视频、文档、字体、模型、程序或未知文件等）。默认不勾选；请点“查看文件”确认后再自行勾选，清理时使用“备份后删除”。",
                    "应用缓存", "\uE7FC", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, rootOtherCaches, false, false));
            }
            if (systemTemp.Count > 0)
            {
                rules.Add(MakeRule("system_temp_" + letter, "系统与软件临时文件", "清理磁盘根目录 Temp、OneDriveTemp、msdownld.tmp 等临时文件。",
                    "临时文件", "\uE74D", "#A7B4C6", RiskLevel.Safe, DeleteMode.Permanent, false, null, systemTemp, true, true));
            }
            if (deliveryOptimization.Count > 0)
            {
                rules.Add(MakeRule("delivery_optimization_" + letter, "Windows 传递优化缓存",
                    "清理磁盘根目录 DeliveryOptimization\\Cache 中超过 7 天的系统更新传递缓存（content.bin 等）；这是 Windows 更新分发用的可重建缓存，删除后系统会按需重新下载，不影响已安装更新。",
                    "系统", "\uE896", "#4DA3FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, deliveryOptimization, false, false));
            }

            List<CleanupTarget> installers = new List<CleanupTarget>();
            for (int i = 0; i < downloads.Count; i++)
            {
                // 只认下载目录顶层的安装包/压缩包，不进入解压后的工具、驱动或游戏子目录。
                AddDirectoryTarget(installers, downloads[i], "旧安装包", InstallerPatterns, false, 30, false, true);
            }
            if (installers.Count > 0)
            {
                rules.Add(MakeRule("old_installers_" + letter, "旧安装包、压缩包与下载残留（需确认）",
                    "扫描下载目录、应用商店下载目录和 Drivers 顶层超过 30 天的旧安装包、压缩包与未完成的下载文件（exe/msi/zip/rar/7z/iso/part 等；不进入解压后的工具、驱动子目录）。默认不勾选，清理前可在确认窗口选择直接删除或备份后删除。",
                    "下载残留", "\uE896", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, installers, false, true));
            }
            return rules;
        }

        private static void AddDirectoryTarget(List<CleanupTarget> targets, string path, string label,
            string[] patterns, bool recursive, int minAgeDays, bool allowTextFiles, bool allowPackageFiles)
        {
            string normalized = PathService.NormalizePath(path);
            if (normalized.Length == 0 || !Directory.Exists(normalized)) return;
            if (SafetyGuard.IsDangerousRoot(normalized)) return;
            if (SafetyGuard.IsReparseOrPlaceholder(normalized)) return;
            for (int i = 0; i < targets.Count; i++)
            {
                if (string.Equals(targets[i].Root, normalized, StringComparison.OrdinalIgnoreCase)) return;
            }
            CleanupTarget target = new CleanupTarget();
            target.Root = normalized;
            target.Label = label;
            target.IncludePatterns = patterns;
            target.ExcludePatterns = null;
            target.Recursive = recursive;
            target.MinAgeDays = minAgeDays;
            target.AllowTextFiles = allowTextFiles;
            target.AllowPackageFiles = allowPackageFiles;
            targets.Add(target);
        }

        private static void AddCandidateTarget(List<CleanupTarget> targets, string path)
        {
            string normalized = PathService.NormalizePath(path);
            if (normalized.Length == 0 || !Directory.Exists(normalized)) return;
            if (SafetyGuard.IsDangerousRoot(normalized)) return;
            if (SafetyGuard.IsReparseOrPlaceholder(normalized)) return;
            for (int i = 0; i < targets.Count; i++)
            {
                if (string.Equals(targets[i].Root, normalized, StringComparison.OrdinalIgnoreCase)) return;
            }
            CleanupTarget target = new CleanupTarget();
            target.Root = normalized;
            target.Label = "缓存中的其他文件";
            target.IncludePatterns = null;
            target.ExcludePatterns = CacheFilePatterns;
            target.Recursive = true;
            target.MinAgeDays = 7;
            target.AllowTextFiles = true;
            target.AllowPackageFiles = true;
            target.AllowProtectedFiles = true;
            targets.Add(target);
        }

        private static CleanupRule MakeRule(string id, string name, string description, string category,
            string glyph, string accent, RiskLevel risk, DeleteMode mode, bool requiresCheck, string warning,
            List<CleanupTarget> targets, bool allowTextFiles, bool allowPackageFiles)
        {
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
            return rule;
        }

        private static bool Contains(IList<string> list, string path)
        {
            if (list == null) return false;
            string normalized = PathService.NormalizePath(path);
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(PathService.NormalizePath(list[i]), normalized, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private sealed class DirectoryNode
        {
            public readonly string Path;
            public readonly int Depth;

            public DirectoryNode(string path, int depth)
            {
                Path = path;
                Depth = depth;
            }
        }
    }
}

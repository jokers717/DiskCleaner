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
            "temp", "tmp", "临时", "临时文件", "缓存"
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
            "msdownld.tmp", "$windows.~bt", "$windows.~ws", "backup", "backups", "wechat", "weixin",
            "wechat files", "xwechat_files", "tencent", "tencent files", "qq", "qqnt", ".tmpdiag",
            "log", "logs", "日志"
        };

        private static readonly string[] LogPatterns = new string[]
        {
            "*.log", "*.log.*", "*.txt", "*.dmp", "*.mdmp", "*.etl", "*.out", "*.err",
            "*.trace", "*.stackdump", "*.bak", "*.old"
        };

        private static readonly string[] InstallerPatterns = new string[]
        {
            "*.exe", "*.msi", "*.msix", "*.msixbundle", "*.appx", "*.appxbundle",
            "*.msp", "*.msu", "*.iso", "*.img", "*.cab",
            "*.zip", "*.rar", "*.7z", "*.tar", "*.gz", "*.bz2", "*.xz",
            "*.tgz", "*.tbz2", "*.txz",
            "*.part", "*.crdownload", "*.downloading", "*.quarkdownload",
            "*.xltd", "*.td", "*.aria2", "*.bc!", "*.!qB", "*.tmp"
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
            if (scanContainers.Count > 0)
            {
                for (int i = 0; i < scanContainers.Count; i++)
                {
                    CollectTargets(scanContainers[i], logs, caches);
                }
            }
            if (installerDirectories != null)
            {
                for (int i = 0; i < installerDirectories.Count; i++)
                {
                    CollectTargets(installerDirectories[i], logs, caches);
                }
            }

            List<CleanupTarget> systemTemp = new List<CleanupTarget>();
            if (!string.IsNullOrEmpty(driveRoot))
            {
                AddDriveRootTargets(driveRoot, logs, caches, systemTemp);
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
                    "清理应用目录、下载目录以及 Steam 着色器缓存中超过 7 天的 Cache、Code Cache、GPUCache、Temp 等可再生缓存；不包含个人文档、配置、数据库，也不会扫描微信和 QQ 的聊天数据。",
                    "应用缓存", "\uE7FC", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, caches, false, false));
            }
            if (systemTemp.Count > 0)
            {
                rules.Add(MakeRule("system_temp" + suffix, "系统与软件临时文件",
                    "清理磁盘根目录下 Temp、OneDriveTemp、msdownld.tmp 以及 Windows 传递优化缓存中超过 7 天的临时文件和更新缓存；不涉及系统目录与个人文档。",
                    "临时文件", "\uE74D", "#A7B4C6", RiskLevel.Safe, DeleteMode.Permanent, false, null, systemTemp, true, true));
            }

            List<CleanupTarget> installers = new List<CleanupTarget>();
            if (installerDirectories != null)
            {
                for (int i = 0; i < installerDirectories.Count; i++)
                {
                    AddDirectoryTarget(installers, installerDirectories[i], "旧安装包", InstallerPatterns, true, 30, false, true);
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

        private static void AddDriveRootTargets(string root, List<CleanupTarget> logs, List<CleanupTarget> caches, List<CleanupTarget> systemTemp)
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
                AddDirectoryTarget(caches, Path.Combine(normalizedRoot, cacheDirectories[i]), "应用缓存", null, true, 7, false, false);
            }
            string[] tempDirectories = new string[]
            {
                "Temp", "tmp", "msdownld.tmp", "OneDriveTemp", "DeliveryOptimization\\Cache"
            };
            for (int i = 0; i < tempDirectories.Length; i++)
            {
                AddDirectoryTarget(systemTemp, Path.Combine(normalizedRoot, tempDirectories[i]), "临时文件", null, true, 7, false, true);
            }
        }

        private void CollectTargets(string container, List<CleanupTarget> logs, List<CleanupTarget> caches)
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
                if (CacheDirectoryNames.Contains(name))
                {
                    AddDirectoryTarget(caches, node.Path, "应用缓存", null, true, 7, false, false);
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

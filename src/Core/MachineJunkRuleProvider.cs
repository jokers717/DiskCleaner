using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    /// <summary>
    /// 通用机器级垃圾发现：不预置软件名称清单。
    /// 对 C:\ProgramData 下任意厂商目录按目录语义（Cache/Log/Crash/Chromium 缓存结构/更新器）发现垃圾：
    ///   · Chromium 内核纯缓存目录整目录安全；
    ///   · 其它 Cache/Temp/Log 目录只收旧日志、转储和明确垃圾后缀，其余进入“需确认”；
    ///   · 更新器目录只收超过 2 天的安装包与未完成下载。
    /// 另外提供 Windows 可重建残留的固定规则（Prefetch、LiveKernelReports 转储、机器级 WER 报告、
    /// 传递优化缓存）。Windows.old / WinSxS 等高价值系统目录不提供删除规则，只在日志与安全页说明。
    /// </summary>
    public class MachineJunkRuleProvider
    {
        private const int MaxDepth = 7;
        private const int MaxVisitedDirectories = 60000;

        private static readonly HashSet<string> CacheDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cache", "caches", "cache2", "cache data", "cacheddata", "cache-data", "disk cache",
            "crashpad", "temp", "tmp", "临时", "临时文件", "缓存",
            "thumbnailcache", "thumbnail cache", "thumbnail_cache", "thumbnails", "thumbcache", "thumbs", "缩略图", "缩略图缓存"
        };

        private static readonly HashSet<string> LogDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "log", "logs", "logfile", "logfiles", "crash", "crashdumps", "crash dump",
            "crash reports", "crashreports", "dumps", "dumpfiles", "userlog", "debug logs",
            "debuglogs", "error logs", "errorlogs", "trace", "traces", "日志"
        };

        private static readonly HashSet<string> ChromiumCacheDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "gpucache", "shadercache", "grshadercache", "graphitedawncache", "dawngraphitecache",
            "dawnwebgpucache", "dawncache", "media cache", "component_crx_cache", "extensions_crx_cache",
            "cachestorage", "scriptcache"
        };

        // 这些顶层目录由 Windows 维护或另设专门规则：
        //   Microsoft 太大且包含 Defender/Update 等系统组件，这里不整棵下探；WER 单独列入 windows 规则；
        //   Package Cache 是安装器缓存，不是“能随手删的 Cache”；Windows Defender 同理。
        private static readonly HashSet<string> TopLevelSkippedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "package cache", "windows defender", "windows nt", "microsoft update health tools",
            "microsoft office", "microsoft.net", "microsoft corporation", "packages", "connecteddevicesplatform",
            "placeholdertilelogfolder"
        };

        private static readonly HashSet<string> SkippedDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wechat", "weixin", "wechat files", "xwechat_files", "wechatwork", "wxwork",
            "tencent", "tencent files", "qq", "qqnt",
            "backup", "backups", "node_modules", ".git", ".vs", "site-packages", "vendor",
            ".venv", "venv", "saves", "save", "存档", "onedrive"
        };

        private static readonly string[] LogPatterns = new string[]
        {
            "*.log", "*.log.*", "*.txt", "*.dmp", "*.mdmp", "*.etl", "*.out", "*.err",
            "*.trace", "*.stackdump", "*.bak", "*.old", "*.alog", "*.alog.cache"
        };

        private static readonly string[] CacheFilePatterns = new string[]
        {
            "*.tmp", "*.temp", "*.cache", "*.log", "*.old", "*.bak", "*.dmp", "*.mdmp", "*.etl",
            "*thumb*.jpg", "*thumb*.jpeg", "*thumb*.png", "*thumb*.gif", "*thumb*.webp", "*thumb*.bmp", "*thumb*.ico",
            "*thumb*.db", "*thumb*.dat", "*thumb*.cache", "*thumb*.tmp", "*thumb*.db-wal", "*thumb*.db-shm",
            "*.thumb", "*.thumbs", "*缩略图*.*"
        };

        // 与 AppData / 下载目录“旧安装包”一致：不含 *.gz / *.tgz 等更新器数据包。
        private static readonly string[] UpdaterPatterns = new string[]
        {
            "*.exe", "*.msi", "*.msix", "*.msixbundle", "*.appx", "*.appxbundle",
            "*.msp", "*.msu", "*.iso", "*.img", "*.cab",
            "*.zip", "*.rar", "*.7z", "*.tar",
            "*.part", "*.crdownload", "*.downloading", "*.quarkdownload",
            "*.xltd", "*.td", "*.aria2", "*.bc!", "*.!qB", "*.tmp"
        };

        private readonly PathService _paths;

        public MachineJunkRuleProvider(PathService paths)
        {
            _paths = paths;
        }

        public List<CleanupRule> BuildRules()
        {
            List<string> roots = new List<string>();
            if (!string.IsNullOrEmpty(_paths.ProgramData)) roots.Add(_paths.ProgramData);
            return BuildRules(roots);
        }

        /// <summary>供测试传入临时假根目录。</summary>
        public List<CleanupRule> BuildRules(IList<string> roots)
        {
            DiscoveryState state = new DiscoveryState();
            if (roots != null)
            {
                for (int r = 0; r < roots.Count; r++)
                {
                    string root = PathService.NormalizePath(roots[r]);
                    if (root.Length == 0 || !Directory.Exists(root)) continue;
                    if (SafetyGuard.IsReparseOrPlaceholder(root)) continue;
                    string[] owners;
                    try { owners = Directory.GetDirectories(root); }
                    catch { continue; }
                    Array.Sort(owners, StringComparer.OrdinalIgnoreCase);
                    for (int i = owners.Length - 1; i >= 0; i--)
                    {
                        string owner = owners[i];
                        string ownerName = Path.GetFileName(owner);
                        if (string.IsNullOrEmpty(ownerName)) continue;
                        if (TopLevelSkippedNames.Contains(ownerName) || SkippedDirectoryNames.Contains(ownerName)) continue;
                        if (FileSafetyClassifier.IsProtectedDirectoryName(ownerName)) continue;
                        if (SafetyGuard.IsReparseOrPlaceholder(owner)) continue;
                        state.Stack.Push(new DirectoryNode(owner, 1));
                    }
                }
            }

            while (state.Stack.Count > 0 && state.Visited < MaxVisitedDirectories)
            {
                DirectoryNode node = state.Stack.Pop();
                state.Visited++;
                ProcessDirectory(state, node);
            }
            return BuildResult(state);
        }

        private static void ProcessDirectory(DiscoveryState state, DirectoryNode node)
        {
            string path = node.Path;
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) return;

            if (IsChromiumCacheDirectory(path, name))
            {
                AddWholeSafeTarget(state.ChromiumCaches, path);
                return;
            }
            if (CacheDirectoryNames.Contains(name))
            {
                AddGenericCacheTargets(state, path);
                return;
            }
            if (LogDirectoryNames.Contains(name))
            {
                AddPatternTarget(state.Logs, path, LogPatterns, 7, true);
                return;
            }
            if (AppJunkRuleProvider.IsUpdaterDirectoryName(name))
            {
                AddPatternTarget(state.Updaters, path, UpdaterPatterns, 2, true);
                return;
            }
            if (node.Depth >= MaxDepth) return;

            string[] children;
            try { children = Directory.GetDirectories(path); }
            catch { return; }
            Array.Sort(children, StringComparer.OrdinalIgnoreCase);
            for (int i = children.Length - 1; i >= 0; i--)
            {
                string child = children[i];
                string childName = Path.GetFileName(child);
                if (string.IsNullOrEmpty(childName)) continue;
                if (SkippedDirectoryNames.Contains(childName)) continue;
                if (FileSafetyClassifier.IsProtectedDirectoryName(childName)) continue;
                if (SafetyGuard.IsReparseOrPlaceholder(child)) continue;
                if (state.Visited + state.Stack.Count >= MaxVisitedDirectories) continue;
                state.Stack.Push(new DirectoryNode(child, node.Depth + 1));
            }
        }

        private static bool IsChromiumCacheDirectory(string path, string name)
        {
            if (ChromiumCacheDirectoryNames.Contains(name)) return true;
            if (string.Equals(name, "cache", StringComparison.OrdinalIgnoreCase))
                return Directory.Exists(Path.Combine(path, "Cache_Data"));
            if (string.Equals(name, "code cache", StringComparison.OrdinalIgnoreCase))
                return Directory.Exists(Path.Combine(path, "js")) || Directory.Exists(Path.Combine(path, "wasm"));
            return false;
        }

        private static void AddWholeSafeTarget(List<CleanupTarget> targets, string path)
        {
            if (HasRoot(targets, path)) return;
            CleanupTarget target = NewTarget(path, new string[] { "*" }, null, true, 0);
            target.Label = "自动发现的可重建缓存";
            target.AllowTextFiles = true;
            target.AllowPackageFiles = true;
            target.AllowProtectedFiles = true;
            targets.Add(target);
        }

        private static void AddGenericCacheTargets(DiscoveryState state, string path)
        {
            if (!HasRoot(state.GenericSafe, path))
            {
                CleanupTarget safe = NewTarget(path, CacheFilePatterns, null, true, 7);
                safe.Label = "自动发现的缓存/日志后缀";
                safe.AllowTextFiles = true;
                state.GenericSafe.Add(safe);
            }
            if (!HasRoot(state.GenericOther, path))
            {
                CleanupTarget other = NewTarget(path, null, CacheFilePatterns, true, 7);
                other.Label = "缓存中的其他文件";
                other.AllowTextFiles = true;
                other.AllowPackageFiles = true;
                other.AllowProtectedFiles = true;
                state.GenericOther.Add(other);
            }
        }

        private static void AddPatternTarget(List<CleanupTarget> targets, string path, string[] patterns, int minAgeDays, bool allowTextFiles)
        {
            if (HasRoot(targets, path)) return;
            CleanupTarget target = NewTarget(path, patterns, null, true, minAgeDays);
            target.Label = "自动发现的日志/更新器";
            target.AllowTextFiles = allowTextFiles;
            target.AllowPackageFiles = true;
            targets.Add(target);
        }

        private static CleanupTarget NewTarget(string path, string[] include, string[] exclude, bool recursive, int minAgeDays)
        {
            CleanupTarget target = new CleanupTarget();
            target.Root = path;
            target.IncludePatterns = include;
            target.ExcludePatterns = exclude;
            target.Recursive = recursive;
            target.MinAgeDays = minAgeDays;
            return target;
        }

        private static bool HasRoot(List<CleanupTarget> targets, string path)
        {
            for (int i = 0; i < targets.Count; i++)
            {
                if (string.Equals(targets[i].Root, path, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static List<CleanupRule> BuildResult(DiscoveryState state)
        {
            List<CleanupRule> rules = new List<CleanupRule>();
            List<CleanupTarget> safeTargets = new List<CleanupTarget>();
            safeTargets.AddRange(state.ChromiumCaches);
            safeTargets.AddRange(state.GenericSafe);
            safeTargets.AddRange(state.Logs);
            if (safeTargets.Count > 0)
            {
                rules.Add(MakeRule("auto_programdata_safe", "自动发现：机器级应用缓存与日志",
                    "不依赖软件名称清单：遍历 C:\\ProgramData 下任意厂商目录的目录语义与结构自动发现垃圾。只收可重建的 Chromium 内核纯缓存目录（Cache_Data、Code Cache、GPUCache、ShaderCache、Service Worker 的 CacheStorage/ScriptCache 等）以及其它 Cache/Temp/Log 目录中超过 7 天的日志、崩溃转储、缩略图和 *.tmp/*.cache/*.old 等明确垃圾后缀。Microsoft、Package Cache、备份与存档目录不按通用缓存处理。",
                    "通用发现", "\uE7FC", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, safeTargets));
            }
            if (state.GenericOther.Count > 0)
            {
                rules.Add(MakeRule("auto_programdata_other", "自动发现：机器级缓存中的其他文件（需确认）",
                    "自动发现的 ProgramData 缓存目录中，除明确垃圾后缀外的旧文件（图片、字体、音视频、文档、模型、程序或未知文件等）。它们不一定是垃圾，默认不勾选；请点“查看文件”确认后再自行勾选，清理时使用“备份后删除”。",
                    "通用发现", "\uE7FC", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, state.GenericOther));
            }
            if (state.Updaters.Count > 0)
            {
                rules.Add(MakeRule("auto_programdata_updater", "自动发现：机器级更新下载残留（需确认）",
                    "ProgramData 下自动发现的更新器目录（updater/updates/update-cache/XX-Updater 等）中超过 2 天的安装包、补丁与未完成下载（exe/msi/zip/rar/7z/part 等）。默认不勾选；清理后下次更新可能需要重新下载。不会把 *.gz 等更新数据包当作安装包。",
                    "通用发现", "\uE896", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, state.Updaters));
            }
            return rules;
        }

        /// <summary>Windows 目录下固定语义、可重建的残留（仅 C 盘调用）。</summary>
        public List<CleanupRule> BuildWindowsRules()
        {
            List<CleanupRule> rules = new List<CleanupRule>();
            string windows = PathService.NormalizePath(_paths.WindowsDirectory);
            if (windows.Length == 0) return rules;

            List<CleanupTarget> prefetch = new List<CleanupTarget>();
            AddIfExists(prefetch, Path.Combine(windows, "Prefetch"), new string[] { "*.pf" }, false, 7, null, false);
            if (prefetch.Count > 0)
            {
                rules.Add(MakeRule("windows_prefetch", "Windows Prefetch 预读缓存",
                    "清理 C:\\Windows\\Prefetch 中超过 7 天的 *.pf 预读文件（Windows 用来加快程序启动的缓存，删除后会自动重建，首次启动可能略慢）。不删除程序或系统文件。",
                    "系统", "\uE7FC", "#4DA6FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, prefetch));
            }

            List<CleanupTarget> live = new List<CleanupTarget>();
            AddIfExists(live, Path.Combine(windows, "LiveKernelReports"), new string[] { "*.dmp", "*.mdmp" }, true, 0, null, true);
            if (live.Count > 0)
            {
                rules.Add(MakeRule("windows_live_kernel_dumps", "内核实时转储（需确认）",
                    "清理 C:\\Windows\\LiveKernelReports 中由显卡/驱动异常产生的 *.dmp 转储文件。它们可能包含故障现场信息，默认不勾选，确认不再需要排查后再清理。",
                    "系统", "\uE783", "#FFB454", RiskLevel.Confirm, DeleteMode.Permanent, true,
                    "高后果操作：将永久删除 Windows\\LiveKernelReports 下的内核转储文件；如正在排查蓝屏/驱动问题，请先备份。", live));
            }

            List<CleanupTarget> wer = new List<CleanupTarget>();
            string werRoot = Path.Combine(_paths.ProgramData, "Microsoft", "Windows", "WER");
            AddIfExists(wer, Path.Combine(werRoot, "ReportArchive"), null, true, 7, null, true);
            AddIfExists(wer, Path.Combine(werRoot, "ReportQueue"), null, true, 7, null, true);
            AddIfExists(wer, Path.Combine(werRoot, "Temp"), null, true, 7, null, true);
            if (wer.Count > 0)
            {
                rules.Add(MakeRule("windows_machine_error_reports", "机器级错误报告（需确认）",
                    "清理 C:\\ProgramData\\Microsoft\\Windows\\WER 下超过 7 天的 Windows 错误报告归档（ReportArchive / ReportQueue / Temp）。报告可能包含崩溃现场和部分程序信息，默认不勾选。",
                    "系统", "\uE7BA", "#FFB454", RiskLevel.Confirm, DeleteMode.Permanent, false, null, wer));
            }

            List<CleanupTarget> deliveryOptimization = new List<CleanupTarget>();
            AddIfExists(deliveryOptimization,
                Path.Combine(windows, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization"),
                null, true, 0, null, true);
            if (deliveryOptimization.Count > 0)
            {
                rules.Add(MakeRule("windows_delivery_optimization", "Windows 传递优化缓存（服务账户）",
                    "清理 C:\\Windows\\ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization 下 Windows 更新传递优化服务使用的可重建缓存。该目录需要管理员权限；清理后 Windows 需要时会重新下载缓存。",
                    "系统", "\uE896", "#4DA6FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, deliveryOptimization));
            }
            return rules;
        }

        private static void AddIfExists(List<CleanupTarget> targets, string path, string[] patterns, bool recursive, int minAgeDays,
            string[] excludePatterns, bool allowPackageFiles)
        {
            string normalized = PathService.NormalizePath(path);
            if (normalized.Length == 0 || !Directory.Exists(normalized)) return;
            for (int i = 0; i < targets.Count; i++)
            {
                if (string.Equals(targets[i].Root, normalized, StringComparison.OrdinalIgnoreCase)) return;
            }
            CleanupTarget target = NewTarget(normalized, patterns, excludePatterns, recursive, minAgeDays);
            target.AllowPackageFiles = allowPackageFiles;
            targets.Add(target);
        }

        private static CleanupRule MakeRule(string id, string name, string description, string category,
            string glyph, string accent, RiskLevel risk, DeleteMode mode, bool requiresCheck, string warning,
            List<CleanupTarget> targets)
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

        private sealed class DiscoveryState
        {
            public readonly Stack<DirectoryNode> Stack = new Stack<DirectoryNode>();
            public readonly List<CleanupTarget> ChromiumCaches = new List<CleanupTarget>();
            public readonly List<CleanupTarget> GenericSafe = new List<CleanupTarget>();
            public readonly List<CleanupTarget> GenericOther = new List<CleanupTarget>();
            public readonly List<CleanupTarget> Logs = new List<CleanupTarget>();
            public readonly List<CleanupTarget> Updaters = new List<CleanupTarget>();
            public int Visited;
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

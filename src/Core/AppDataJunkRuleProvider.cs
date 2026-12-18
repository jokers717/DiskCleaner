using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    /// <summary>
    /// 通用 AppData 垃圾发现：不依赖软件名称白名单，也不为某台电脑预置软件清单。
    /// 对当前用户的 AppData（Local / Roaming / LocalLow）按目录语义与结构做有界遍历：
    ///   · Chromium 内核缓存（带 Cache_Data 的 Cache、Code Cache\js、GPUCache、ShaderCache、
    ///     Service Worker\CacheStorage 等）整目录都是可重建的纯缓存，安全清理；
    ///   · 其它名字叫 Cache/Temp/Log/Crashpad 的目录只收旧日志、崩溃转储和明确垃圾后缀，
    ///     其余文件另列为“需确认”，不默认勾选、不进入 Local Storage / Network / Cookies 等持久数据；
    ///   · 更新器目录（XX-Updater / updates 等）只收超过 2 天的安装包类文件，需确认、备份后删除。
    /// </summary>
    public class AppDataJunkRuleProvider
    {
        private const int MaxDepth = 7;
        private const int MaxVisitedDirectories = 60000;

        // 只包含“通用语义”的目录名；不包含 cefcache / htmlcache / storecache 这类厂商容器名，
        // 它们会作为普通容器下探，由内部的 Cache / Code Cache / GPUCache 等子目录被识别。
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

        // 这些顶层目录由专门规则处理（Temp 用 temp 规则、CrashDumps 用 crash_reports 规则、Packages 为 UWP 数据），
        // 这里跳过以免重复。其它顶层（Microsoft、Google、Lenovo、Kingsoft、Steam、任意厂商目录）都会自动下探。
        private static readonly HashSet<string> TopLevelSkippedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "temp", "tmp", "crashdumps", "packages", "connecteddevicesplatform", "comms",
            "placeholdertilelogfolder", "windowsapps"
        };

        private static readonly HashSet<string> SkippedDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wechat", "weixin", "wechat files", "xwechat_files", "wechatwork", "wxwork",
            "tencent", "tencent files", "qq", "qqnt",
            "backup", "backups", "node_modules", ".git", ".vs", "site-packages", "vendor",
            ".venv", "venv"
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

        // 和下载目录“旧安装包”一致：不含 *.gz / *.tgz 等数据包后缀（会被更新器的压缩数据命中）。
        private static readonly string[] UpdaterPatterns = new string[]
        {
            "*.exe", "*.msi", "*.msix", "*.msixbundle", "*.appx", "*.appxbundle",
            "*.msp", "*.msu", "*.iso", "*.img", "*.cab",
            "*.zip", "*.rar", "*.7z", "*.tar",
            "*.part", "*.crdownload", "*.downloading", "*.quarkdownload",
            "*.xltd", "*.td", "*.aria2", "*.bc!", "*.!qB", "*.tmp"
        };

        private readonly PathService _paths;

        public AppDataJunkRuleProvider(PathService paths)
        {
            _paths = paths;
        }

        public List<CleanupRule> BuildRules()
        {
            List<string> roots = new List<string>();
            if (!string.IsNullOrEmpty(_paths.LocalAppData)) roots.Add(_paths.LocalAppData);
            if (!string.IsNullOrEmpty(_paths.RoamingAppData)) roots.Add(_paths.RoamingAppData);
            if (!string.IsNullOrEmpty(_paths.UserProfile))
                roots.Add(Path.Combine(_paths.UserProfile, "AppData", "LocalLow"));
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
            // 更新器目录里的 *.exe / *.msi / *.zip 等安装包类文件需要放行文件头检查；
            // 具体收录范围仍由 patterns 白名单限制，日志目录不会因为这一项而收录程序。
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
                rules.Add(MakeRule("auto_appdata_safe", "自动发现：应用缓存与日志",
                    "不依赖软件名称清单：遍历当前用户 AppData（Local/Roaming/LocalLow）的目录语义与结构自动发现任意软件的垃圾。只收可重建的 Chromium 内核纯缓存目录（Cache_Data、Code Cache、GPUCache、ShaderCache、Service Worker 的 CacheStorage/ScriptCache 等）以及其它 Cache/Temp/Log 目录中超过 7 天的日志、崩溃转储、缩略图和 *.tmp/*.cache/*.old 等明确垃圾后缀。不会把 Local Storage、Session Storage、Network、Cookies、收藏夹、密码、数据库或更新器的压缩数据当成可清理项。",
                    "通用发现", "\uE7FC", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, safeTargets));
            }
            if (state.GenericOther.Count > 0)
            {
                rules.Add(MakeRule("auto_appdata_other", "自动发现：缓存中的其他文件（需确认）",
                    "自动发现的 Cache/Temp 目录中，除明确垃圾后缀外的旧文件（图片、字体、音视频、文档、模型、程序或未知文件等）。它们不一定是垃圾，默认不勾选；请点“查看文件”确认后再自行勾选，清理时使用“备份后删除”。Local Storage、Network、Dictionaries、Cookies 等持久数据目录不在扫描范围内。",
                    "通用发现", "\uE7FC", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, state.GenericOther));
            }
            if (state.Updaters.Count > 0)
            {
                rules.Add(MakeRule("auto_appdata_updater", "自动发现：更新下载残留（需确认）",
                    "自动发现的更新器目录（updater/updates/update-cache/XX-Updater 等）中超过 2 天的安装包、补丁与未完成下载（exe/msi/zip/rar/7z/part 等）。默认不勾选；清理后下次更新可能需要重新下载。不会把 *.gz 等更新数据包当作安装包。",
                    "通用发现", "\uE896", "#FFB454", RiskLevel.Confirm, DeleteMode.Recycle, false, null, state.Updaters));
            }
            return rules;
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

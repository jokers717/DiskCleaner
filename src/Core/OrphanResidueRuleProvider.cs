using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    /// <summary>
    /// 借鉴 dsh-disk-cleanup 的“疑似卸载残留”判断：目录超过 180 天没有更新、系统“已安装程序”登记里
    /// 找不到同名程序、目录里仍留有缓存/日志/旧安装包类文件，并且不含存档标记时，才作为“需复核”候选。
    /// 只列出其中明确属于日志/临时/旧包的文件，默认不勾选。
    /// </summary>
    public class OrphanResidueRuleProvider
    {
        public const int MinAgeDays = 180;
        private const int InspectBudget = 800;

        private static readonly HashSet<string> JunkDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cache", "caches", "code cache", "gpucache", "shadercache", "log", "logs", "crashpad",
            "crashdumps", "crash", "dumps", "installer", "installers", "installcache", "update", "updates",
            "updatecache", "updater", "temp", "tmp", "cache2", "cache data", "cacheddata", "disk cache"
        };

        private static readonly HashSet<string> JunkExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".log", ".tmp", ".temp", ".cache", ".dmp", ".mdmp", ".hdmp", ".etl", ".trace", ".old", ".bak",
            ".pdb", ".exe", ".msi", ".msix", ".msixbundle", ".cab", ".zip", ".7z", ".rar", ".nupkg"
        };

        private static readonly HashSet<string> SaveDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "save", "saves", "savedata", "save data", "saved games", "savedgames", "savegame", "savegames",
            "saveslot", "saveslots", "存档", "游戏存档", "存档数据", "云存档"
        };

        private static readonly HashSet<string> SaveExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".sav", ".save", ".sl2", ".sl", ".rpgsave", ".rvdata2", ".rxdata", ".srm", ".esv", ".ess", ".fos", ".co2"
        };

        private static readonly string[] ResidualPatterns = new string[]
        {
            "*.log", "*.tmp", "*.temp", "*.cache", "*.dmp", "*.mdmp", "*.hdmp", "*.etl", "*.trace",
            "*.old", "*.bak", "*.pdb", "*.exe", "*.msi", "*.msix", "*.msixbundle", "*.cab", "*.zip",
            "*.7z", "*.rar", "*.nupkg"
        };

        // 大厂商或系统自带的目录往往包含多个产品，名称和已安装登记对不上，不适合按目录名判断“残留”。
        private static readonly HashSet<string> SkipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "windows", "packages", "programs", "programdata", "connecteddevicesplatform", "comms",
            "crashdumps", "crashreportclient", "crashrpt", "errorreporter", "sentry", "squirreltemp", "finchtemp",
            "placeholdertilelogfolder", "publishers", "virtualstore", "temp", "tmp", "cache", "caches",
            "applicationhistory", "inetcache", "inetcookies", "inetcookieslow", "cryptneturlcache", "history",
            "temporary internet files", "chromeextensioncache", "google", "tencent", "adobe", "nvidia", "intel",
            "apple", "kingsoft", "baidu", "netease", "jetbrains", "unity", "unity3d", "autodesk", "solidworks",
            "oracle", "dell", "lenovo", "hp", "realtek", "asus", "acer", "samsung", "xiaomi", "huawei",
            "alibaba", "360", "mozilla", "vivaldi", "steam", "discord", "slack", "zoom", "spotify", "everything",
            "nodejs", "npm", "npm-cache", "pip", "nuget", "dotnet", "sogou", "wps", "thunder", "xunlei", "qq",
            "wechat", "weixin", "dingtalk", "feishu", "lark", "bytedance", "tobii", "dsh", "diskcleaner",
            "origin", "epicgameslauncher", "ubisoft", "gog", "riot games", "riot client", "overwolf", "curseforge",
            "packages", "onedrive", "dropbox", "googledrive", "iclouddrive", "nutstore"
        };

        private readonly PathService _paths;

        public OrphanResidueRuleProvider(PathService paths)
        {
            _paths = paths;
        }

        public List<CleanupRule> BuildForDrive(char drive)
        {
            List<CleanupRule> rules = new List<CleanupRule>();
            if (char.ToUpperInvariant(drive) != 'C') return rules;

            List<string> installedKeys;
            try
            {
                AppUninstallService service = new AppUninstallService(null);
                List<InstalledApp> apps = service.ReadInstalledApps(false);
                installedKeys = new List<string>();
                for (int i = 0; i < apps.Count; i++)
                {
                    AddKey(installedKeys, apps[i].Name);
                    AddKey(installedKeys, apps[i].Publisher);
                }
            }
            catch
            {
                // 无法读取“已安装程序”登记时宁可不报残留，避免把仍在使用的软件误判为卸载残留。
                return rules;
            }
            if (installedKeys.Count == 0) return rules;

            List<string> roots = new List<string>();
            if (!string.IsNullOrEmpty(_paths.LocalAppData)) roots.Add(_paths.LocalAppData);
            if (!string.IsNullOrEmpty(_paths.RoamingAppData)) roots.Add(_paths.RoamingAppData);
            if (!string.IsNullOrEmpty(_paths.UserProfile))
            {
                string localLow = Path.Combine(_paths.UserProfile, "AppData", "LocalLow");
                if (Directory.Exists(localLow)) roots.Add(localLow);
            }

            DateTime cutoff = DateTime.UtcNow.AddDays(-MinAgeDays);
            List<CleanupTarget> targets = new List<CleanupTarget>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int r = 0; r < roots.Count; r++)
            {
                string[] children;
                try { children = Directory.GetDirectories(roots[r]); }
                catch { continue; }
                Array.Sort(children, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < children.Length; i++)
                {
                    string dir;
                    try { dir = PathService.NormalizePath(children[i]); } catch { continue; }
                    if (dir.Length == 0) continue;
                    string name = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name)) continue;
                    if (SkipNames.Contains(name) || FileSafetyClassifier.IsProtectedDirectoryName(name)) continue;
                    if (SafetyGuard.IsReparseOrPlaceholder(dir)) continue;
                    if (IsProbablyInstalled(name, installedKeys)) continue;
                    try
                    {
                        if (Directory.GetLastWriteTimeUtc(dir) > cutoff) continue;
                    }
                    catch { continue; }
                    if (!LooksLikeOrphanResidue(dir, cutoff)) continue;
                    if (!seen.Add(dir)) continue;

                    CleanupTarget target = new CleanupTarget();
                    target.Root = dir;
                    target.Label = "疑似卸载残留";
                    target.IncludePatterns = ResidualPatterns;
                    target.ExcludePatterns = null;
                    target.Recursive = true;
                    target.MinAgeDays = 0;
                    target.AllowTextFiles = false;
                    target.AllowPackageFiles = true;
                    targets.Add(target);
                }
            }

            if (targets.Count == 0) return rules;

            CleanupRule rule = new CleanupRule();
            rule.Id = "orphan_residue_c";
            rule.Name = "疑似卸载残留（需复核）";
            rule.Description = "在 AppData（Local / Roaming / LocalLow）中发现超过 180 天未更新、系统“已安装程序”登记里找不到、仍留有日志/缓存/旧安装包等文件，且不含存档标记的目录。它们可能是卸载后留下的残留，也可能是便携软件的数据；默认不勾选，建议先点“查看文件”确认，清理时选择“备份后删除”。";
            rule.Category = "卸载残留";
            rule.Glyph = "\uE7BA";
            rule.AccentColor = "#FFB454";
            rule.Risk = RiskLevel.Confirm;
            rule.Kind = RuleKind.Files;
            rule.DeleteMode = DeleteMode.Recycle;
            rule.RequiresCheckConfirmation = false;
            rule.Targets = targets;
            rules.Add(rule);
            return rules;
        }

        private static void AddKey(List<string> keys, string text)
        {
            string key = NormalizeName(text);
            if (key.Length < 3) return;
            if (!keys.Contains(key)) keys.Add(key);
        }

        private static string NormalizeName(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
            }
            return builder.ToString();
        }

        private static bool IsProbablyInstalled(string dirName, List<string> installedKeys)
        {
            string key = NormalizeName(dirName);
            if (key.Length < 3) return true; // 名字太短无法判断，保守跳过
            for (int i = 0; i < installedKeys.Count; i++)
            {
                string installed = installedKeys[i];
                if (installed.Length < 3) continue;
                if (string.Equals(installed, key, StringComparison.Ordinal)) return true;
                if (installed.IndexOf(key, StringComparison.Ordinal) >= 0) return true;
                if (key.IndexOf(installed, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        public static bool LooksLikeOrphanResidue(string dir, DateTime cutoffUtc)
        {
            bool hasJunk = false;
            Stack<string> pending = new Stack<string>();
            pending.Push(dir);
            int visited = 0;
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                string[] entries;
                try { entries = Directory.GetFileSystemEntries(current); }
                catch { continue; }
                for (int i = 0; i < entries.Length; i++)
                {
                    visited++;
                    // 超过查看预算还无法确认的目录，保守地不当成残留。
                    if (visited > InspectBudget) return false;
                    string entry = entries[i];
                    string name;
                    FileAttributes attributes;
                    try
                    {
                        name = Path.GetFileName(entry);
                        attributes = File.GetAttributes(entry);
                    }
                    catch { continue; }
                    if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if ((attributes & FileAttributes.Offline) != 0) continue;
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        if (SaveDirectoryNames.Contains(name)) return false;
                        if (FileSafetyClassifier.IsProtectedDirectoryName(name)) return false;
                        try
                        {
                            if (Directory.GetLastWriteTimeUtc(entry) > cutoffUtc) return false;
                        }
                        catch { return false; }
                        if (JunkDirectoryNames.Contains(name)) hasJunk = true;
                        pending.Push(entry);
                    }
                    else
                    {
                        string extension = Path.GetExtension(name);
                        if (!string.IsNullOrEmpty(extension) && SaveExtensions.Contains(extension)) return false;
                        try
                        {
                            if (File.GetLastWriteTimeUtc(entry) > cutoffUtc) return false;
                        }
                        catch { continue; }
                        if (!string.IsNullOrEmpty(extension) && JunkExtensions.Contains(extension)) hasJunk = true;
                    }
                }
            }
            return hasJunk;
        }
    }
}

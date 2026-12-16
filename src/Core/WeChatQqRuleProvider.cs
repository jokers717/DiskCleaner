using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace DiskCleaner.Core
{
    public class WeChatQqRuleProvider
    {
        private readonly PathService _paths;

        public WeChatQqRuleProvider(PathService paths)
        {
            _paths = paths;
        }

        public List<CleanupRule> BuildRules()
        {
            List<CleanupRule> rules = new List<CleanupRule>();
            List<string> wechatRoots = FindWeChatRoots();
            List<string> qqRoots = FindQqRoots();

            List<CleanupTarget> wechatSafe = new List<CleanupTarget>();
            List<CleanupTarget> wechatMedia = new List<CleanupTarget>();
            for (int i = 0; i < wechatRoots.Count; i++)
            {
                AddWeChatAccountTargets(wechatRoots[i], wechatSafe, wechatMedia);
            }

            List<CleanupTarget> qqSafe = new List<CleanupTarget>();
            List<CleanupTarget> qqMedia = new List<CleanupTarget>();
            for (int i = 0; i < qqRoots.Count; i++)
            {
                AddQqAccountTargets(qqRoots[i], qqSafe, qqMedia);
            }

            if (wechatSafe.Count > 0)
            {
                rules.Add(MakeRule("wechat_safe", "微信缓存", "清理微信本地缓存与临时文件，不影响聊天记录、账号与数据库；清理前建议退出微信。",
                    "微信", "\uE8BD", "#31D6C4", RiskLevel.Safe, DeleteMode.Permanent, false, null, wechatSafe));
            }
            if (wechatMedia.Count > 0)
            {
                rules.Add(MakeRule("wechat_media", "微信聊天文件", "微信聊天中的图片、视频和接收文件，可能包含重要资料。清理前可在确认窗口选择直接删除或备份后删除，需手动确认。",
                    "微信", "\uE8BD", "#FF7AA8", RiskLevel.Confirm, DeleteMode.Recycle, true,
                    "该目录包含聊天图片、视频或接收文件，可能含有重要资料。清理前可在确认窗口选择直接删除或备份后删除，需要再次确认才会处理。", wechatMedia));
            }
            if (qqSafe.Count > 0)
            {
                rules.Add(MakeRule("qq_safe", "QQ缓存", "清理 QQ 本地网页缓存和临时文件，不影响聊天记录与账号数据；清理前建议退出 QQ。",
                    "QQ", "\uE8BD", "#4DA3FF", RiskLevel.Safe, DeleteMode.Permanent, false, null, qqSafe));
            }
            if (qqMedia.Count > 0)
            {
                rules.Add(MakeRule("qq_media", "QQ接收文件与图片", "QQ 接收的图片、视频和文件，可能包含重要资料。清理前可在确认窗口选择直接删除或备份后删除，需手动确认。",
                    "QQ", "\uE8BD", "#FF8E5E", RiskLevel.Confirm, DeleteMode.Recycle, true,
                    "该目录包含 QQ 接收的图片、视频或文件，可能含有重要资料。清理前可在确认窗口选择直接删除或备份后删除，需要再次确认才会处理。", qqMedia));
            }
            return rules;
        }

        private CleanupRule MakeRule(string id, string name, string description, string category, string glyph, string accent,
            RiskLevel risk, DeleteMode mode, bool requiresCheck, string warning, List<CleanupTarget> targets)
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

        private List<string> FindWeChatRoots()
        {
            List<string> candidates = new List<string>();
            List<string> docs = _paths.GetDocumentFolders();
            for (int i = 0; i < docs.Count; i++)
            {
                candidates.Add(Path.Combine(docs[i], "xwechat_files"));
                candidates.Add(Path.Combine(docs[i], "WeChat Files"));
            }
            List<string> driveRoots = GetFixedDriveRoots();
            for (int i = 0; i < driveRoots.Count; i++)
            {
                candidates.Add(Path.Combine(driveRoots[i], "xwechat_files"));
                candidates.Add(Path.Combine(driveRoots[i], "WeChat Files"));
            }

            string install = ReadRegistryString(Registry.CurrentUser, @"Software\Tencent\Weixin", "InstallPath");
            AddNearInstall(candidates, install, "xwechat_files");
            AddNearInstall(candidates, install, "WeChat Files");
            install = ReadRegistryString(Registry.CurrentUser, @"Software\Tencent\WeChat", "InstallPath");
            AddNearInstall(candidates, install, "WeChat Files");
            AddNearInstall(candidates, install, "xwechat_files");

            string fileSave = ReadRegistryString(Registry.CurrentUser, @"Software\Tencent\WeChat", "FileSavePath");
            if (!string.IsNullOrWhiteSpace(fileSave) && !fileSave.StartsWith("MyDocument", StringComparison.OrdinalIgnoreCase))
            {
                string normalized = PathService.NormalizePath(fileSave);
                if (normalized.Length > 0)
                {
                    candidates.Add(normalized);
                    candidates.Add(Path.Combine(normalized, "WeChat Files"));
                    candidates.Add(Path.Combine(normalized, "xwechat_files"));
                }
            }
            return ExistingUnique(candidates, "xwechat_files", "WeChat Files");
        }

        private List<string> FindQqRoots()
        {
            List<string> candidates = new List<string>();
            List<string> docs = _paths.GetDocumentFolders();
            for (int i = 0; i < docs.Count; i++)
            {
                candidates.Add(Path.Combine(docs[i], "Tencent Files"));
            }
            List<string> driveRoots = GetFixedDriveRoots();
            for (int i = 0; i < driveRoots.Count; i++)
            {
                candidates.Add(Path.Combine(driveRoots[i], "Tencent Files"));
            }
            return ExistingUnique(candidates, "Tencent Files");
        }

        private static void AddNearInstall(List<string> candidates, string installPath, string childName)
        {
            if (string.IsNullOrWhiteSpace(installPath)) return;
            string current = PathService.NormalizePath(installPath);
            for (int depth = 0; depth < 4 && current.Length > 0; depth++)
            {
                candidates.Add(Path.Combine(current, childName));
                if (string.Equals(Path.GetFileName(current), childName, StringComparison.OrdinalIgnoreCase)) candidates.Add(current);
                string parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase)) break;
                current = parent;
            }
        }

        private static List<string> ExistingUnique(List<string> candidates, params string[] acceptedNames)
        {
            List<string> result = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                string normalized = PathService.NormalizePath(candidates[i]);
                if (normalized.Length == 0 || !Directory.Exists(normalized)) continue;
                string name = Path.GetFileName(normalized);
                bool accepted = false;
                for (int n = 0; n < acceptedNames.Length; n++)
                {
                    if (string.Equals(name, acceptedNames[n], StringComparison.OrdinalIgnoreCase)) { accepted = true; break; }
                }
                if (!accepted) continue;
                if (ContainsIgnoreCase(result, normalized)) continue;
                result.Add(normalized);
            }
            return result;
        }

        private static bool ContainsIgnoreCase(List<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void AddWeChatAccountTargets(string root, List<CleanupTarget> safe, List<CleanupTarget> media)
        {
            string[] accounts;
            try { accounts = Directory.GetDirectories(root); }
            catch { return; }
            bool newLayout = string.Equals(Path.GetFileName(root), "xwechat_files", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < accounts.Length; i++)
            {
                string account = accounts[i];
                string accountName = Path.GetFileName(account);
                if (IsReparse(account)) continue;
                if (newLayout)
                {
                    if (IsOneOf(accountName, "all_users", "backup", "backupfiles", "temp")) continue;
                    bool hasMarker = Directory.Exists(Path.Combine(account, "cache")) ||
                                     Directory.Exists(Path.Combine(account, "msg")) ||
                                     Directory.Exists(Path.Combine(account, "db_storage"));
                    if (!hasMarker) continue;
                    AddDirectory(safe, Path.Combine(account, "cache"));
                    AddDirectory(safe, Path.Combine(account, "temp"));
                    AddDirectory(media, Path.Combine(account, "msg", "attach"));
                    AddDirectory(media, Path.Combine(account, "msg", "file"));
                    AddDirectory(media, Path.Combine(account, "msg", "video"));
                }
                else
                {
                    if (IsOneOf(accountName, "all users", "all_users", "applet", "wmpf", "backup", "backupfiles")) continue;
                    string fileStorage = Path.Combine(account, "FileStorage");
                    if (!Directory.Exists(fileStorage)) continue;
                    AddDirectory(safe, Path.Combine(fileStorage, "Cache"));
                    AddDirectory(safe, Path.Combine(fileStorage, "Temp"));
                    AddDirectory(media, Path.Combine(fileStorage, "Image"));
                    AddDirectory(media, Path.Combine(fileStorage, "Video"));
                    AddDirectory(media, Path.Combine(fileStorage, "File"));
                }
            }
        }

        private static void AddQqAccountTargets(string root, List<CleanupTarget> safe, List<CleanupTarget> media)
        {
            string[] accounts;
            try { accounts = Directory.GetDirectories(root); }
            catch { return; }
            for (int i = 0; i < accounts.Length; i++)
            {
                string account = accounts[i];
                string accountName = Path.GetFileName(account);
                if (IsReparse(account)) continue;
                if (IsOneOf(accountName, "all users", "all_users")) continue;
                bool hasMarker = Directory.Exists(Path.Combine(account, "AppWebCache")) ||
                                 Directory.Exists(Path.Combine(account, "nt_qq")) ||
                                 Directory.Exists(Path.Combine(account, "Image")) ||
                                 Directory.Exists(Path.Combine(account, "FileRecv"));
                if (!hasMarker) continue;
                AddDirectory(safe, Path.Combine(account, "AppWebCache"));
                AddDirectory(safe, Path.Combine(account, "nt_qq", "nt_temp"));
                AddDirectory(media, Path.Combine(account, "Image"));
                AddDirectory(media, Path.Combine(account, "Video"));
                AddDirectory(media, Path.Combine(account, "FileRecv"));
            }
        }

        private static bool IsOneOf(string value, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(value, names[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool IsReparse(string directory)
        {
            try
            {
                return (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0;
            }
            catch { return true; }
        }

        private static void AddDirectory(List<CleanupTarget> targets, string path)
        {
            string normalized = PathService.NormalizePath(path);
            if (normalized.Length == 0 || !Directory.Exists(normalized)) return;
            for (int i = 0; i < targets.Count; i++)
            {
                if (string.Equals(targets[i].Root, normalized, StringComparison.OrdinalIgnoreCase)) return;
            }
            CleanupTarget target = new CleanupTarget();
            target.Root = normalized;
            target.Label = "微信/QQ 数据目录";
            targets.Add(target);
        }

        private static List<string> GetFixedDriveRoots()
        {
            List<string> roots = new List<string>();
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    try
                    {
                        if (drives[i].DriveType == DriveType.Fixed && drives[i].IsReady)
                        {
                            roots.Add(PathService.NormalizePath(drives[i].RootDirectory.FullName) + "\\");
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return roots;
        }

        private static string ReadRegistryString(RegistryKey root, string subKey, string valueName)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKey, false))
                {
                    if (key == null) return null;
                    return key.GetValue(valueName) as string;
                }
            }
            catch { return null; }
        }
    }
}

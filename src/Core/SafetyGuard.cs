using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    public static class SafetyGuard
    {
        private const int FileAttributeRecallOnOpen = 0x00040000;
        private const int FileAttributeRecallOnDataAccess = 0x00400000;

        private static readonly string[] ForbiddenTopNames = new string[]
        {
            "windows", "program files", "program files (x86)", "programdata", "boot", "recovery",
            "perflogs", "system volume information", "$recycle.bin", "config.msi", "$winreagent",
            "$windows.~bt", "$windows.~ws", "windows.old", "msocache", "$sysreset", "$extend"
        };

        // 只允许这些明确的 Windows 子目录作为清理根；C:\Windows 本身和其余子目录仍然禁止。
        private static readonly string[] AllowedWindowsCleanupRelative = new string[]
        {
            "temp", "logs", "minidump", "softwaredistribution\\download", "softwaredistribution\\logs",
            "prefetch", "livekernelreports",
            "serviceprofiles\\networkservice\\appdata\\local\\microsoft\\windows\\deliveryoptimization"
        };

        // ProgramData 只允许明确的机器级 WER 报告目录；其余只允许“目录语义名”匹配的垃圾目录，
        // 并且至少要位于厂商子目录之下（不能把 ProgramData 顶层厂商目录本身当清理根）。
        private static readonly string[] AllowedProgramDataExplicitRelative = new string[]
        {
            "microsoft\\windows\\wer\\reportarchive", "microsoft\\windows\\wer\\reportqueue",
            "microsoft\\windows\\wer\\temp"
        };

        private static readonly string[] AllowedProgramDataSemanticLeafNames = new string[]
        {
            "cache", "caches", "cache2", "cache data", "cacheddata", "cache-data", "disk cache",
            "crashpad", "temp", "tmp", "临时", "临时文件", "缓存",
            "thumbnailcache", "thumbnail cache", "thumbnail_cache", "thumbnails", "thumbcache", "thumbs", "缩略图", "缩略图缓存",
            "log", "logs", "logfile", "logfiles", "crash", "crashdumps", "crash dump",
            "crash reports", "crashreports", "dumps", "dumpfiles", "userlog", "debug logs",
            "debuglogs", "error logs", "errorlogs", "trace", "traces", "日志",
            "gpucache", "shadercache", "grshadercache", "graphitedawncache", "dawngraphitecache",
            "dawnwebgpucache", "dawncache", "media cache", "component_crx_cache", "extensions_crx_cache",
            "cachestorage", "scriptcache", "code cache"
        };

        private static readonly string[] BlockedFileNames = new string[]
        {
            "pagefile.sys", "hiberfil.sys", "swapfile.sys", "bootmgr", "bootnxt", "ntuser.dat", "ntuser.ini",
            "dumpstack.log", "dumpstack.log.tmp", "winnt.bmt", "winnt.os"
        };

        public static bool IsReparseOrPlaceholder(FileAttributes attributes)
        {
            int raw = (int)attributes;
            if ((attributes & FileAttributes.ReparsePoint) != 0) return true;
            if ((attributes & FileAttributes.Offline) != 0) return true;
            if ((raw & FileAttributeRecallOnOpen) != 0) return true;
            if ((raw & FileAttributeRecallOnDataAccess) != 0) return true;
            return false;
        }

        public static bool IsReparseOrPlaceholder(string path)
        {
            try
            {
                return IsReparseOrPlaceholder(File.GetAttributes(path));
            }
            catch
            {
                return true;
            }
        }

        public static bool IsBlockedFileName(string path)
        {
            if (string.IsNullOrEmpty(path)) return true;
            string name;
            try { name = Path.GetFileName(path); } catch { return true; }
            if (string.IsNullOrEmpty(name)) return true;
            for (int i = 0; i < BlockedFileNames.Length; i++)
            {
                if (string.Equals(name, BlockedFileNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static List<string> GetProtectedUserFolders()
        {
            List<string> folders = new List<string>();
            AddFolder(folders, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            AddFolder(folders, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddFolder(folders, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddFolder(folders, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            AddFolder(folders, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
            AddFolder(folders, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            AddFolder(folders, Environment.GetFolderPath(Environment.SpecialFolder.Favorites));
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            if (!string.IsNullOrEmpty(userProfile))
            {
                AddFolder(folders, Path.Combine(userProfile, "Documents"));
                AddFolder(folders, Path.Combine(userProfile, "Desktop"));
                AddFolder(folders, Path.Combine(userProfile, "Downloads"));
                AddFolder(folders, Path.Combine(userProfile, "Pictures"));
                AddFolder(folders, Path.Combine(userProfile, "Music"));
                AddFolder(folders, Path.Combine(userProfile, "Videos"));
                AddFolder(folders, Path.Combine(userProfile, "OneDrive"));
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (!string.IsNullOrEmpty(appData))
                {
                    AddFolder(folders, Path.Combine(appData, "Microsoft", "Windows", "Start Menu"));
                    AddFolder(folders, Path.Combine(appData, "Microsoft", "Templates"));
                }
            }
            AddFolder(folders, oneDrive);
            if (!string.IsNullOrEmpty(oneDrive))
            {
                AddFolder(folders, Path.Combine(oneDrive, "文档"));
                AddFolder(folders, Path.Combine(oneDrive, "Documents"));
                AddFolder(folders, Path.Combine(oneDrive, "桌面"));
                AddFolder(folders, Path.Combine(oneDrive, "Desktop"));
            }
            return folders;
        }

        private static void AddFolder(List<string> folders, string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            string normalized = PathService.NormalizePath(folder);
            if (normalized.Length == 0) return;
            foreach (string existing in folders)
            {
                if (string.Equals(existing, normalized, StringComparison.OrdinalIgnoreCase)) return;
            }
            folders.Add(normalized);
        }

        public static bool IsDangerousRoot(string root)
        {
            string normalized = PathService.NormalizePath(root);
            if (normalized.Length == 0) return true;
            string driveRoot;
            try { driveRoot = Path.GetPathRoot(normalized); } catch { return true; }
            if (string.IsNullOrEmpty(driveRoot)) return true;
            string normalizedDrive = PathService.NormalizePath(driveRoot);
            if (string.Equals(normalized, normalizedDrive, StringComparison.OrdinalIgnoreCase)) return true;

            string relative = normalized.Substring(normalizedDrive.Length).TrimStart('\\');
            if (relative.Length == 0) return true;
            string firstSegment = relative.Split('\\')[0];
            if (string.Equals(firstSegment, "windows", StringComparison.OrdinalIgnoreCase))
            {
                string windowsDirectory = PathService.NormalizePath(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows));
                if (windowsDirectory.Length > 0 && PathService.IsSameOrUnder(normalized, windowsDirectory) &&
                    normalized.Length > windowsDirectory.Length)
                {
                    string windowsRelative = normalized.Substring(windowsDirectory.Length).TrimStart('\\');
                    for (int i = 0; i < AllowedWindowsCleanupRelative.Length; i++)
                    {
                        if (string.Equals(windowsRelative, AllowedWindowsCleanupRelative[i], StringComparison.OrdinalIgnoreCase))
                            return false;
                    }
                }
                return true;
            }
            if (string.Equals(firstSegment, "programdata", StringComparison.OrdinalIgnoreCase))
            {
                string programData = PathService.NormalizePath(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
                if (programData.Length > 0 && PathService.IsSameOrUnder(normalized, programData) &&
                    normalized.Length > programData.Length &&
                    IsAllowedProgramDataCleanupRelative(normalized.Substring(programData.Length).TrimStart('\\')))
                    return false;
                return true;
            }
            for (int i = 0; i < ForbiddenTopNames.Length; i++)
            {
                if (string.Equals(firstSegment, ForbiddenTopNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }

            List<string> protectedFolders = GetProtectedUserFolders();
            for (int i = 0; i < protectedFolders.Count; i++)
            {
                string protectedFolder = protectedFolders[i];
                if (string.Equals(normalized, protectedFolder, StringComparison.OrdinalIgnoreCase)) return true;
                // A cleanup root must never be an ancestor of a user folder.
                if (PathService.IsSameOrUnder(protectedFolder, normalized)) return true;
            }
            return false;
        }

        private static bool IsAllowedProgramDataCleanupRelative(string relative)
        {
            if (string.IsNullOrEmpty(relative)) return false;
            for (int i = 0; i < AllowedProgramDataExplicitRelative.Length; i++)
            {
                if (string.Equals(relative, AllowedProgramDataExplicitRelative[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            string[] parts = relative.Split('\\');
            // 至少两级：顶层厂商目录本身不能被当成垃圾根（即使名字叫 Cache）。
            if (parts.Length < 2) return false;
            string leaf = parts[parts.Length - 1];
            for (int i = 0; i < AllowedProgramDataSemanticLeafNames.Length; i++)
            {
                if (string.Equals(leaf, AllowedProgramDataSemanticLeafNames[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return AppJunkRuleProvider.IsUpdaterDirectoryName(leaf);
        }

        public static bool IsSafeCleanupRoot(string root)
        {
            return !IsDangerousRoot(root) && Directory.Exists(root);
        }

        public static string GetDriveRootForPath(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                return PathService.NormalizePath(root);
            }
            catch
            {
                return string.Empty;
            }
        }

        public static bool HasUnsafeSegment(string root, string file)
        {
            string r = PathService.NormalizePath(root);
            string current = PathService.NormalizePath(file);
            if (r.Length == 0 || current.Length == 0) return true;
            if (!PathService.IsSameOrUnder(current, r)) return true;
            int guard = 0;
            while (current.Length > 0 && guard++ < 256)
            {
                if (IsReparseOrPlaceholder(current)) return true;
                if (string.Equals(current, r, StringComparison.OrdinalIgnoreCase)) return false;
                string parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase)) return true;
                if (!PathService.IsSameOrUnder(parent, r)) return true;
                current = parent;
            }
            return true;
        }
    }
}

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
            "temp", "logs", "minidump", "softwaredistribution\\download", "softwaredistribution\\logs"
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

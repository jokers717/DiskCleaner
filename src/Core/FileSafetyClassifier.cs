using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    /// <summary>
    /// 逐文件判定是否属于可自动清理的低风险内容。即使文件位于缓存目录，
    /// 也会跳过安装包、程序、文档、配置和数据库等可能包含用户数据的文件。
    /// </summary>
    public static class FileSafetyClassifier
    {
        private static readonly HashSet<string> BlockedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".com", ".msi", ".msp", ".msu", ".cab", ".dll", ".sys", ".ocx", ".cpl", ".scr", ".drv", ".efi",
            ".lnk", ".url", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".reg",
            ".inf", ".ini", ".cfg", ".config", ".manifest", ".xml", ".json", ".db", ".sqlite", ".sqlite3", ".mdb", ".accdb",
            ".pst", ".ost", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".pdf", ".rtf", ".odt", ".ods", ".odp",
            ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".zst", ".lz4", ".iso", ".img", ".vhd", ".vhdx", ".txt",
            // 应用素材、字体、模型、着色器和音视频/图片即使出现在 Cache 目录里也可能是程序运行必需的资源，
            // 或者用户的创作素材，不能当缓存删除。
            ".ttf", ".otf", ".ttc", ".woff", ".woff2", ".eot", ".fon", ".fnt",
            ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".ico", ".svg", ".psd", ".heic",
            ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma", ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm",
            ".frag", ".vert", ".geom", ".comp", ".glsl", ".hlsl", ".wgsl", ".spv", ".shader", ".xshader",
            ".material", ".mesh", ".model", ".fbx", ".obj", ".blend", ".glb", ".gltf", ".pak", ".bundle", ".asset",
            ".cs", ".py", ".java", ".cpp", ".h", ".hpp", ".md", ".html", ".htm", ".css"
        };

        // 缩略图是系统或应用可以自动重建的派生图片；只有文件名明确带 thumb / 缩略图 的才放行，
        // 并且仍然要经过文件头检查，防止伪装扩展名的程序或压缩包混入。
        private static readonly HashSet<string> ThumbnailExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".ico", ".tif", ".tiff",
            ".db", ".db-wal", ".db-shm", ".dat", ".cache", ".tmp", ".thumb", ".thumbs", ""
        };

        // 借鉴 dsh-disk-cleanup：游戏存档、浏览器隐私数据库、凭据/钱包文件无论在哪条规则、
        // 即使规则允许了“其他文件/安装包”，也一律不作为清理候选。
        private static readonly HashSet<string> ProtectedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cookies", "login data", "web data", "history", "bookmarks", "preferences", "local state",
            "wallet.dat", "logins.json", "key3.db", "key4.db", "cert9.db", "cert8.db", "places.sqlite",
            "cookies.sqlite", "formhistory.sqlite", "signons.sqlite", "downloads.sqlite"
        };

        private static readonly HashSet<string> ProtectedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".sav", ".save", ".sl2", ".sl", ".rpgsave", ".rvdata2", ".rxdata", ".srm", ".esv", ".ess", ".fos", ".co2",
            ".kdbx", ".pem", ".key", ".pfx", ".p12", ".ovpn"
        };

        // 存档目录与云同步目录不进入扫描递归，避免把用户数据当缓存。
        private static readonly HashSet<string> ProtectedDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "save", "saves", "savedata", "saved games", "savegame", "savegames", "saveslot", "saveslots",
            "存档", "游戏存档", "onedrive", "onedrivetemp", "dropbox", "google drive", "googledrive",
            "iclouddrive", "icloud drive", "坚果云", "nutstore"
        };

        public static bool IsAlwaysProtectedFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return true;
            string name;
            try { name = Path.GetFileName(filePath); } catch { return true; }
            if (string.IsNullOrEmpty(name)) return true;
            if (name.StartsWith(".env", StringComparison.OrdinalIgnoreCase)) return true;
            if (ProtectedFileNames.Contains(name)) return true;
            string extension;
            try { extension = Path.GetExtension(name); } catch { extension = string.Empty; }
            return !string.IsNullOrEmpty(extension) && ProtectedExtensions.Contains(extension);
        }

        public static bool IsProtectedDirectoryName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return ProtectedDirectoryNames.Contains(name);
        }

        private static bool IsThumbnailCacheFile(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.IndexOf("thumb", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("缩略图", StringComparison.Ordinal) < 0) return false;
            return ThumbnailExtensions.Contains(Path.GetExtension(name));
        }

        public static bool IsAllowedBySafety(string filePath, CleanupTarget target)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string name = Path.GetFileName(filePath);
            if (target != null)
            {
                if (target.ExcludePatterns != null && target.ExcludePatterns.Length > 0 &&
                    FileSystemScanner.MatchesAny(name, target.ExcludePatterns)) return false;
                if (IsAlwaysProtectedFile(filePath)) return false;
                if (target.AllowPackageFiles) return true;
                if (target.AllowProtectedFiles) return true;
            }
            string extension = Path.GetExtension(name);
            if (IsThumbnailCacheFile(name)) return !HasUnsafeHeader(filePath);
            if (target != null && target.AllowTextFiles &&
                string.Equals(extension, ".txt", StringComparison.OrdinalIgnoreCase))
            {
                return !HasUnsafeHeader(filePath);
            }
            if (!string.IsNullOrEmpty(extension) && BlockedExtensions.Contains(extension)) return false;
            return !HasUnsafeHeader(filePath);
        }

        public static string GetRejectionReason(string filePath, CleanupTarget target)
        {
            if (target != null && target.ExcludePatterns != null &&
                FileSystemScanner.MatchesAny(Path.GetFileName(filePath), target.ExcludePatterns))
                return "命中排除规则（可能是安装包、备份或重要文件）";
            if (IsAlwaysProtectedFile(filePath)) return "用户存档、浏览器隐私数据或凭据文件，始终受保护";
            if (target != null && (target.AllowPackageFiles || target.AllowProtectedFiles)) return string.Empty;
            string extension = Path.GetExtension(filePath);
            if (IsThumbnailCacheFile(Path.GetFileName(filePath)))
                return HasUnsafeHeader(filePath) ? "文件头表明它是程序、安装包、文档或数据库" : string.Empty;
            if (target != null && target.AllowTextFiles &&
                string.Equals(extension, ".txt", StringComparison.OrdinalIgnoreCase))
            {
                return HasUnsafeHeader(filePath) ? "文件头表明它是程序、安装包、文档或数据库" : string.Empty;
            }
            if (!string.IsNullOrEmpty(extension) && BlockedExtensions.Contains(extension))
                return "文件类型属于安装包、程序、文档、配置、压缩包或应用素材资源";
            if (HasUnsafeHeader(filePath)) return "文件头表明它是程序、安装包、文档或数据库";
            return string.Empty;
        }

        private static bool HasUnsafeHeader(string filePath)
        {
            byte[] buffer = new byte[16];
            int read = 0;
            try
            {
                using (FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    read = stream.Read(buffer, 0, buffer.Length);
                }
            }
            catch (Exception ex)
            {
                // 被其他程序占用、无法读取文件头：不是危险文件，按后缀白名单放行，
                // 留给清理阶段报告“被占用已跳过”（不会结束任何进程）。
                if (DirectDeleteHelper.IsInUseException(ex)) return false;
                return true;
            }
            if (read <= 0) return false;
            if (read >= 2 && buffer[0] == (byte)'M' && buffer[1] == (byte)'Z') return true;
            if (read >= 4 && buffer[0] == (byte)'P' && buffer[1] == (byte)'K' &&
                (buffer[2] == 3 || buffer[2] == 5 || buffer[2] == 7) && (buffer[3] == 4 || buffer[3] == 6 || buffer[3] == 8)) return true;
            if (read >= 4 && buffer[0] == (byte)'%' && buffer[1] == (byte)'P' && buffer[2] == (byte)'D' && buffer[3] == (byte)'F') return true;
            if (read >= 4 && buffer[0] == 0xD0 && buffer[1] == 0xCF && buffer[2] == 0x11 && buffer[3] == 0xE0) return true;
            if (read >= 4 && buffer[0] == (byte)'R' && buffer[1] == (byte)'a' && buffer[2] == (byte)'r' && buffer[3] == (byte)'!') return true;
            if (read >= 6 && buffer[0] == 0x37 && buffer[1] == 0x7A && buffer[2] == 0xBC && buffer[3] == 0xAF && buffer[4] == 0x27 && buffer[5] == 0x1C) return true;
            if (read >= 4 && buffer[0] == (byte)'M' && buffer[1] == (byte)'S' && buffer[2] == (byte)'C' && buffer[3] == (byte)'F') return true;
            if (read >= 2 && buffer[0] == 0x1F && buffer[1] == 0x8B) return true;
            if (read >= 3 && buffer[0] == (byte)'B' && buffer[1] == (byte)'Z' && buffer[2] == (byte)'h') return true;
            if (read >= 6 && buffer[0] == 0xFD && buffer[1] == (byte)'7' && buffer[2] == (byte)'z' && buffer[3] == (byte)'X' && buffer[4] == (byte)'Z' && buffer[5] == 0) return true;
            if (read >= 15 && buffer[0] == (byte)'S' && buffer[1] == (byte)'Q' && buffer[2] == (byte)'L' && buffer[3] == (byte)'i' &&
                buffer[4] == (byte)'t' && buffer[5] == (byte)'e' && buffer[6] == (byte)' ' && buffer[7] == (byte)'f' &&
                buffer[8] == (byte)'o' && buffer[9] == (byte)'r' && buffer[10] == (byte)'m' && buffer[11] == (byte)'a' &&
                buffer[12] == (byte)'t' && buffer[13] == (byte)' ' && buffer[14] == (byte)'3') return true;
            return false;
        }
    }
}

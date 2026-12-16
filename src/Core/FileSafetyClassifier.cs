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
            ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".zst", ".lz4", ".iso", ".img", ".vhd", ".vhdx", ".txt"
        };

        public static bool IsAllowedBySafety(string filePath, CleanupTarget target)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string name = Path.GetFileName(filePath);
            if (target != null)
            {
                if (target.ExcludePatterns != null && target.ExcludePatterns.Length > 0 &&
                    FileSystemScanner.MatchesAny(name, target.ExcludePatterns)) return false;
                if (target.AllowPackageFiles) return true;
            }
            string extension = Path.GetExtension(name);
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
            string extension = Path.GetExtension(filePath);
            if (target != null && target.AllowTextFiles &&
                string.Equals(extension, ".txt", StringComparison.OrdinalIgnoreCase))
            {
                return HasUnsafeHeader(filePath) ? "文件头表明它是程序、安装包、文档或数据库" : string.Empty;
            }
            if (!string.IsNullOrEmpty(extension) && BlockedExtensions.Contains(extension))
                return "文件类型属于安装包、程序、文档、配置或压缩包";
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
            catch
            {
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

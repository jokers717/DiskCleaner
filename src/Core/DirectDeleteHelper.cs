using System;
using System.IO;

namespace DiskCleaner.Core
{
    public static class DirectDeleteHelper
    {
        public const string InUseMessage = "文件正被其他程序占用，已跳过（不会结束任何进程；请关闭相关程序后重试）";

        /// <summary>判断删除/移动失败是否因为文件正被其他进程占用（共享冲突/锁冲突）。</summary>
        public static bool IsInUseException(Exception ex)
        {
            if (ex == null) return false;
            int code = ex.HResult & 0xFFFF;
            if (ex is IOException && (code == 32 || code == 33)) return true;
            string message = ex.Message ?? string.Empty;
            return message.IndexOf("being used by another process", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("正由另一进程使用", StringComparison.Ordinal) >= 0
                || message.IndexOf("另一个程序正在使用", StringComparison.Ordinal) >= 0
                || message.IndexOf("正由另一程序使用", StringComparison.Ordinal) >= 0;
        }

        public static bool TryDeleteFile(string path, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    error = "文件不存在";
                    return false;
                }
                string normalized = PathService.NormalizePath(path);
                if (SafetyGuard.IsBlockedFileName(normalized))
                {
                    error = "系统保护文件";
                    return false;
                }
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint)
                {
                    error = "拒绝删除重解析点";
                    return false;
                }
                if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                File.Delete(path);
                if (File.Exists(path))
                {
                    error = "删除后文件仍然存在";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = IsInUseException(ex) ? InUseMessage : ex.Message;
                return false;
            }
        }

        public static bool TryDeleteDirectory(string path, out string error)
        {
            return TryDeleteDirectory(path, false, out error);
        }

        public static bool TryDeleteDirectory(string path, bool allowProgramDataResidue, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                {
                    error = "目录不存在";
                    return false;
                }
                string normalized = PathService.NormalizePath(path);
                if (SafetyGuard.IsDangerousRoot(normalized))
                {
                    if (!allowProgramDataResidue || !IsProgramDataResidueSubdirectory(normalized))
                    {
                        error = "拒绝删除受保护的根目录";
                        return false;
                    }
                }
                return DeleteDirectoryInternal(path, ref error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool IsProgramDataResidueSubdirectory(string normalized)
        {
            string programData = PathService.NormalizePath(new PathService().ProgramData);
            if (programData.Length == 0) return false;
            if (!PathService.IsSameOrUnder(normalized, programData)) return false;
            string relative = normalized.Substring(programData.Length).TrimStart('\\');
            if (relative.Length == 0) return false;
            string[] segments = relative.Split('\\');
            if (segments.Length < 2) return false;
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i].Length == 0) return false;
            }
            return true;
        }

        private static bool DeleteDirectoryInternal(string path, ref string error)
        {
            string[] files = Directory.GetFiles(path);
            for (int i = 0; i < files.Length; i++)
            {
                string fileError;
                if (!TryDeleteFile(files[i], out fileError))
                {
                    error = fileError + ": " + files[i];
                    return false;
                }
            }
            string[] directories = Directory.GetDirectories(path);
            for (int i = 0; i < directories.Length; i++)
            {
                FileAttributes attributes = File.GetAttributes(directories[i]);
                if ((attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint)
                {
                    error = "拒绝删除包含重解析点的目录: " + directories[i];
                    return false;
                }
                if (!DeleteDirectoryInternal(directories[i], ref error)) return false;
            }
            Directory.Delete(path, false);
            return true;
        }
    }
}

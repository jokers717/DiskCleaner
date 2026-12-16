using System;
using System.Diagnostics;
using System.IO;

namespace DiskCleaner.Core
{
    public static class ShellService
    {
        public const string RecycleBinShellTarget = "shell:RecycleBinFolder";

        public static bool OpenLocation(string path, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "路径为空。";
                return false;
            }
            string trimmed = path.Trim();
            if (trimmed.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("::", StringComparison.Ordinal))
            {
                try
                {
                    StartExplorer(trimmed);
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
            }
            string normalized;
            try
            {
                normalized = PathService.NormalizePath(trimmed);
            }
            catch (Exception ex)
            {
                error = "路径无效: " + ex.Message;
                return false;
            }
            if (normalized.Length == 0)
            {
                error = "路径无效。";
                return false;
            }
            try
            {
                if (File.Exists(normalized))
                {
                    StartExplorer("/select,\"" + normalized + "\"");
                    return true;
                }
                if (Directory.Exists(normalized))
                {
                    string openPath = normalized;
                    if (openPath.Length > 3) openPath = openPath.TrimEnd('\\');
                    StartExplorer("\"" + openPath + "\"");
                    return true;
                }
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(normalized);
                }
                catch (UnauthorizedAccessException)
                {
                    // 标准权限下 File.Exists 对受保护文件也返回 false；此时让资源管理器用自身权限打开。
                    StartExplorer("/select,\"" + normalized + "\"");
                    return true;
                }
                catch (FileNotFoundException)
                {
                    error = "路径不存在，可能已被清理。";
                    return false;
                }
                catch (DirectoryNotFoundException)
                {
                    error = "路径不存在，可能已被清理。";
                    return false;
                }
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    string openPath = normalized;
                    if (openPath.Length > 3) openPath = openPath.TrimEnd('\\');
                    StartExplorer("\"" + openPath + "\"");
                }
                else
                {
                    StartExplorer("/select,\"" + normalized + "\"");
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool OpenRecycleBin(out string error)
        {
            error = null;
            try
            {
                StartExplorer(RecycleBinShellTarget);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool OpenOptimizeDrives(out string error)
        {
            error = null;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                string system32 = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string path = Path.Combine(system32, "System32", "dfrgui.exe");
                info.FileName = File.Exists(path) ? path : "dfrgui.exe";
                info.UseShellExecute = true;
                Process.Start(info);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool OpenUrl(string url, out string error)
        {
            error = null;
            string value = (url ?? string.Empty).Trim();
            if (!value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                error = "只能打开 http/https 链接。";
                return false;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = value;
                info.UseShellExecute = true;
                Process.Start(info);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void StartExplorer(string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = "explorer.exe";
            info.Arguments = arguments;
            info.UseShellExecute = true;
            Process.Start(info);
        }

        public static bool TryGetFileIdentity(string path, out FileIdentity identity)
        {
            identity = new FileIdentity();
            IntPtr handle = NativeMethods.INVALID_HANDLE_VALUE;
            try
            {
                handle = NativeMethods.CreateFile(path, NativeMethods.FILE_READ_ATTRIBUTES,
                    NativeMethods.FILE_SHARE_READ_WRITE_DELETE, IntPtr.Zero, NativeMethods.OPEN_EXISTING,
                    NativeMethods.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (handle == NativeMethods.INVALID_HANDLE_VALUE) return false;
                BY_HANDLE_FILE_INFORMATION info;
                if (!NativeMethods.GetFileInformationByHandle(handle, out info)) return false;
                identity.VolumeSerial = info.VolumeSerialNumber;
                identity.FileIndexHigh = info.FileIndexHigh;
                identity.FileIndexLow = info.FileIndexLow;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (handle != NativeMethods.INVALID_HANDLE_VALUE)
                {
                    NativeMethods.CloseHandle(handle);
                }
            }
        }
    }
}

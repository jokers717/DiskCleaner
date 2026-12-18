using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace DiskCleaner.Core
{
    public static class SystemCleanupService
    {
        public const string HibernateAction = "hibernate_off";
        public const string RestorePointsAction = "restore_points";
        public const string MemoryDumpAction = "windows_memory_dump";

        public static ScanSnapshot Scan(CleanupRule rule, CancellationToken token)
        {
            ScanSnapshot snapshot = new ScanSnapshot();
            if (rule == null) return snapshot;
            if (rule.SystemAction == HibernateAction) return ScanHibernate(snapshot);
            if (rule.SystemAction == RestorePointsAction) return ScanRestorePoints(snapshot);
            if (rule.SystemAction == MemoryDumpAction) return ScanMemoryDump(snapshot);
            snapshot.Error = "未知的系统清理动作。";
            return snapshot;
        }

        private static ScanSnapshot ScanMemoryDump(ScanSnapshot snapshot)
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "MEMORY.DMP");
            try
            {
                if (!File.Exists(file)) return snapshot;
                FileInfo info = new FileInfo(file);
                long size = info.Length;
                snapshot.Files.Add(new ScannedFile
                {
                    Path = file,
                    Size = size,
                    LastWriteTimeUtc = info.LastWriteTimeUtc,
                    IsSelected = true
                });
                snapshot.Roots.Add(new RootSummary { Path = file, Bytes = size, FileCount = 1, Exists = true });
                snapshot.Bytes = size;
                snapshot.FileCount = 1;
            }
            catch (UnauthorizedAccessException)
            {
                snapshot.Error = "读取内存转储文件需要管理员权限。";
            }
            catch (Exception ex)
            {
                snapshot.Error = "无法读取内存转储文件：" + ex.Message;
            }
            return snapshot;
        }

        private static ScanSnapshot ScanHibernate(ScanSnapshot snapshot)
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "hiberfil.sys");
            try
            {
                if (!File.Exists(file)) return snapshot;
                FileInfo info = new FileInfo(file);
                long size = info.Length;
                snapshot.Files.Add(new ScannedFile
                {
                    Path = file,
                    Size = size,
                    LastWriteTimeUtc = info.LastWriteTimeUtc,
                    IsSelected = true
                });
                snapshot.Roots.Add(new RootSummary { Path = file, Bytes = size, FileCount = 1, Exists = true });
                snapshot.Bytes = size;
                snapshot.FileCount = 1;
            }
            catch (UnauthorizedAccessException)
            {
                snapshot.Error = "读取休眠文件需要管理员权限。";
            }
            catch (Exception ex)
            {
                snapshot.Error = "无法读取休眠文件：" + ex.Message;
            }
            return snapshot;
        }

        private static ScanSnapshot ScanRestorePoints(ScanSnapshot snapshot)
        {
            string script =
                "$ErrorActionPreference='Stop'; " +
                "try { " +
                "$count=@(Get-CimInstance -Namespace root/default -ClassName SystemRestore -ErrorAction Stop).Count; " +
                "$used=0; " +
                "try { $m=Get-CimInstance -Namespace root/cimv2 -ClassName Win32_ShadowStorage -ErrorAction SilentlyContinue | Measure-Object -Property UsedSpace -Sum; if($m -and $m.Sum){$used=[long]$m.Sum} } catch {}; " +
                "Write-Output ('OK|{0}|{1}' -f $count,$used) " +
                "} catch { Write-Output ('ERR|' + $_.Exception.Message) }";
            string output;
            string error;
            if (!RunPowerShell(script, out output, out error))
            {
                snapshot.Error = "读取系统还原点失败：" + (error ?? "PowerShell 执行失败");
                return snapshot;
            }
            string line = null;
            string[] lines = (output ?? string.Empty).Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                if (lines[i].StartsWith("OK|", StringComparison.OrdinalIgnoreCase) ||
                    lines[i].StartsWith("ERR|", StringComparison.OrdinalIgnoreCase))
                {
                    line = lines[i];
                    break;
                }
            }
            if (line == null)
            {
                snapshot.Error = "无法解析系统还原点信息。";
                return snapshot;
            }
            if (line.StartsWith("ERR|", StringComparison.OrdinalIgnoreCase))
            {
                snapshot.Error = "读取系统还原点需要管理员权限或系统保护已关闭：" + line.Substring(4);
                return snapshot;
            }
            string[] parts = line.Split('|');
            int count = 0;
            long used = 0;
            if (parts.Length >= 3)
            {
                int.TryParse(parts[1], out count);
                long.TryParse(parts[2], out used);
            }
            if (count <= 0 && used <= 0) return snapshot;
            snapshot.Bytes = used;
            snapshot.FileCount = count;
            snapshot.Roots.Add(new RootSummary
            {
                Path = "系统保护（C 盘）",
                Bytes = used,
                FileCount = count,
                Exists = true
            });
            return snapshot;
        }

        public static CleanResult Clean(CleanupItem item, CancellationToken token, IProgress<string> progress)
        {
            CleanResult result = new CleanResult();
            if (item == null) return result;
            if (token.IsCancellationRequested)
            {
                result.Canceled = true;
                return result;
            }
            string action = item.Rule.SystemAction;
            if (action == HibernateAction)
            {
                if (progress != null) progress.Report("正在关闭休眠并移除休眠文件…");
                string output;
                string error;
                bool ok = RunProcess(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/hibernate off", out output, out error);
                if (ok)
                {
                    result.Deleted = 1;
                    result.BytesFreed = item.Bytes;
                }
                else
                {
                    result.Failed = 1;
                    result.AddFailure("关闭休眠失败：" + (error ?? output ?? "系统拒绝操作，需要管理员权限"));
                }
                return result;
            }
            if (action == RestorePointsAction)
            {
                if (progress != null) progress.Report("正在删除 C 盘系统还原点与卷影副本…");
                string output;
                string error;
                bool ok = RunProcess(Path.Combine(Environment.SystemDirectory, "vssadmin.exe"),
                    "delete shadows /for=C: /all /quiet", out output, out error);
                if (ok)
                {
                    result.Deleted = item.FileCount;
                    result.BytesFreed = item.Bytes;
                }
                else
                {
                    result.Failed = 1;
                    result.AddFailure("删除系统还原点失败：" + (error ?? output ?? "系统拒绝操作，需要管理员权限"));
                }
                return result;
            }
            if (action == MemoryDumpAction)
            {
                string dump = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "MEMORY.DMP");
                try
                {
                    if (!File.Exists(dump)) return result;
                    long size = item.Bytes;
                    try { size = new FileInfo(dump).Length; } catch { }
                    File.Delete(dump);
                    result.Deleted = 1;
                    result.BytesFreed = size;
                }
                catch (Exception ex)
                {
                    result.Failed = 1;
                    result.AddFailure("删除内存转储文件失败：" + ex.Message);
                }
                return result;
            }
            result.Failed = 1;
            result.AddFailure("未知的系统清理动作。");
            return result;
        }

        private static bool RunPowerShell(string script, out string output, out string error)
        {
            string ps = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(ps)) ps = "powershell.exe";
            string args = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"";
            return RunProcess(ps, args, out output, out error);
        }

        private static bool RunProcess(string fileName, string arguments, out string output, out string error)
        {
            output = string.Empty;
            error = string.Empty;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = fileName;
                info.Arguments = arguments;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                using (Process process = Process.Start(info))
                {
                    if (process == null)
                    {
                        error = "无法启动进程";
                        return false;
                    }
                    string stdout = process.StandardOutput.ReadToEnd();
                    string stderr = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(120000))
                    {
                        try { process.Kill(); } catch { }
                        error = "操作超时";
                        return false;
                    }
                    output = stdout;
                    error = stderr;
                    return process.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}

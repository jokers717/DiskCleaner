using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public enum CleanupMode
    {
        AllDrives,
        WeChatQQ
    }

    public interface INavPage
    {
        void OnNavigatedTo();
    }

    public static class AdminUtil
    {
        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool RestartElevated(out string error)
        {
            error = null;
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo info = new ProcessStartInfo(exe);
                info.UseShellExecute = true;
                info.Verb = "runas";
                Process.Start(info);
                return true;
            }
            catch (Win32Exception ex)
            {
                error = ex.NativeErrorCode == 1223 ? "已取消以管理员身份重启。" : ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }

    public class AppServices
    {
        public event EventHandler UpdateNotificationChanged;

        public PathService Paths { get; set; }
        public LogService Log { get; set; }
        public DriveService Drives { get; set; }
        public RuleEngine Rules { get; set; }
        public BackupService Backup { get; set; }
        public Cleaner Cleaner { get; set; }
        public LargeFileScanner LargeScanner { get; set; }
        public DuplicateScanner DuplicateScanner { get; set; }
        public AppUninstallService Uninstall { get; set; }
        public ResidueService Residue { get; set; }
        public System.Action<string> Navigate { get; set; }
        public char? RequestedCleanupDrive { get; set; }
        public char? RequestedFilesDrive { get; set; }
        public bool HasUpdateNotification { get; private set; }

        public void SetUpdateNotification(bool visible)
        {
            if (HasUpdateNotification == visible) return;
            HasUpdateNotification = visible;
            EventHandler handler = UpdateNotificationChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public void ClearUpdateNotification()
        {
            SetUpdateNotification(false);
        }

        public AppServices()
        {
            Paths = new PathService();
            Log = new LogService(Paths.LogDir);
            Drives = new DriveService();
            Rules = new RuleEngine(Paths);
            string backupRoot = string.IsNullOrEmpty(AppSettings.BackupDirectory)
                ? BackupService.GetDefaultRoot()
                : AppSettings.BackupDirectory;
            Backup = new BackupService(backupRoot, Log);
            string backupError;
            Backup.EnsureRoot(out backupError);
            if (!string.IsNullOrEmpty(backupError))
            {
                Log.Write("备份目录", Backup.Root, 0, "失败", backupError);
            }
            string purgeError;
            Backup.PurgeExpired(AppSettings.BackupRetentionDays, out purgeError);
            if (!string.IsNullOrEmpty(purgeError))
            {
                Log.Write("清理过期备份", Backup.Root, 0, "失败", purgeError);
            }
            Cleaner = new Cleaner(Log, Backup);
            LargeScanner = new LargeFileScanner();
            DuplicateScanner = new DuplicateScanner();
            Uninstall = new AppUninstallService(Log);
            Residue = new ResidueService(Log, Backup);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public enum SettingsSaveErrorKind
    {
        None,
        AccessDenied,
        Other
    }

    public sealed class AppSettingsSnapshot
    {
        public bool AutoScanOnDriveChange { get; set; }
        public int LargeMinMegabytes { get; set; }
        public int DuplicateMinMegabytes { get; set; }
        public bool IncludeStoreApps { get; set; }
        public bool ShowSystemComponents { get; set; }
        public bool ConfirmBeforeNormalUninstall { get; set; }
        public SelectionPolicy DefaultSelectionMode { get; set; }
        public string BackupDirectory { get; set; }
        public int BackupRetentionDays { get; set; }
        public string UpdateSource { get; set; }
        public bool AutoCheckUpdates { get; set; }
        public bool UpdateSourceMigrated { get; set; }
        public AppTheme Theme { get; set; }
        public string ThemeAccentColor { get; set; }
        public string ThemeBackgroundColor { get; set; }
        public string ThemeBackgroundImage { get; set; }
        public DeleteStrategy DefaultDeleteStrategy { get; set; }
    }

    public static class AppSettings
    {
        public static bool AutoScanOnDriveChange { get; set; }
        public static int LargeMinMegabytes { get; set; }
        public static int DuplicateMinMegabytes { get; set; }
        public static bool IncludeStoreApps { get; set; }
        public static bool ShowSystemComponents { get; set; }
        public static bool ConfirmBeforeNormalUninstall { get; set; }
        public static SelectionPolicy DefaultSelectionMode { get; set; }
        public static string BackupDirectory { get; set; }
        public static int BackupRetentionDays { get; set; }
        public static string UpdateSource { get; set; }
        public static bool AutoCheckUpdates { get; set; }
        public static bool UpdateSourceMigrated { get; set; }
        public static AppTheme Theme { get; set; }
        public static string ThemeAccentColor { get; set; }
        public static string ThemeBackgroundColor { get; set; }
        public static string ThemeBackgroundImage { get; set; }
        public static DeleteStrategy DefaultDeleteStrategy { get; set; }
        public static string LastRunVersion { get; set; }
        public static bool ExistedBeforeLoad { get; private set; }

        public static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskCleaner");
                return Path.Combine(dir, "settings.ini");
            }
        }

        public static void Load()
        {
            SetDefaults();
            try
            {
                ExistedBeforeLoad = File.Exists(FilePath);
                if (!ExistedBeforeLoad) return;
                string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                bool hasUpdateSourceMigrationFlag = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int split = line.IndexOf('=');
                    if (split <= 0) continue;
                    string key = line.Substring(0, split).Trim();
                    string value = line.Substring(split + 1).Trim();
                    bool boolValue;
                    int intValue;
                    SelectionPolicy policyValue;
                    AppTheme themeValue;
                    DeleteStrategy deleteStrategyValue;
                    if (string.Equals(key, "DefaultSelectionMode", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Enum.TryParse<SelectionPolicy>(value, true, out policyValue)) DefaultSelectionMode = policyValue;
                    }
                    else if (string.Equals(key, "DefaultDeleteStrategy", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Enum.TryParse<DeleteStrategy>(value, true, out deleteStrategyValue)) DefaultDeleteStrategy = deleteStrategyValue;
                    }
                    else if (string.Equals(key, "Theme", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Enum.TryParse<AppTheme>(value, true, out themeValue)) Theme = themeValue;
                    }
                    else if (string.Equals(key, "ThemeAccentColor", StringComparison.OrdinalIgnoreCase))
                    {
                        ThemeAccentColor = value;
                    }
                    else if (string.Equals(key, "ThemeBackgroundColor", StringComparison.OrdinalIgnoreCase))
                    {
                        ThemeBackgroundColor = value;
                    }
                    else if (string.Equals(key, "ThemeBackgroundImage", StringComparison.OrdinalIgnoreCase))
                    {
                        ThemeBackgroundImage = value;
                    }
                    else if (string.Equals(key, "BackupDirectory", StringComparison.OrdinalIgnoreCase))
                    {
                        BackupDirectory = value;
                    }
                    else if (string.Equals(key, "UpdateSource", StringComparison.OrdinalIgnoreCase))
                    {
                        UpdateSource = value;
                    }
                    else if (string.Equals(key, "LastRunVersion", StringComparison.OrdinalIgnoreCase))
                    {
                        LastRunVersion = value;
                    }
                    else if (bool.TryParse(value, out boolValue))
                    {
                        if (string.Equals(key, "AutoScanOnDriveChange", StringComparison.OrdinalIgnoreCase)) AutoScanOnDriveChange = boolValue;
                        else if (string.Equals(key, "IncludeStoreApps", StringComparison.OrdinalIgnoreCase)) IncludeStoreApps = boolValue;
                        else if (string.Equals(key, "ShowSystemComponents", StringComparison.OrdinalIgnoreCase)) ShowSystemComponents = boolValue;
                        else if (string.Equals(key, "ConfirmBeforeNormalUninstall", StringComparison.OrdinalIgnoreCase)) ConfirmBeforeNormalUninstall = boolValue;
                        else if (string.Equals(key, "AutoCheckUpdates", StringComparison.OrdinalIgnoreCase)) AutoCheckUpdates = boolValue;
                        else if (string.Equals(key, "UpdateSourceMigrated", StringComparison.OrdinalIgnoreCase))
                        {
                            UpdateSourceMigrated = boolValue;
                            hasUpdateSourceMigrationFlag = true;
                        }
                    }
                    else if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out intValue))
                    {
                        if (string.Equals(key, "LargeMinMegabytes", StringComparison.OrdinalIgnoreCase)) LargeMinMegabytes = intValue;
                        else if (string.Equals(key, "DuplicateMinMegabytes", StringComparison.OrdinalIgnoreCase)) DuplicateMinMegabytes = intValue;
                        else if (string.Equals(key, "BackupRetentionDays", StringComparison.OrdinalIgnoreCase)) BackupRetentionDays = intValue;
                    }
                }
                bool migrateUpdateSource = !hasUpdateSourceMigrationFlag || !UpdateSourceMigrated;
                if (migrateUpdateSource)
                {
                    UpdateSource = (UpdateSource ?? string.Empty).Trim();
                    if (UpdateSource.Length == 0 ||
                        string.Equals(UpdateSource, QuarkShareClient.DefaultShareUrl, StringComparison.OrdinalIgnoreCase))
                    {
                        UpdateSource = UpdateSourceCatalog.DefaultGitHubRepositoryUrl;
                    }
                    UpdateSourceMigrated = true;
                }
                Normalize();
                if (migrateUpdateSource)
                {
                    string saveError;
                    Save(out saveError);
                }
            }
            catch
            {
                Normalize();
            }
        }

        public static bool Save(out string error)
        {
            SettingsSaveErrorKind kind;
            return Save(out error, out kind);
        }

        public static bool Save(out string error, out SettingsSaveErrorKind kind)
        {
            error = null;
            kind = SettingsSaveErrorKind.None;
            try
            {
                Normalize();
                string dir = Path.GetDirectoryName(FilePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                StringBuilder builder = new StringBuilder();
                builder.AppendLine("# 磁盘清理器设置文件；可以直接编辑，重新启动后生效。");
                builder.AppendLine("AutoScanOnDriveChange=" + AutoScanOnDriveChange.ToString());
                builder.AppendLine("LargeMinMegabytes=" + LargeMinMegabytes.ToString(CultureInfo.InvariantCulture));
                builder.AppendLine("DuplicateMinMegabytes=" + DuplicateMinMegabytes.ToString(CultureInfo.InvariantCulture));
                builder.AppendLine("IncludeStoreApps=" + IncludeStoreApps.ToString());
                builder.AppendLine("ShowSystemComponents=" + ShowSystemComponents.ToString());
                builder.AppendLine("ConfirmBeforeNormalUninstall=" + ConfirmBeforeNormalUninstall.ToString());
                builder.AppendLine("DefaultSelectionMode=" + DefaultSelectionMode.ToString());
                builder.AppendLine("BackupDirectory=" + (BackupDirectory ?? string.Empty));
                builder.AppendLine("BackupRetentionDays=" + BackupRetentionDays.ToString(CultureInfo.InvariantCulture));
                builder.AppendLine("UpdateSource=" + (UpdateSource ?? string.Empty));
                builder.AppendLine("UpdateSourceMigrated=" + UpdateSourceMigrated.ToString());
                builder.AppendLine("AutoCheckUpdates=" + AutoCheckUpdates.ToString());
                builder.AppendLine("Theme=" + Theme.ToString());
                builder.AppendLine("ThemeAccentColor=" + (ThemeAccentColor ?? string.Empty));
                builder.AppendLine("ThemeBackgroundColor=" + (ThemeBackgroundColor ?? string.Empty));
                builder.AppendLine("ThemeBackgroundImage=" + (ThemeBackgroundImage ?? string.Empty));
                builder.AppendLine("DefaultDeleteStrategy=" + DefaultDeleteStrategy.ToString());
                builder.AppendLine("LastRunVersion=" + (LastRunVersion ?? string.Empty));
                File.WriteAllText(FilePath, builder.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                error = string.IsNullOrEmpty(ex.Message) ? ex.GetType().Name : ex.Message;
                kind = IsAccessDenied(ex) ? SettingsSaveErrorKind.AccessDenied : SettingsSaveErrorKind.Other;
                return false;
            }
        }

        private static bool IsAccessDenied(Exception exception)
        {
            for (Exception current = exception; current != null; current = current.InnerException)
            {
                if (current is UnauthorizedAccessException || current is SecurityException) return true;
                if (current is IOException && (current.HResult & 0xFFFF) == 5) return true;
                if (current.HResult == unchecked((int)0x80070005)) return true;
            }
            return false;
        }

        public static AppSettingsSnapshot CaptureSnapshot()
        {
            return new AppSettingsSnapshot
            {
                AutoScanOnDriveChange = AutoScanOnDriveChange,
                LargeMinMegabytes = LargeMinMegabytes,
                DuplicateMinMegabytes = DuplicateMinMegabytes,
                IncludeStoreApps = IncludeStoreApps,
                ShowSystemComponents = ShowSystemComponents,
                ConfirmBeforeNormalUninstall = ConfirmBeforeNormalUninstall,
                DefaultSelectionMode = DefaultSelectionMode,
                BackupDirectory = BackupDirectory,
                BackupRetentionDays = BackupRetentionDays,
                UpdateSource = UpdateSource,
                AutoCheckUpdates = AutoCheckUpdates,
                UpdateSourceMigrated = UpdateSourceMigrated,
                Theme = Theme,
                ThemeAccentColor = ThemeAccentColor,
                ThemeBackgroundColor = ThemeBackgroundColor,
                ThemeBackgroundImage = ThemeBackgroundImage,
                DefaultDeleteStrategy = DefaultDeleteStrategy
            };
        }

        public static void ApplySnapshot(AppSettingsSnapshot snapshot)
        {
            if (snapshot == null) return;
            AutoScanOnDriveChange = snapshot.AutoScanOnDriveChange;
            LargeMinMegabytes = snapshot.LargeMinMegabytes;
            DuplicateMinMegabytes = snapshot.DuplicateMinMegabytes;
            IncludeStoreApps = snapshot.IncludeStoreApps;
            ShowSystemComponents = snapshot.ShowSystemComponents;
            ConfirmBeforeNormalUninstall = snapshot.ConfirmBeforeNormalUninstall;
            DefaultSelectionMode = snapshot.DefaultSelectionMode;
            BackupDirectory = snapshot.BackupDirectory;
            BackupRetentionDays = snapshot.BackupRetentionDays;
            UpdateSource = snapshot.UpdateSource;
            AutoCheckUpdates = snapshot.AutoCheckUpdates;
            UpdateSourceMigrated = snapshot.UpdateSourceMigrated;
            Theme = snapshot.Theme;
            ThemeAccentColor = snapshot.ThemeAccentColor;
            ThemeBackgroundColor = snapshot.ThemeBackgroundColor;
            ThemeBackgroundImage = snapshot.ThemeBackgroundImage;
            DefaultDeleteStrategy = snapshot.DefaultDeleteStrategy;
        }

        public static void ResetDefaults()
        {
            string lastRunVersion = LastRunVersion;
            SetDefaults();
            LastRunVersion = lastRunVersion;
        }

        private static void SetDefaults()
        {
            AutoScanOnDriveChange = true;
            LargeMinMegabytes = 100;
            DuplicateMinMegabytes = 50;
            IncludeStoreApps = true;
            ShowSystemComponents = false;
            ConfirmBeforeNormalUninstall = true;
            DefaultSelectionMode = SelectionPolicy.Recommended;
            BackupDirectory = BackupService.GetDefaultRoot();
            BackupRetentionDays = BackupService.DefaultRetentionDays;
            UpdateSource = UpdateSourceCatalog.DefaultGitHubRepositoryUrl;
            AutoCheckUpdates = true;
            UpdateSourceMigrated = true;
            Theme = AppTheme.Black;
            ThemeAccentColor = "#4D9EFF";
            ThemeBackgroundColor = "#0E1218";
            ThemeBackgroundImage = string.Empty;
            DefaultDeleteStrategy = DeleteStrategy.Direct;
            LastRunVersion = string.Empty;
        }

        private static void Normalize()
        {
            int[] largeSizes = new int[] { 100, 500, 1024, 2048 };
            int[] duplicateSizes = new int[] { 1, 10, 50, 100 };
            bool largeOk = false;
            bool duplicateOk = false;
            for (int i = 0; i < largeSizes.Length; i++) if (largeSizes[i] == LargeMinMegabytes) largeOk = true;
            for (int i = 0; i < duplicateSizes.Length; i++) if (duplicateSizes[i] == DuplicateMinMegabytes) duplicateOk = true;
            if (!largeOk) LargeMinMegabytes = 100;
            if (!duplicateOk) DuplicateMinMegabytes = 50;
            if (!Enum.IsDefined(typeof(SelectionPolicy), DefaultSelectionMode)) DefaultSelectionMode = SelectionPolicy.Recommended;
            if (!Enum.IsDefined(typeof(AppTheme), Theme)) Theme = AppTheme.Black;
            if (!Enum.IsDefined(typeof(DeleteStrategy), DefaultDeleteStrategy)) DefaultDeleteStrategy = DeleteStrategy.Direct;
            Color accent;
            if (!ThemeManager.TryParseHex(ThemeAccentColor, out accent))
            {
                ThemeAccentColor = "#4D9EFF";
            }
            else
            {
                ThemeAccentColor = ThemeManager.ColorToHex(accent);
            }
            Color background;
            if (!ThemeManager.TryParseHex(ThemeBackgroundColor, out background))
            {
                ThemeBackgroundColor = "#0E1218";
            }
            else
            {
                ThemeBackgroundColor = ThemeManager.ColorToHex(background);
            }
            ThemeBackgroundImage = (ThemeBackgroundImage ?? string.Empty).Trim();
            if (BackupRetentionDays < 1) BackupRetentionDays = BackupService.DefaultRetentionDays;
            UpdateSource = (UpdateSource ?? string.Empty).Trim();
            if (UpdateSource.Length == 0) UpdateSource = UpdateSourceCatalog.DefaultGitHubRepositoryUrl;
            LastRunVersion = (LastRunVersion ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(BackupDirectory) || string.IsNullOrEmpty(BackupDirectory.Trim()))
            {
                BackupDirectory = BackupService.GetDefaultRoot();
            }
            else
            {
                string normalized;
                string error;
                if (!BackupService.ValidateRoot(BackupDirectory, out normalized, out error) || string.IsNullOrEmpty(normalized))
                {
                    BackupDirectory = BackupService.GetDefaultRoot();
                }
                else
                {
                    BackupDirectory = normalized;
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace DiskCleaner.Core
{
    public class InstalledApp : BindableBase
    {
        private AppUsageSummary _usage;

        public InstalledApp()
        {
            _usage = new AppUsageSummary();
        }

        public string Id { get; set; }
        public string Name { get; set; }
        public string DisplayName { get { return Name; } }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public string InstallLocation { get; set; }
        public string UninstallString { get; set; }
        public string QuietUninstallString { get; set; }
        public string DisplayIcon { get; set; }
        public string InstallDateText { get; set; }
        public string RegistryPath { get; set; }
        public string RegistryRoot { get; set; }
        public bool IsSystemComponent { get; set; }
        public bool IsStoreApp { get; set; }
        public bool IsUpdate { get; set; }
        public string StorePackageFullName { get; set; }
        public string StorePackageFamilyName { get; set; }
        public long EstimatedSizeBytes { get; set; }
        public string SourceLabel { get { return IsStoreApp ? "商店应用" : (IsSystemComponent ? "系统组件/补丁" : "桌面程序"); } }
        public bool CanUninstall { get { return IsStoreApp || !string.IsNullOrWhiteSpace(UninstallString) || !string.IsNullOrWhiteSpace(QuietUninstallString); } }

        public string SizeText
        {
            get { return EstimatedSizeBytes > 0 ? SizeUtil.Format(EstimatedSizeBytes) : "大小未知"; }
        }

        public string InstallLocationText
        {
            get { return string.IsNullOrWhiteSpace(InstallLocation) ? "安装位置未知" : InstallLocation; }
        }

        public string PublisherText
        {
            get { return string.IsNullOrWhiteSpace(Publisher) ? "未知发布者" : Publisher; }
        }

        public string VersionText
        {
            get { return string.IsNullOrWhiteSpace(Version) ? "版本未知" : Version; }
        }

        public string UninstallPreview
        {
            get
            {
                string value = !string.IsNullOrWhiteSpace(UninstallString) ? UninstallString : QuietUninstallString;
                if (string.IsNullOrWhiteSpace(value)) return "没有可用的卸载入口（可能已卸载或由系统管理）";
                return value;
            }
        }

        public string Initial
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Name)) return "?";
                return Name.Substring(0, 1).ToUpperInvariant();
            }
        }

        public AppUsageSummary Usage
        {
            get { return _usage; }
            set
            {
                _usage = value ?? new AppUsageSummary();
                OnPropertyChanged("Usage");
                OnPropertyChanged("UsageText");
                OnPropertyChanged("UsageTicks");
            }
        }

        public string UsageText { get { return Usage.DisplayText; } }

        public long UsageTicks
        {
            get { return Usage.LastUsed.HasValue ? Usage.LastUsed.Value.Ticks : 0L; }
        }
    }

    public class UninstallLaunchInfo
    {
        public string FileName { get; set; }
        public string Arguments { get; set; }
        public bool UseShellExecute { get; set; }
        public string DisplayCommand { get; set; }
    }

    public class ResidueItem
    {
        public string Path { get; set; }
        public string Kind { get; set; }
        public bool IsRegistry { get; set; }
        public bool IsDirectory { get; set; }
        public long Bytes { get; set; }
        public int FileCount { get; set; }
        public string RegistrySubKey { get; set; }
        public string Detail { get; set; }

        public string BytesText
        {
            get
            {
                if (IsRegistry) return "注册表";
                return FileCount > 0 ? SizeUtil.Format(Bytes) + " · " + FileCount + " 个文件" : SizeUtil.Format(Bytes);
            }
        }
    }

    public class ResidueReport
    {
        public ResidueReport()
        {
            Items = new List<ResidueItem>();
        }

        public List<ResidueItem> Items { get; set; }
        public long TotalBytes { get; set; }
        public int TotalFiles { get; set; }

        public bool HasItems { get { return Items.Count > 0; } }

        public string SummaryText
        {
            get
            {
                if (Items.Count == 0) return "未发现高置信度的专属残留。";
                return "发现 " + Items.Count + " 项残留，可回收文件约 " + SizeUtil.Format(TotalBytes) + "（" + TotalFiles + " 个文件），另含注册表配置项。";
            }
        }
    }

    public class CleanResidueResult
    {
        public CleanResidueResult()
        {
            Messages = new List<string>();
            FailureSummaries = new List<string>();
        }

        public long BytesRecycled { get; set; }
        public long BytesDeleted { get; set; }
        public int DeletedFiles { get; set; }
        public int DeletedRegistryKeys { get; set; }
        public int Failed { get; set; }
        public List<string> Messages { get; private set; }
        public List<string> FailureSummaries { get; private set; }
        public bool Canceled { get; set; }
    }
}

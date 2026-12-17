using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;

namespace DiskCleaner.Core
{
    public static class SizeUtil
    {
        private static readonly string[] Units = new string[] { "B", "KB", "MB", "GB", "TB" };

        public static string Format(long bytes)
        {
            if (bytes < 0) bytes = 0;
            double value = bytes;
            int unit = 0;
            while (value >= 1024d && unit < Units.Length - 1)
            {
                value /= 1024d;
                unit++;
            }
            if (unit == 0) return ((long)value).ToString() + " B";
            return value.ToString("0.##") + " " + Units[unit];
        }
    }

    public abstract class BindableBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetField<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }

    public enum RiskLevel
    {
        Safe,
        Confirm
    }

    public enum RuleKind
    {
        Files,
        RecycleBin,
        System
    }

    public enum DeleteMode
    {
        Permanent,
        Recycle
    }

    public enum DeleteStrategy
    {
        Direct,
        Backup
    }

    public class CleanupTarget
    {
        public CleanupTarget()
        {
            Recursive = true;
            IncludePatterns = null;
            ExcludePatterns = null;
        }

        public string Root { get; set; }
        public string Label { get; set; }
        public string[] IncludePatterns { get; set; }
        public string[] ExcludePatterns { get; set; }
        public bool Recursive { get; set; }
        public int MinAgeDays { get; set; }
        public bool AllowPackageFiles { get; set; }
        public bool AllowTextFiles { get; set; }
        // 仅用于“需确认”候选规则：允许扫描到程序、文档、字体、模型、音视频、图片等
        // 非默认勾选的文件，让用户能在文件明细里逐个查看后自行决定；安全分类器仍会检查排除通配符。
        public bool AllowProtectedFiles { get; set; }
    }

    public class CleanupRule
    {
        public CleanupRule()
        {
            Targets = new List<CleanupTarget>();
        }

        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Category { get; set; }
        public string Glyph { get; set; }
        public string AccentColor { get; set; }
        public RiskLevel Risk { get; set; }
        public RuleKind Kind { get; set; }
        public DeleteMode DeleteMode { get; set; }
        public bool RequiresCheckConfirmation { get; set; }
        public string CheckWarning { get; set; }
        public string SystemAction { get; set; }
        public List<CleanupTarget> Targets { get; set; }

        public CleanupRule CloneWithTargets(List<CleanupTarget> targets)
        {
            CleanupRule copy = new CleanupRule();
            copy.Id = Id;
            copy.Name = Name;
            copy.Description = Description;
            copy.Category = Category;
            copy.Glyph = Glyph;
            copy.AccentColor = AccentColor;
            copy.Risk = Risk;
            copy.Kind = Kind;
            copy.DeleteMode = DeleteMode;
            copy.RequiresCheckConfirmation = RequiresCheckConfirmation;
            copy.CheckWarning = CheckWarning;
            copy.SystemAction = SystemAction;
            copy.Targets = targets;
            return copy;
        }
    }

    public class ScannedFile : BindableBase
    {
        private bool _isSelected = true;

        public string Path { get; set; }
        public long Size { get; set; }
        public DateTime LastWriteTimeUtc { get; set; }

        public string Name
        {
            get
            {
                try { return System.IO.Path.GetFileName(Path); }
                catch { return Path; }
            }
        }

        public string SizeText { get { return SizeUtil.Format(Size); } }
        public string LastWriteText { get { return LastWriteTimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"); } }

        public bool IsSelected
        {
            get { return _isSelected; }
            set { SetField(ref _isSelected, value, "IsSelected"); }
        }
    }

    public class RootSummary
    {
        public string Path { get; set; }
        public long Bytes { get; set; }
        public int FileCount { get; set; }
        public bool Exists { get; set; }
    }

    public class ScanSnapshot
    {
        public ScanSnapshot()
        {
            Roots = new List<RootSummary>();
            Files = new List<ScannedFile>();
        }

        public List<RootSummary> Roots { get; set; }
        public List<ScannedFile> Files { get; set; }
        public long Bytes { get; set; }
        public int FileCount { get; set; }
        public string Error { get; set; }
    }

    public class CleanupItem : BindableBase
    {
        private long _bytes;
        private int _fileCount;
        private bool _isSelected;
        private bool _bulkUpdatingFiles;
        private string _error;
        private bool _hasScanned;
        private List<RootSummary> _roots;
        private List<ScannedFile> _files;

        public CleanupItem(CleanupRule rule)
        {
            if (rule == null) throw new ArgumentNullException("rule");
            Rule = rule;
            _roots = new List<RootSummary>();
            _files = new List<ScannedFile>();
            _isSelected = rule.Risk == RiskLevel.Safe && !rule.RequiresCheckConfirmation;
        }

        public CleanupRule Rule { get; private set; }
        public string Name { get { return Rule.Name; } }
        public string Description { get { return Rule.Description; } }
        public string Category { get { return Rule.Category; } }
        public string Glyph { get { return Rule.Glyph; } }
        public string AccentColor { get { return Rule.AccentColor; } }
        public RiskLevel Risk { get { return Rule.Risk; } }
        public RuleKind Kind { get { return Rule.Kind; } }
        public DeleteMode DeleteMode { get { return Rule.DeleteMode; } }
        public bool RequiresCheckConfirmation { get { return Rule.RequiresCheckConfirmation; } }
        public string CheckWarning { get { return Rule.CheckWarning; } }
        public string SystemAction { get { return Rule.SystemAction; } }
        public string RiskLabel { get { return Rule.Risk == RiskLevel.Safe ? "安全推荐" : "需确认"; } }
        public bool IsConfirm { get { return Rule.Risk == RiskLevel.Confirm; } }

        public List<RootSummary> Roots
        {
            get { return _roots; }
            private set { _roots = value; OnPropertyChanged("Roots"); }
        }

        public List<ScannedFile> Files
        {
            get { return _files; }
            private set
            {
                if (_files != null)
                {
                    for (int i = 0; i < _files.Count; i++) _files[i].PropertyChanged -= OnFilePropertyChanged;
                }
                _files = value ?? new List<ScannedFile>();
                if (_files != null)
                {
                    for (int i = 0; i < _files.Count; i++) _files[i].PropertyChanged += OnFilePropertyChanged;
                }
                OnPropertyChanged("Files");
                OnPropertyChanged("SelectedBytes");
                OnPropertyChanged("SelectedCount");
                OnPropertyChanged("SelectedBytesText");
                OnPropertyChanged("SelectedCountText");
                OnPropertyChanged("IsChecked");
            }
        }

        public long Bytes
        {
            get { return _bytes; }
            private set
            {
                if (SetField(ref _bytes, value, "Bytes"))
                {
                    OnPropertyChanged("BytesText");
                    OnPropertyChanged("CanSelect");
                }
            }
        }

        public int FileCount
        {
            get { return _fileCount; }
            private set
            {
                if (SetField(ref _fileCount, value, "FileCount"))
                {
                    OnPropertyChanged("FileCountText");
                }
            }
        }

        public string BytesText { get { return SizeUtil.Format(_bytes); } }
        public string FileCountText
        {
            get
            {
                if (Kind == RuleKind.RecycleBin || Kind == RuleKind.System) return _fileCount + " 项";
                return _fileCount + " 个文件";
            }
        }

        public bool HasScanned
        {
            get { return _hasScanned; }
            private set { _hasScanned = value; OnPropertyChanged("HasScanned"); }
        }

        public bool CanSelect
        {
            get
            {
                if (Rule.Kind == RuleKind.System || Rule.Kind == RuleKind.RecycleBin) return _bytes > 0 || _fileCount > 0;
                return _bytes > 0;
            }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (!SetField(ref _isSelected, value, "IsSelected")) return;
                OnPropertyChanged("IsChecked");
            }
        }

        public bool? IsChecked
        {
            get
            {
                if (Rule.Kind != RuleKind.Files || _files.Count == 0) return _isSelected;
                int selected = 0;
                for (int i = 0; i < _files.Count; i++)
                {
                    if (_files[i].IsSelected) selected++;
                }
                if (selected == 0) return false;
                if (selected == _files.Count) return true;
                return null;
            }
            set
            {
                SetAllFilesSelected(value == true);
            }
        }

        public long SelectedBytes
        {
            get
            {
                if (Rule.Kind != RuleKind.Files) return _isSelected ? _bytes : 0;
                long total = 0;
                for (int i = 0; i < _files.Count; i++)
                {
                    if (_files[i].IsSelected) total += _files[i].Size;
                }
                return total;
            }
        }

        public int SelectedCount
        {
            get
            {
                if (Rule.Kind != RuleKind.Files) return _isSelected ? _fileCount : 0;
                int count = 0;
                for (int i = 0; i < _files.Count; i++)
                {
                    if (_files[i].IsSelected) count++;
                }
                return count;
            }
        }

        public string SelectedBytesText { get { return SizeUtil.Format(SelectedBytes); } }
        public string SelectedCountText
        {
            get
            {
                if (Kind == RuleKind.RecycleBin || Kind == RuleKind.System) return SelectedCount + " 项";
                return SelectedCount + " 个文件";
            }
        }

        private void OnFilePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "IsSelected") return;
            if (_bulkUpdatingFiles) return;
            _isSelected = SelectedCount > 0;
            OnPropertyChanged("IsSelected");
            OnPropertyChanged("IsChecked");
            OnPropertyChanged("SelectedBytes");
            OnPropertyChanged("SelectedCount");
            OnPropertyChanged("SelectedBytesText");
            OnPropertyChanged("SelectedCountText");
        }

        public void SetAllFilesSelected(bool selected)
        {
            if (Rule.Kind != RuleKind.Files)
            {
                IsSelected = selected && CanSelect;
                OnPropertyChanged("SelectedBytes");
                OnPropertyChanged("SelectedCount");
                OnPropertyChanged("SelectedBytesText");
                OnPropertyChanged("SelectedCountText");
                return;
            }
            _bulkUpdatingFiles = true;
            try
            {
                for (int i = 0; i < _files.Count; i++) _files[i].IsSelected = selected;
            }
            finally
            {
                _bulkUpdatingFiles = false;
            }
            _isSelected = selected && _files.Count > 0;
            OnPropertyChanged("IsSelected");
            OnPropertyChanged("IsChecked");
            OnPropertyChanged("SelectedBytes");
            OnPropertyChanged("SelectedCount");
            OnPropertyChanged("SelectedBytesText");
            OnPropertyChanged("SelectedCountText");
        }

        public void InvertFilesSelection()
        {
            if (Rule.Kind != RuleKind.Files)
            {
                IsSelected = !_isSelected && CanSelect;
                return;
            }
            _bulkUpdatingFiles = true;
            try
            {
                for (int i = 0; i < _files.Count; i++) _files[i].IsSelected = !_files[i].IsSelected;
            }
            finally
            {
                _bulkUpdatingFiles = false;
            }
            bool any = false;
            for (int i = 0; i < _files.Count; i++) { if (_files[i].IsSelected) { any = true; break; } }
            _isSelected = any;
            OnPropertyChanged("IsSelected");
            OnPropertyChanged("IsChecked");
            OnPropertyChanged("SelectedBytes");
            OnPropertyChanged("SelectedCount");
            OnPropertyChanged("SelectedBytesText");
            OnPropertyChanged("SelectedCountText");
        }

        public int SetDirectorySelection(string filePath, bool selected)
        {
            if (Rule.Kind != RuleKind.Files || string.IsNullOrEmpty(filePath)) return 0;
            string directory;
            try { directory = Path.GetDirectoryName(filePath); }
            catch { return 0; }
            if (string.IsNullOrEmpty(directory)) return 0;

            int changed = 0;
            _bulkUpdatingFiles = true;
            try
            {
                for (int i = 0; i < _files.Count; i++)
                {
                    string other;
                    try { other = Path.GetDirectoryName(_files[i].Path); }
                    catch { continue; }
                    if (!string.Equals(directory, other, StringComparison.OrdinalIgnoreCase)) continue;
                    if (_files[i].IsSelected == selected) continue;
                    _files[i].IsSelected = selected;
                    changed++;
                }
            }
            finally
            {
                _bulkUpdatingFiles = false;
            }
            if (changed > 0)
            {
                _isSelected = SelectedCount > 0;
                OnPropertyChanged("IsSelected");
                OnPropertyChanged("IsChecked");
                OnPropertyChanged("SelectedBytes");
                OnPropertyChanged("SelectedCount");
                OnPropertyChanged("SelectedBytesText");
                OnPropertyChanged("SelectedCountText");
            }
            return changed;
        }

        public List<ScannedFile> GetSelectedFiles()
        {
            List<ScannedFile> selected = new List<ScannedFile>();
            if (Rule.Kind != RuleKind.Files) return selected;
            for (int i = 0; i < _files.Count; i++)
            {
                if (_files[i].IsSelected) selected.Add(_files[i]);
            }
            return selected;
        }

        public void RemoveFiles(IList<ScannedFile> removed)
        {
            if (removed == null || removed.Count == 0) return;
            HashSet<ScannedFile> set = new HashSet<ScannedFile>(removed);
            for (int i = _files.Count - 1; i >= 0; i--)
            {
                if (!set.Contains(_files[i])) continue;
                _files[i].PropertyChanged -= OnFilePropertyChanged;
                _files.RemoveAt(i);
            }
            _bytes = 0;
            _fileCount = _files.Count;
            for (int i = 0; i < _files.Count; i++) _bytes += _files[i].Size;
            bool any = false;
            for (int i = 0; i < _files.Count; i++) { if (_files[i].IsSelected) { any = true; break; } }
            _isSelected = any;
            OnPropertyChanged("Files");
            OnPropertyChanged("Bytes");
            OnPropertyChanged("BytesText");
            OnPropertyChanged("FileCount");
            OnPropertyChanged("FileCountText");
            OnPropertyChanged("CanSelect");
            OnPropertyChanged("IsSelected");
            OnPropertyChanged("IsChecked");
            OnPropertyChanged("SelectedBytes");
            OnPropertyChanged("SelectedCount");
            OnPropertyChanged("SelectedBytesText");
            OnPropertyChanged("SelectedCountText");
        }

        public string Error
        {
            get { return _error; }
            private set
            {
                if (SetField(ref _error, value, "Error"))
                {
                    OnPropertyChanged("HasError");
                }
            }
        }

        public bool HasError { get { return !string.IsNullOrEmpty(_error); } }

        public void ApplyScan(ScanSnapshot snapshot)
        {
            ApplyScan(snapshot, SelectionPolicy.Recommended);
        }

        public void ApplyScan(ScanSnapshot snapshot, SelectionPolicy policy)
        {
            if (snapshot == null) snapshot = new ScanSnapshot();
            Roots = snapshot.Roots ?? new List<RootSummary>();
            Files = snapshot.Files ?? new List<ScannedFile>();
            _bytes = snapshot.Bytes;
            _fileCount = snapshot.FileCount;
            OnPropertyChanged("Bytes");
            OnPropertyChanged("BytesText");
            OnPropertyChanged("FileCount");
            OnPropertyChanged("FileCountText");
            OnPropertyChanged("CanSelect");
            Error = snapshot.Error;
            HasScanned = true;
            bool recommended = Rule.Risk == RiskLevel.Safe && !Rule.RequiresCheckConfirmation;
            bool select = policy == SelectionPolicy.All || (policy == SelectionPolicy.Recommended && recommended);
            if (Rule.Kind == RuleKind.Files)
            {
                SetAllFilesSelected(select);
            }
            else
            {
                IsSelected = select && CanSelect;
            }
        }
    }

    public enum SelectionPolicy
    {
        Recommended,
        All,
        None
    }
}

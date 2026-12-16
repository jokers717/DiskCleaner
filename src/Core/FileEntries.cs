using System;
using System.IO;

namespace DiskCleaner.Core
{
    public class SelectableFileEntry : BindableBase
    {
        private bool _isSelected;

        public string Path { get; set; }
        public string Name { get; set; }
        public string DirectoryPath { get; set; }
        public long Size { get; set; }
        public DateTime LastWriteTime { get; set; }
        public bool IsImportant { get; set; }
        public string SizeText { get { return SizeUtil.Format(Size); } }
        public string LastWriteText { get { return LastWriteTime.ToString("yyyy-MM-dd HH:mm"); } }
        public virtual bool CanSelect { get { return true; } }

        public string ExtensionText
        {
            get
            {
                string ext = string.Empty;
                try { ext = System.IO.Path.GetExtension(Path ?? string.Empty); } catch { }
                if (string.IsNullOrEmpty(ext)) return "FILE";
                ext = ext.TrimStart('.').ToUpperInvariant();
                if (ext.Length > 5) ext = ext.Substring(0, 5);
                return ext;
            }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set { SetField(ref _isSelected, value, "IsSelected"); }
        }
    }

    public class LargeFileEntry : SelectableFileEntry
    {
    }

    public class DuplicateFileEntry : SelectableFileEntry
    {
        private bool _isKeep;

        public bool IsKeep
        {
            get { return _isKeep; }
            set
            {
                if (SetField(ref _isKeep, value, "IsKeep"))
                {
                    OnPropertyChanged("KeepLabel");
                    OnPropertyChanged("CanSelect");
                    if (_isKeep) IsSelected = false;
                }
            }
        }

        public override bool CanSelect { get { return !_isKeep; } }

        public string KeepLabel { get { return _isKeep ? "建议保留" : string.Empty; } }
    }

    public class DuplicateGroup : BindableBase
    {
        private bool _isExpanded;

        public DuplicateGroup()
        {
            Files = new System.Collections.Generic.List<DuplicateFileEntry>();
        }

        public long Size { get; set; }
        public string Hash { get; set; }
        public System.Collections.Generic.List<DuplicateFileEntry> Files { get; set; }
        public long WastedBytes { get { return Math.Max(0, (Files.Count - 1) * Size); } }
        public string SizeText { get { return SizeUtil.Format(Size); } }
        public string WastedText { get { return "可节省 " + SizeUtil.Format(WastedBytes); } }
        public string HeaderText { get { return "重复 " + Files.Count + " 份 · 每份 " + SizeUtil.Format(Size) + " · " + WastedText; } }
        public string DirectoryText
        {
            get
            {
                if (Files.Count == 0) return string.Empty;
                try { return System.IO.Path.GetDirectoryName(Files[0].Path); }
                catch { return string.Empty; }
            }
        }

        public bool IsExpanded
        {
            get { return _isExpanded; }
            set { SetField(ref _isExpanded, value, "IsExpanded"); }
        }
    }
}

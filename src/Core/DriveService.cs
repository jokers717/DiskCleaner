using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    public class DriveInfoModel
    {
        public char Letter { get; set; }
        public string Root { get; set; }
        public string Label { get; set; }
        public string Format { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public long UsedBytes { get; set; }
        public double UsedPercent
        {
            get { return TotalBytes <= 0 ? 0 : (double)UsedBytes / TotalBytes * 100d; }
        }
        public string DisplayName
        {
            get
            {
                string label = string.IsNullOrWhiteSpace(Label) ? "本地磁盘" : Label;
                return Letter + "盘 · " + label;
            }
        }
        public string FreeText { get { return "可用 " + SizeUtil.Format(FreeBytes); } }
        public string TotalText { get { return SizeUtil.Format(TotalBytes); } }
        public string UsedText { get { return SizeUtil.Format(UsedBytes) + " 已用"; } }
    }

    public class DriveService
    {
        public List<DriveInfoModel> GetFixedDrives()
        {
            List<DriveInfoModel> list = new List<DriveInfoModel>();
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    DriveInfo drive = drives[i];
                    try
                    {
                        if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                        if (drive.RootDirectory == null) continue;
                        string root = PathService.NormalizePath(drive.RootDirectory.FullName);
                        if (root.Length < 2) continue;
                        DriveInfoModel model = new DriveInfoModel();
                        model.Letter = char.ToUpperInvariant(root[0]);
                        model.Root = PathService.GetDriveRoot(model.Letter);
                        try { model.Label = drive.VolumeLabel; } catch { model.Label = "本地磁盘"; }
                        try { model.Format = drive.DriveFormat; } catch { model.Format = "NTFS"; }
                        model.TotalBytes = drive.TotalSize;
                        model.FreeBytes = drive.AvailableFreeSpace;
                        model.UsedBytes = Math.Max(0, drive.TotalSize - drive.AvailableFreeSpace);
                        list.Add(model);
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            list.Sort(delegate(DriveInfoModel a, DriveInfoModel b) { return a.Letter.CompareTo(b.Letter); });
            return list;
        }
    }
}

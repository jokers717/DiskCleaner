using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;

namespace DiskCleaner.Core
{
    public enum DefragOperation
    {
        Analyze,
        Optimize
    }

    public class DefragVolumeInfo
    {
        public char Letter { get; set; }
        public string Label { get; set; }
        public string FileSystem { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public long UsedBytes
        {
            get { return Math.Max(0, TotalBytes - FreeBytes); }
        }
        public string MediaType { get; set; }
        public string BusType { get; set; }

        public bool IsSolidState
        {
            get { return string.Equals(MediaType, "SSD", StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsHardDisk
        {
            get { return string.Equals(MediaType, "HDD", StringComparison.OrdinalIgnoreCase); }
        }

        public string MediaTypeText
        {
            get
            {
                if (IsSolidState) return "固态硬盘（SSD）";
                if (IsHardDisk) return "机械硬盘（HDD）";
                return "未知介质类型";
            }
        }

        public string BusTypeText
        {
            get { return string.IsNullOrWhiteSpace(BusType) ? "未知接口" : BusType; }
        }

        public string MediaSummary
        {
            get { return MediaTypeText + " · " + BusTypeText; }
        }

        public string CapacityText
        {
            get { return "总容量 " + SizeUtil.Format(TotalBytes) + " · 可用 " + SizeUtil.Format(FreeBytes); }
        }
    }

    public class DefragAnalysis
    {
        public bool Parsed { get; set; }
        public double? FragmentationPercent { get; set; }
        public long? FragmentedFiles { get; set; }
        public long? MovableFiles { get; set; }
        public long? UnmovableFiles { get; set; }
        public double? AverageFragmentsPerFile { get; set; }
    }

    public class DefragResult
    {
        public bool Success { get; set; }
        public int ExitCode { get; set; }
        public string Output { get; set; }
        public string Error { get; set; }
        public DefragAnalysis Analysis { get; set; }
        public string Summary { get; set; }
    }

    public class DefragService
    {
        public const int FragmentedFileThreshold = 1000;
        public const double RecommendedFragmentationPercent = 10d;

        public DefragVolumeInfo GetVolumeInfo(DriveInfoModel drive)
        {
            if (drive == null) return null;
            DefragVolumeInfo info = new DefragVolumeInfo();
            info.Letter = char.ToUpperInvariant(drive.Letter);
            info.Label = string.IsNullOrWhiteSpace(drive.Label) ? "本地磁盘" : drive.Label;
            info.FileSystem = string.IsNullOrWhiteSpace(drive.Format) ? "NTFS" : drive.Format;
            info.TotalBytes = drive.TotalBytes;
            info.FreeBytes = drive.FreeBytes;
            info.MediaType = "Unknown";
            info.BusType = "未知接口";
            try
            {
                ResolveMedia(info);
            }
            catch
            {
                info.MediaType = "Unknown";
                info.BusType = "未知接口";
            }
            return info;
        }

        private static void ResolveMedia(DefragVolumeInfo info)
        {
            string letterValue = ((int)info.Letter).ToString(CultureInfo.InvariantCulture);
            ManagementScope scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();
            using (ManagementObjectSearcher partitionSearcher = new ManagementObjectSearcher(
                scope, new ObjectQuery("SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter = " + letterValue)))
            using (ManagementObjectCollection partitions = partitionSearcher.Get())
            {
                foreach (ManagementObject partition in partitions)
                {
                    object diskNumberValue = partition["DiskNumber"];
                    if (diskNumberValue == null) continue;
                    string diskId = Convert.ToString(diskNumberValue, CultureInfo.InvariantCulture);
                    using (ManagementObjectSearcher diskSearcher = new ManagementObjectSearcher(
                        scope, new ObjectQuery("SELECT MediaType, BusType FROM MSFT_PhysicalDisk WHERE DeviceId = '" + EscapeWmi(diskId) + "'")))
                    using (ManagementObjectCollection disks = diskSearcher.Get())
                    {
                        foreach (ManagementObject disk in disks)
                        {
                            int media = ToInt(disk["MediaType"]);
                            int bus = ToInt(disk["BusType"]);
                            if (media == 4) info.MediaType = "SSD";
                            else if (media == 3) info.MediaType = "HDD";
                            else info.MediaType = "Unknown";
                            info.BusType = BusTypeName(bus);
                            return;
                        }
                    }
                    return;
                }
            }
        }

        private static string EscapeWmi(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("\\", "\\\\").Replace("'", "\\'");
        }

        private static int ToInt(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static string BusTypeName(int busType)
        {
            switch (busType)
            {
                case 1: return "SCSI";
                case 2: return "ATAPI";
                case 3: return "ATA";
                case 7: return "USB";
                case 8: return "RAID";
                case 10: return "SAS";
                case 11: return "SATA";
                case 14: return "虚拟磁盘";
                case 17: return "NVMe";
                case 18: return "SCM";
                case 19: return "UFS";
                default: return busType > 0 ? "总线类型 " + busType.ToString(CultureInfo.InvariantCulture) : "未知接口";
            }
        }

        public static string BuildArguments(char letter, DefragOperation operation)
        {
            string verb = operation == DefragOperation.Analyze ? "/A" : "/O";
            return char.ToUpperInvariant(letter).ToString(CultureInfo.InvariantCulture) + ": " + verb + " /V";
        }

        public DefragResult Run(char letter, DefragOperation operation, Action<string> onOutput)
        {
            DefragResult result = new DefragResult();
            result.ExitCode = -1;
            result.Output = string.Empty;
            result.Error = string.Empty;
            StringBuilder output = new StringBuilder();
            StringBuilder error = new StringBuilder();

            ProcessStartInfo startInfo = new ProcessStartInfo();
            string exePath = Path.Combine(Environment.SystemDirectory, "defrag.exe");
            startInfo.FileName = File.Exists(exePath) ? exePath : "defrag.exe";
            startInfo.Arguments = BuildArguments(letter, operation);
            startInfo.UseShellExecute = false;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            startInfo.CreateNoWindow = true;
            try
            {
                Encoding encoding = GetConsoleEncoding();
                startInfo.StandardOutputEncoding = encoding;
                startInfo.StandardErrorEncoding = encoding;
            }
            catch
            {
            }

            try
            {
                using (Process process = new Process())
                {
                    process.StartInfo = startInfo;
                    object sync = new object();
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        lock (sync) { output.AppendLine(e.Data); }
                        if (onOutput != null)
                        {
                            try { onOutput(e.Data); }
                            catch { }
                        }
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        lock (sync) { error.AppendLine(e.Data); }
                        if (onOutput != null)
                        {
                            try { onOutput(e.Data); }
                            catch { }
                        }
                    };
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    process.WaitForExit();
                    result.ExitCode = process.ExitCode;
                    result.Success = result.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = ex.Message;
            }

            result.Output = output.ToString();
            if (string.IsNullOrEmpty(result.Error)) result.Error = error.ToString().Trim();
            result.Analysis = operation == DefragOperation.Analyze ? ParseAnalysis(result.Output) : null;
            result.Summary = BuildSummary(letter, operation, result, result.Analysis);
            return result;
        }

        private static Encoding GetConsoleEncoding()
        {
            try
            {
                int codePage = CultureInfo.CurrentCulture.TextInfo.OEMCodePage;
                if (codePage > 0) return Encoding.GetEncoding(codePage);
            }
            catch
            {
            }
            return Encoding.Default;
        }

        public static DefragAnalysis ParseAnalysis(string output)
        {
            DefragAnalysis analysis = new DefragAnalysis();
            if (string.IsNullOrEmpty(output)) return analysis;

            Match percent = Regex.Match(output,
                @"(?im)^\s*(?:Total fragmented space|Total fragmentation|总碎片空间|总碎片化空间|碎片空间|碎片化空间|总碎片率)\s*(?:\s*[:：]\s*=?|\s*=)\s*([0-9]+(?:[.,][0-9]+)?)\s*%");
            if (percent.Success)
            {
                double value;
                if (TryParseDouble(percent.Groups[1].Value, out value)) analysis.FragmentationPercent = value;
            }

            Match files = Regex.Match(output,
                @"(?im)^\s*(?:Files with fragmented extents|Total fragmented files|具有碎片扩展的文件数|具有碎片区的文件数|有碎片的文件数|碎片文件总数|碎片文件数|碎片化文件数)\s*(?:\s*[:：]\s*=?|\s*=)\s*([0-9][0-9,，.]*)");
            if (files.Success)
            {
                long value;
                if (TryParseLong(files.Groups[1].Value, out value)) analysis.FragmentedFiles = value;
            }

            Match movable = Regex.Match(output,
                @"(?im)^\s*(?:Movable files and folders|可移动文件与文件夹|可移动文件和文件夹)\s*(?:\s*[:：]\s*=?|\s*=)\s*([0-9][0-9,，.]*)");
            if (movable.Success)
            {
                long value;
                if (TryParseLong(movable.Groups[1].Value, out value)) analysis.MovableFiles = value;
            }

            Match unmovable = Regex.Match(output,
                @"(?im)^\s*(?:Unmovable files and folders|不可移动文件与文件夹|不可移动文件和文件夹)\s*(?:\s*[:：]\s*=?|\s*=)\s*([0-9][0-9,，.]*)");
            if (unmovable.Success)
            {
                long value;
                if (TryParseLong(unmovable.Groups[1].Value, out value)) analysis.UnmovableFiles = value;
            }

            Match average = Regex.Match(output,
                @"(?im)^\s*(?:Average fragments per file|每个文件的平均碎片数|平均每个文件的碎片数)\s*(?:\s*[:：]\s*=?|\s*=)\s*([0-9]+(?:[.,][0-9]+)?)");
            if (average.Success)
            {
                double value;
                if (TryParseDouble(average.Groups[1].Value, out value)) analysis.AverageFragmentsPerFile = value;
            }

            analysis.Parsed = analysis.FragmentationPercent.HasValue
                || analysis.FragmentedFiles.HasValue
                || analysis.MovableFiles.HasValue
                || analysis.UnmovableFiles.HasValue
                || analysis.AverageFragmentsPerFile.HasValue;
            return analysis;
        }

        private static bool TryParseLong(string text, out long value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string cleaned = text.Replace(",", string.Empty).Replace("，", string.Empty).Replace(".", string.Empty).Trim();
            return long.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseDouble(string text, out double value)
        {
            value = 0d;
            if (string.IsNullOrEmpty(text)) return false;
            string cleaned = text.Replace("，", string.Empty).Trim();
            if (cleaned.IndexOf('.') >= 0 && cleaned.IndexOf(',') >= 0) cleaned = cleaned.Replace(",", string.Empty);
            else if (cleaned.IndexOf(',') >= 0) cleaned = cleaned.Replace(',', '.');
            return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        public static string GetRecommendation(DefragVolumeInfo info, DefragAnalysis analysis)
        {
            if (info == null) return string.Empty;
            if (info.IsSolidState)
            {
                return "当前为固态硬盘（SSD）。SSD 不需要传统碎片整理，优化会由 Windows 发送 TRIM 指令；即使碎片率显示较高也不代表需要整理。";
            }
            if (info.IsHardDisk)
            {
                if (analysis != null && analysis.Parsed)
                {
                    bool overFiles = analysis.FragmentedFiles.HasValue && analysis.FragmentedFiles.Value >= FragmentedFileThreshold;
                    bool overPercent = analysis.FragmentationPercent.HasValue && analysis.FragmentationPercent.Value >= RecommendedFragmentationPercent;
                    if (overFiles || overPercent)
                    {
                        return "机械硬盘碎片较多，建议执行优化。Windows 会整理碎片文件；过程中可继续使用电脑，但请不要关闭程序或断电。";
                    }
                    if (analysis.FragmentedFiles.HasValue || analysis.FragmentationPercent.HasValue)
                    {
                        return "当前碎片程度低于建议整理阈值（" + FragmentedFileThreshold.ToString(CultureInfo.InvariantCulture) + " 个碎片文件或 " +
                            RecommendedFragmentationPercent.ToString("0", CultureInfo.InvariantCulture) + "% 碎片率），可暂不优化。";
                    }
                }
                return "当前为机械硬盘，建议先执行分析，再根据碎片程度决定是否优化。";
            }
            return "未识别出磁盘介质类型。执行优化时 Windows 会按实际磁盘类型自动选择传统碎片整理或 TRIM，不会在 SSD 上执行深度整理。";
        }

        private static string BuildSummary(char letter, DefragOperation operation, DefragResult result, DefragAnalysis analysis)
        {
            if (!result.Success)
            {
                string prefix = operation == DefragOperation.Analyze ? "分析失败" : "优化失败";
                string message = prefix + "（退出码 " + result.ExitCode.ToString(CultureInfo.InvariantCulture) + "）";
                if (!string.IsNullOrWhiteSpace(result.Error)) message += "：" + result.Error;
                return message;
            }

            if (operation == DefragOperation.Optimize)
            {
                return letter.ToString(CultureInfo.InvariantCulture).ToUpperInvariant() + ": 优化完成。Windows 已按磁盘类型执行相应优化。";
            }

            DefragAnalysis data = analysis ?? ParseAnalysis(result.Output);
            if (data != null && data.Parsed)
            {
                StringBuilder builder = new StringBuilder(letter.ToString(CultureInfo.InvariantCulture).ToUpperInvariant() + ": 分析完成");
                if (data.FragmentationPercent.HasValue)
                {
                    builder.Append("，碎片率 ").Append(data.FragmentationPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)).Append("%");
                }
                if (data.FragmentedFiles.HasValue)
                {
                    builder.Append("，带有碎片的文件 ").Append(data.FragmentedFiles.Value.ToString("N0", CultureInfo.InvariantCulture)).Append(" 个");
                }
                if (data.AverageFragmentsPerFile.HasValue)
                {
                    builder.Append("，平均每文件碎片数 ").Append(data.AverageFragmentsPerFile.Value.ToString("0.##", CultureInfo.InvariantCulture));
                }
                return builder.ToString();
            }
            return letter.ToString(CultureInfo.InvariantCulture).ToUpperInvariant() + ": 分析完成，但未能从 Windows 输出中解析出碎片数据，请查看下方原始输出。";
        }
    }
}

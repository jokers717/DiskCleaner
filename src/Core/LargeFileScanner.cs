using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace DiskCleaner.Core
{
    public class LargeScanResult
    {
        public LargeScanResult()
        {
            Files = new List<LargeFileEntry>();
        }

        public List<LargeFileEntry> Files { get; set; }
        public long ScannedFiles { get; set; }
        public long ScannedBytes { get; set; }
        public long CandidateCount { get; set; }
        public long CandidateBytes { get; set; }
        public bool Canceled { get; set; }
        public string Error { get; set; }
    }

    public class LargeFileScanner
    {
        private static readonly string[] TopLevelSkipNames = new string[]
        {
            "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Recovery",
            "PerfLogs", "Config.Msi", "$WinREAgent", "$Windows.~BT", "$Windows.~WS",
            "Windows.old", "MSOCache", "System Volume Information", "$Recycle.Bin", "OneDriveTemp"
        };

        public LargeScanResult Scan(string root, long minSize, int maxResults, CancellationToken token, Action progress)
        {
            LargeScanResult result = new LargeScanResult();
            root = PathService.NormalizePath(root);
            if (root.Length == 0 || !Directory.Exists(root))
            {
                result.Error = "扫描目录不存在: " + root;
                return result;
            }
            if (minSize < 0) minSize = 0;
            List<LargeFileEntry> candidates = new List<LargeFileEntry>();
            Stack<string> pending = new Stack<string>();
            pending.Push(root);
            long scanned = 0;
            int sinceProgress = 0;

            while (pending.Count > 0)
            {
                if (token.IsCancellationRequested) { result.Canceled = true; break; }
                string dir = pending.Pop();
                FileSystemInfo[] entries;
                try
                {
                    entries = FileTreeWalker.GetEntries(dir);
                }
                catch
                {
                    continue;
                }

                for (int i = 0; i < entries.Length; i++)
                {
                    FileInfo info = entries[i] as FileInfo;
                    if (info == null) continue;
                    if (token.IsCancellationRequested) { result.Canceled = true; break; }
                    string file = info.FullName;
                    if (SafetyGuard.IsBlockedFileName(file)) continue;
                    try
                    {
                        FileAttributes attributes;
                        long size;
                        DateTime lastWriteUtc;
                        if (!FileTreeWalker.TryGetFileData(info, out attributes, out size, out lastWriteUtc)) continue;
                        if ((attributes & (FileAttributes.Directory | FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) continue;
                        if (size < minSize) continue;
                        scanned++;
                        result.ScannedBytes += size;
                        result.CandidateCount++;
                        result.CandidateBytes += size;
                        LargeFileEntry entry = new LargeFileEntry();
                        entry.Path = file;
                        entry.Name = Path.GetFileName(file);
                        entry.DirectoryPath = dir;
                        entry.Size = size;
                        entry.LastWriteTime = lastWriteUtc.ToLocalTime();
                        entry.IsImportant = false;
                        entry.IsSelected = false;
                        candidates.Add(entry);
                        sinceProgress++;
                        if (sinceProgress >= 500)
                        {
                            sinceProgress = 0;
                            if (progress != null) progress();
                        }
                    }
                    catch
                    {
                    }
                }
                if (result.Canceled) break;

                bool atRoot = string.Equals(dir, root, StringComparison.OrdinalIgnoreCase);
                for (int i = 0; i < entries.Length; i++)
                {
                    DirectoryInfo childInfo = entries[i] as DirectoryInfo;
                    if (childInfo == null) continue;
                    if (token.IsCancellationRequested) { result.Canceled = true; break; }
                    string child = childInfo.FullName;
                    string name = childInfo.Name;
                    if (atRoot && IsTopLevelSkipName(name)) continue;
                    if (IsAlwaysSkipDirName(name)) continue;
                    try
                    {
                        FileAttributes attributes = childInfo.Attributes;
                        if (SafetyGuard.IsReparseOrPlaceholder(attributes)) continue;
                        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
                    }
                    catch
                    {
                        continue;
                    }
                    pending.Push(child);
                }
            }

            result.ScannedFiles = scanned;
            candidates.Sort(delegate(LargeFileEntry a, LargeFileEntry b) { return b.Size.CompareTo(a.Size); });
            int take = maxResults <= 0 ? candidates.Count : Math.Min(maxResults, candidates.Count);
            for (int i = 0; i < take; i++) result.Files.Add(candidates[i]);
            return result;
        }

        private static bool IsTopLevelSkipName(string name)
        {
            for (int i = 0; i < TopLevelSkipNames.Length; i++)
            {
                if (string.Equals(name, TopLevelSkipNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool IsAlwaysSkipDirName(string name)
        {
            return string.Equals(name, "System Volume Information", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "$Extend", StringComparison.OrdinalIgnoreCase);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DiskCleaner.Core
{
    public class DuplicateScanResult
    {
        public DuplicateScanResult()
        {
            Groups = new List<DuplicateGroup>();
        }

        public List<DuplicateGroup> Groups { get; set; }
        public long ScannedFiles { get; set; }
        public long ScannedBytes { get; set; }
        public long DuplicateGroupCount { get; set; }
        public long WastedBytes { get; set; }
        public bool Canceled { get; set; }
        public string Error { get; set; }
    }

    public class DuplicateScanner
    {
        private const int QuickHashBytes = 64 * 1024;

        private static readonly string[] TopLevelSkipNames = new string[]
        {
            "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Recovery",
            "PerfLogs", "Config.Msi", "$WinREAgent", "$Windows.~BT", "$Windows.~WS",
            "Windows.old", "MSOCache", "System Volume Information", "$Recycle.Bin", "OneDriveTemp"
        };

        private class FileLite
        {
            public string Path;
            public long Size;
            public DateTime LastWriteTime;
            public int Index;
        }

        public DuplicateScanResult Scan(string root, long minSize, int maxResults, CancellationToken token, Action progress)
        {
            DuplicateScanResult result = new DuplicateScanResult();
            root = PathService.NormalizePath(root);
            if (root.Length == 0 || !Directory.Exists(root))
            {
                result.Error = "扫描目录不存在: " + root;
                return result;
            }
            if (minSize <= 0) minSize = 1;

            Dictionary<long, List<FileLite>> bySize = new Dictionary<long, List<FileLite>>();
            Stack<string> pending = new Stack<string>();
            pending.Push(root);
            long scannedFiles = 0;
            long scannedBytes = 0;
            int index = 0;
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
                        scannedFiles++;
                        scannedBytes += size;
                        FileLite lite = new FileLite();
                        lite.Path = file;
                        lite.Size = size;
                        lite.LastWriteTime = lastWriteUtc;
                        lite.Index = index++;
                        List<FileLite> group;
                        if (!bySize.TryGetValue(size, out group))
                        {
                            group = new List<FileLite>();
                            bySize[size] = group;
                        }
                        group.Add(lite);
                        sinceProgress++;
                        if (sinceProgress >= 1000)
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
                    if (atRoot && IsInList(name, TopLevelSkipNames)) continue;
                    if (string.Equals(name, "System Volume Information", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, "$Extend", StringComparison.OrdinalIgnoreCase)) continue;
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

            result.ScannedFiles = scannedFiles;
            result.ScannedBytes = scannedBytes;
            if (result.Canceled) return result;

            List<DuplicateGroup> allGroups = new List<DuplicateGroup>();
            int hashed = 0;
            foreach (KeyValuePair<long, List<FileLite>> pair in bySize)
            {
                if (token.IsCancellationRequested) { result.Canceled = true; break; }
                if (pair.Value.Count < 2) continue;

                List<FileLite> candidates;
                if (pair.Key > QuickHashBytes)
                {
                    Dictionary<string, List<FileLite>> byQuick = new Dictionary<string, List<FileLite>>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < pair.Value.Count; i++)
                    {
                        if (token.IsCancellationRequested) { result.Canceled = true; break; }
                        FileLite lite = pair.Value[i];
                        string quickHash;
                        if (!ComputeHash(lite.Path, QuickHashBytes, token, out quickHash))
                        {
                            if (token.IsCancellationRequested) { result.Canceled = true; break; }
                            continue;
                        }
                        if (quickHash == null) continue;
                        hashed++;
                        if (hashed % 50 == 0 && progress != null) progress();
                        try
                        {
                            if (new FileInfo(lite.Path).Length != lite.Size) continue;
                        }
                        catch
                        {
                            continue;
                        }
                        List<FileLite> quickGroup;
                        if (!byQuick.TryGetValue(quickHash, out quickGroup))
                        {
                            quickGroup = new List<FileLite>();
                            byQuick[quickHash] = quickGroup;
                        }
                        quickGroup.Add(lite);
                    }
                    if (result.Canceled) break;
                    candidates = new List<FileLite>();
                    foreach (KeyValuePair<string, List<FileLite>> qp in byQuick)
                    {
                        if (qp.Value.Count >= 2) candidates.AddRange(qp.Value);
                    }
                }
                else
                {
                    candidates = pair.Value;
                }

                Dictionary<string, List<FileLite>> byHash = new Dictionary<string, List<FileLite>>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (token.IsCancellationRequested) { result.Canceled = true; break; }
                    FileLite lite = candidates[i];
                    string hash;
                    if (!ComputeHash(lite.Path, token, out hash))
                    {
                        if (token.IsCancellationRequested) { result.Canceled = true; break; }
                        continue;
                    }
                    if (hash == null) continue;
                    hashed++;
                    if (hashed % 50 == 0 && progress != null) progress();
                    try
                    {
                        if (new FileInfo(lite.Path).Length != lite.Size) continue;
                    }
                    catch
                    {
                        continue;
                    }
                    List<FileLite> hashGroup;
                    if (!byHash.TryGetValue(hash, out hashGroup))
                    {
                        hashGroup = new List<FileLite>();
                        byHash[hash] = hashGroup;
                    }
                    hashGroup.Add(lite);
                }
                if (result.Canceled) break;
                foreach (KeyValuePair<string, List<FileLite>> hp in byHash)
                {
                    if (hp.Value.Count < 2) continue;
                    List<FileLite> sorted = new List<FileLite>(hp.Value);
                    sorted.Sort(delegate(FileLite a, FileLite b)
                    {
                        int c = a.LastWriteTime.CompareTo(b.LastWriteTime);
                        if (c != 0) return c;
                        return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
                    });
                    DuplicateGroup group = new DuplicateGroup();
                    group.Size = sorted[0].Size;
                    group.Hash = hp.Key;
                    for (int i = 0; i < sorted.Count; i++)
                    {
                        DuplicateFileEntry entry = new DuplicateFileEntry();
                        entry.Path = sorted[i].Path;
                        entry.Name = Path.GetFileName(sorted[i].Path);
                        entry.DirectoryPath = Path.GetDirectoryName(sorted[i].Path);
                        entry.Size = sorted[i].Size;
                        entry.LastWriteTime = sorted[i].LastWriteTime.ToLocalTime();
                        entry.IsImportant = false;
                        entry.IsKeep = i == 0;
                        entry.IsSelected = i != 0;
                        group.Files.Add(entry);
                    }
                    result.DuplicateGroupCount++;
                    result.WastedBytes += group.WastedBytes;
                    allGroups.Add(group);
                }
            }

            allGroups.Sort(delegate(DuplicateGroup a, DuplicateGroup b) { return b.WastedBytes.CompareTo(a.WastedBytes); });
            int take = maxResults <= 0 ? allGroups.Count : Math.Min(maxResults, allGroups.Count);
            for (int i = 0; i < take; i++) result.Groups.Add(allGroups[i]);
            return result;
        }

        private static bool ComputeHash(string path, CancellationToken token, out string hash)
        {
            return ComputeHash(path, 0, token, out hash);
        }

        private static bool ComputeHash(string path, long maxBytes, CancellationToken token, out string hash)
        {
            hash = null;
            try
            {
                using (MD5 md5 = MD5.Create())
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan))
                {
                    byte[] buffer = new byte[65536];
                    int read;
                    long remaining = maxBytes > 0 ? maxBytes : long.MaxValue;
                    while (remaining > 0)
                    {
                        if (token.IsCancellationRequested) return false;
                        int want = buffer.Length;
                        if (remaining < want) want = (int)remaining;
                        read = stream.Read(buffer, 0, want);
                        if (read <= 0) break;
                        md5.TransformBlock(buffer, 0, read, buffer, 0);
                        remaining -= read;
                    }
                    md5.TransformFinalBlock(new byte[0], 0, 0);
                    byte[] bytes = md5.Hash;
                    StringBuilder builder = new StringBuilder(bytes.Length * 2);
                    for (int i = 0; i < bytes.Length; i++) builder.Append(bytes[i].ToString("x2"));
                    hash = builder.ToString();
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool IsInList(string name, string[] list)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(name, list[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}

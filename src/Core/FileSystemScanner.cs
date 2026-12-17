using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace DiskCleaner.Core
{
    public static class FileSystemScanner
    {
        private static readonly ConcurrentDictionary<string, Regex> WildcardCache = new ConcurrentDictionary<string, Regex>(StringComparer.Ordinal);

        public static ScanSnapshot Scan(IList<CleanupTarget> targets, CancellationToken token, Action<long> progress)
        {
            ScanSnapshot snapshot = new ScanSnapshot();
            if (targets == null || targets.Count == 0) return snapshot;
            List<string> errors = new List<string>();
            long totalScanned = 0;

            for (int ti = 0; ti < targets.Count; ti++)
            {
                token.ThrowIfCancellationRequested();
                CleanupTarget target = targets[ti];
                if (target == null) continue;
                string root = PathService.NormalizePath(target.Root);
                if (root.Length == 0 || !Directory.Exists(root)) continue;
                if (SafetyGuard.IsDangerousRoot(root))
                {
                    AddError(errors, "已阻止不安全的清理路径: " + root);
                    continue;
                }
                if (SafetyGuard.IsReparseOrPlaceholder(root))
                {
                    AddError(errors, "已跳过重解析点/云端占位目录: " + root);
                    continue;
                }

                long rootBytes = 0;
                int rootFiles = 0;
                Stack<string> pending = new Stack<string>();
                pending.Push(root);
                while (pending.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    string directory = pending.Pop();
                    FileSystemInfo[] entries;
                    try { entries = FileTreeWalker.GetEntries(directory); }
                    catch (Exception ex)
                    {
                        AddError(errors, "无法读取目录: " + directory + " (" + ex.Message + ")");
                        continue;
                    }

                    // 先处理文件，再压入子目录，保持与旧实现一致的遍历顺序。
                    for (int i = 0; i < entries.Length; i++)
                    {
                        FileInfo info = entries[i] as FileInfo;
                        if (info == null) continue;
                        token.ThrowIfCancellationRequested();
                        string file = info.FullName;
                        string fileName = info.Name;
                        if (!MatchesAny(fileName, target.IncludePatterns)) continue;
                        if (target.ExcludePatterns != null && target.ExcludePatterns.Length > 0 &&
                            MatchesAny(fileName, target.ExcludePatterns)) continue;
                        if (SafetyGuard.IsBlockedFileName(file)) continue;
                        if (!FileSafetyClassifier.IsAllowedBySafety(file, target)) continue;
                        FileAttributes attributes;
                        long length;
                        DateTime lastWrite;
                        if (!FileTreeWalker.TryGetFileData(info, out attributes, out length, out lastWrite)) continue;
                        if (SafetyGuard.IsReparseOrPlaceholder(attributes)) continue;

                        if (target.MinAgeDays > 0 && lastWrite > DateTime.UtcNow.AddDays(-target.MinAgeDays)) continue;

                        snapshot.Files.Add(new ScannedFile { Path = file, Size = length, LastWriteTimeUtc = lastWrite });
                        rootBytes += length;
                        rootFiles++;
                        totalScanned++;
                        if (progress != null && totalScanned % 500 == 0) progress(totalScanned);
                    }

                    if (!target.Recursive) continue;
                    for (int i = 0; i < entries.Length; i++)
                    {
                        DirectoryInfo sub = entries[i] as DirectoryInfo;
                        if (sub == null) continue;
                        token.ThrowIfCancellationRequested();
                        FileAttributes attributes;
                        if (!FileTreeWalker.TryGetAttributes(sub, out attributes)) continue;
                        if (SafetyGuard.IsReparseOrPlaceholder(attributes)) continue;
                        // 存档目录与云同步目录是用户数据，不进入缓存/日志扫描的递归。
                        if (FileSafetyClassifier.IsProtectedDirectoryName(sub.Name)) continue;
                        pending.Push(sub.FullName);
                    }
                }

                if (rootFiles > 0)
                {
                    snapshot.Roots.Add(new RootSummary
                    {
                        Path = root,
                        Bytes = rootBytes,
                        FileCount = rootFiles,
                        Exists = true
                    });
                }
            }

            snapshot.Roots.Sort(delegate(RootSummary a, RootSummary b) { return b.Bytes.CompareTo(a.Bytes); });
            snapshot.Files.Sort(delegate(ScannedFile a, ScannedFile b)
            {
                int cmp = b.Size.CompareTo(a.Size);
                if (cmp != 0) return cmp;
                return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
            });
            long bytes = 0;
            for (int i = 0; i < snapshot.Files.Count; i++) bytes += snapshot.Files[i].Size;
            snapshot.Bytes = bytes;
            snapshot.FileCount = snapshot.Files.Count;
            if (errors.Count > 0)
            {
                int take = Math.Min(errors.Count, 8);
                string message = string.Join("；", errors.Take(take).ToArray());
                if (errors.Count > take) message += "；另有 " + (errors.Count - take) + " 项访问错误";
                snapshot.Error = message;
            }
            return snapshot;
        }

        private static void AddError(List<string> errors, string text)
        {
            if (errors.Count < 100) errors.Add(text);
        }

        public static bool MatchesAny(string fileName, string[] patterns)
        {
            if (patterns == null || patterns.Length == 0) return true;
            for (int i = 0; i < patterns.Length; i++)
            {
                if (WildcardMatch(fileName, patterns[i])) return true;
            }
            return false;
        }

        public static bool WildcardMatch(string input, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return false;
            Regex regex;
            if (!WildcardCache.TryGetValue(pattern, out regex))
            {
                string expression = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                regex = new Regex(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
                regex = WildcardCache.GetOrAdd(pattern, regex);
            }
            return regex.IsMatch(input ?? string.Empty);
        }
    }

    public class RuleScanner
    {
        public ScanSnapshot Scan(CleanupRule rule, CancellationToken token)
        {
            ScanSnapshot snapshot = new ScanSnapshot();
            if (rule == null) return snapshot;
            if (rule.Kind == RuleKind.System)
            {
                return SystemCleanupService.Scan(rule, token);
            }
            if (rule.Kind == RuleKind.RecycleBin)
            {
                string root = rule.Targets != null && rule.Targets.Count > 0 ? rule.Targets[0].Root : string.Empty;
                long bytes;
                long items;
                bool ok = RecycleBinService.GetInfo(root, out bytes, out items);
                snapshot.Bytes = bytes;
                snapshot.FileCount = items > int.MaxValue ? int.MaxValue : (int)items;
                if (ok)
                {
                    snapshot.Roots.Add(new RootSummary
                    {
                        Path = PathService.NormalizePath(root),
                        Bytes = bytes,
                        FileCount = snapshot.FileCount,
                        Exists = true
                    });
                }
                else
                {
                    snapshot.Error = "无法读取回收站信息。";
                }
                return snapshot;
            }
            return FileSystemScanner.Scan(rule.Targets, token, null);
        }
    }
}

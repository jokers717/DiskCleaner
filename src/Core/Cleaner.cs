using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace DiskCleaner.Core
{
    public class CleanResult
    {
        public CleanResult()
        {
            FailureSummaries = new List<string>();
        }

        public long BytesFreed { get; set; }
        public long BytesRecycled { get; set; }
        public long BytesEmptied { get; set; }
        public int Deleted { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public int RemovedDirectories { get; set; }
        public bool Canceled { get; set; }
        public List<string> FailureSummaries { get; private set; }

        public void AddFailure(string text)
        {
            if (FailureSummaries.Count < 10) FailureSummaries.Add(text);
        }
    }

    public class Cleaner
    {
        private readonly LogService _log;
        private readonly BackupService _backup;

        public Cleaner(LogService log) : this(log, null)
        {
        }

        public Cleaner(LogService log, BackupService backup)
        {
            _log = log;
            _backup = backup ?? new BackupService(BackupService.GetDefaultRoot(), log);
        }

        public BackupService Backup
        {
            get { return _backup; }
        }

        public CleanResult Clean(CleanupItem item, CancellationToken token, IProgress<string> progress)
        {
            return Clean(item, token, progress, DeleteStrategy.Backup);
        }

        public CleanResult Clean(CleanupItem item, CancellationToken token, IProgress<string> progress, DeleteStrategy strategy)
        {
            if (item == null) throw new ArgumentNullException("item");
            if (item.Rule.Kind == RuleKind.System) return CleanSystem(item, token, progress);
            if (item.Rule.Kind == RuleKind.RecycleBin)
            {
                CleanResult unsupported = new CleanResult();
                unsupported.Failed++;
                unsupported.AddFailure("系统回收站已不再作为清理目标，请使用磁盘清理器备份。");
                return unsupported;
            }
            List<ScannedFile> selected = new List<ScannedFile>();
            for (int i = 0; i < item.Files.Count; i++)
            {
                if (item.Files[i].IsSelected) selected.Add(item.Files[i]);
            }
            return CleanFilesInternal(item, selected, token, progress, strategy);
        }

        public CleanResult CleanFiles(CleanupItem item, IList<ScannedFile> files, CancellationToken token, IProgress<string> progress)
        {
            return CleanFiles(item, files, token, progress, DeleteStrategy.Backup);
        }

        public CleanResult CleanFiles(CleanupItem item, IList<ScannedFile> files, CancellationToken token, IProgress<string> progress, DeleteStrategy strategy)
        {
            if (item == null) throw new ArgumentNullException("item");
            if (item.Rule.Kind == RuleKind.System)
            {
                return CleanSystem(item, token, progress);
            }
            if (files == null)
            {
                List<ScannedFile> selected = new List<ScannedFile>();
                for (int i = 0; i < item.Files.Count; i++)
                {
                    if (item.Files[i].IsSelected) selected.Add(item.Files[i]);
                }
                return CleanFilesInternal(item, selected, token, progress, strategy);
            }
            return CleanFilesInternal(item, files, token, progress, strategy);
        }

        private CleanResult CleanSystem(CleanupItem item, CancellationToken token, IProgress<string> progress)
        {
            if (!item.IsSelected)
            {
                CleanResult skipped = new CleanResult();
                _log.Write("系统清理", item.Name, 0, "跳过", "未勾选");
                return skipped;
            }
            CleanResult result = SystemCleanupService.Clean(item, token, progress);
            string detail = result.FailureSummaries.Count > 0
                ? string.Join("；", result.FailureSummaries.ToArray())
                : ("处理 " + result.Deleted + " 项");
            string state = result.Canceled ? "已取消" : (result.Failed > 0 ? "失败" : "成功");
            _log.Write("系统清理", item.Rule.Name, result.BytesFreed, state, detail);
            return result;
        }

        private CleanResult CleanFilesInternal(CleanupItem item, IList<ScannedFile> requestedFiles, CancellationToken token, IProgress<string> progress, DeleteStrategy strategy)
        {
            CleanResult result = new CleanResult();
            CleanupRule rule = item.Rule;
            List<CleanupTarget> targets = new List<CleanupTarget>();
            for (int i = 0; i < rule.Targets.Count; i++)
            {
                CleanupTarget target = rule.Targets[i];
                string root = PathService.NormalizePath(target.Root);
                if (root.Length == 0 || !Directory.Exists(root)) continue;
                if (SafetyGuard.IsDangerousRoot(root))
                {
                    result.Failed++;
                    result.AddFailure("已阻止不安全的清理路径: " + root);
                    _log.Write("清理规则", rule.Name, 0, "阻止", "不安全的路径: " + root);
                    continue;
                }
                targets.Add(target);
            }
            if (targets.Count == 0)
            {
                result.Failed++;
                if (result.FailureSummaries.Count == 0) result.AddFailure("没有可清理的有效目录。");
                _log.Write("清理规则", rule.Name, 0, "失败", "没有可清理的有效目录");
                return result;
            }

            List<ScannedFile> candidates = new List<ScannedFile>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (requestedFiles != null)
            {
                for (int i = 0; i < requestedFiles.Count; i++)
                {
                    ScannedFile file = requestedFiles[i];
                    if (file == null || string.IsNullOrEmpty(file.Path)) continue;
                    if (seen.Add(file.Path)) candidates.Add(file);
                }
            }
            if (candidates.Count == 0)
            {
                _log.Write("清理规则", rule.Name, 0, "完成", "没有选中可清理的文件");
                return result;
            }

            List<ScannedFile> valid = new List<ScannedFile>();
            int total = candidates.Count;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (token.IsCancellationRequested)
                {
                    result.Canceled = true;
                    break;
                }
                ScannedFile file = candidates[i];
                if (progress != null && (i + 1) % 100 == 0)
                    progress.Report("正在检查 " + rule.Name + "：" + (i + 1) + " / " + total);
                CleanupTarget matchedTarget = FindMatchingTarget(targets, file.Path);
                if (matchedTarget == null)
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过", "不在允许的清理目录内");
                    continue;
                }
                if (SafetyGuard.IsBlockedFileName(file.Path))
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过", "系统保护文件");
                    continue;
                }
                if (PathService.IsSameOrUnder(file.Path, _backup.Root))
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过", "文件位于磁盘清理器备份目录内");
                    continue;
                }
                if (!File.Exists(file.Path))
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过", "文件已不存在");
                    continue;
                }
                if (!FileSystemScanner.MatchesAny(Path.GetFileName(file.Path), matchedTarget.IncludePatterns))
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过", "文件名不再匹配清理规则");
                    continue;
                }
                if (!FileSafetyClassifier.IsAllowedBySafety(file.Path, matchedTarget))
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过",
                        FileSafetyClassifier.GetRejectionReason(file.Path, matchedTarget));
                    continue;
                }
                if (matchedTarget.MinAgeDays > 0)
                {
                    DateTime lastWrite;
                    try { lastWrite = File.GetLastWriteTimeUtc(file.Path); }
                    catch
                    {
                        result.Skipped++;
                        _log.Write("清理", file.Path, file.Size, "跳过", "无法读取修改时间");
                        continue;
                    }
                    if (lastWrite > DateTime.UtcNow.AddDays(-matchedTarget.MinAgeDays))
                    {
                        result.Skipped++;
                        _log.Write("清理", file.Path, file.Size, "跳过", "未超过最小保留时间");
                        continue;
                    }
                }
                if (SafetyGuard.HasUnsafeSegment(matchedTarget.Root, file.Path))
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过", "路径经过重解析点、云端占位符或不安全目录");
                    continue;
                }
                long currentSize;
                try
                {
                    FileInfo info = new FileInfo(file.Path);
                    if (!info.Exists)
                    {
                        result.Skipped++;
                        continue;
                    }
                    currentSize = info.Length;
                    file.Size = currentSize;
                }
                catch
                {
                    result.Skipped++;
                    _log.Write("清理", file.Path, file.Size, "跳过", "无法读取文件信息");
                    continue;
                }
                valid.Add(file);
            }

            if (valid.Count == 0)
            {
                string emptyState = result.Canceled ? "已取消" : "完成";
                _log.Write("清理规则", rule.Name, 0, emptyState,
                    strategy == DeleteStrategy.Direct ? "没有可直接删除的文件" : "没有可备份并清理的文件");
                return result;
            }

            if (strategy == DeleteStrategy.Direct)
            {
                return DeleteFilesDirectly(item, valid, result, token, progress);
            }

            List<string> paths = new List<string>();
            for (int i = 0; i < valid.Count; i++) paths.Add(valid[i].Path);
            if (progress != null) progress.Report("正在把 " + valid.Count + " 个文件移入磁盘清理器备份…");

            BackupBatchResult backupResult;
            try
            {
                backupResult = _backup.BackupPaths(paths, rule.Name, token, delegate(int processed)
                {
                    if (progress != null && processed % 50 == 0)
                        progress.Report("正在备份：" + processed + " / " + valid.Count);
                });
            }
            catch (Exception ex)
            {
                backupResult = new BackupBatchResult();
                backupResult.Canceled = token.IsCancellationRequested;
                for (int i = 0; i < paths.Count; i++) backupResult.FailedPaths.Add(paths[i]);
                backupResult.Errors.Add(ex.Message);
            }

            Dictionary<string, string> backupPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < backupResult.Files.Count; i++)
            {
                BackupFileResult backed = backupResult.Files[i];
                if (string.IsNullOrEmpty(backed.OriginalPath)) continue;
                backupPaths[backed.OriginalPath] = backed.BackupPath;
                if (!string.IsNullOrEmpty(backed.SourceFile)) backupPaths[backed.SourceFile] = backed.BackupPath;
            }
            HashSet<string> failed = new HashSet<string>(backupResult.FailedPaths, StringComparer.OrdinalIgnoreCase);
            string backupError = backupResult.Errors.Count > 0 ? backupResult.Errors[0] : "无法备份文件（文件被占用或权限不足）";

            for (int i = 0; i < valid.Count; i++)
            {
                ScannedFile file = valid[i];
                string backupPath;
                if (backupPaths.TryGetValue(file.Path, out backupPath))
                {
                    if (File.Exists(file.Path))
                    {
                        result.Failed++;
                        result.AddFailure("备份后原文件仍存在: " + file.Path);
                        _log.Write("清理", file.Path, file.Size, "失败", "备份后原文件仍存在");
                        continue;
                    }
                    result.Deleted++;
                    result.BytesFreed += file.Size;
                    _log.Write("清理", file.Path, file.Size, "成功",
                        "已备份并移除；备份: " + backupPath + "；规则: " + rule.Name);
                }
                else if (failed.Contains(file.Path))
                {
                    result.Failed++;
                    result.AddFailure(backupError + " : " + file.Path);
                    _log.Write("清理", file.Path, file.Size, "失败", "备份失败，未删除: " + backupError);
                }
                else
                {
                    result.Skipped++;
                    if (backupResult.Canceled) result.Canceled = true;
                    _log.Write("清理", file.Path, file.Size, "跳过",
                        backupResult.Canceled ? "已取消（尚未处理）" : "未生成备份记录");
                }
            }

            if (!result.Canceled)
            {
                result.RemovedDirectories = RemoveEmptyDirectories(targets, token);
            }

            string summary = "备份并清理 " + result.Deleted + " 个文件，跳过 " + result.Skipped +
                             "，失败 " + result.Failed + "，移除空目录 " + result.RemovedDirectories;
            string state = result.Canceled ? "已取消" : (result.Failed > 0 ? "部分失败" : "完成");
            _log.Write("清理规则", item.Rule.Name, result.BytesFreed, state, summary);
            if (progress != null) progress.Report("已完成：" + summary);
            return result;
        }

        private CleanResult DeleteFilesDirectly(CleanupItem item, List<ScannedFile> files, CleanResult result, CancellationToken token, IProgress<string> progress)
        {
            string ruleName = item.Rule.Name;
            if (progress != null) progress.Report("正在直接删除 " + files.Count + " 个文件…");
            for (int i = 0; i < files.Count; i++)
            {
                if (token.IsCancellationRequested)
                {
                    result.Canceled = true;
                    break;
                }
                ScannedFile file = files[i];
                if (progress != null && (i + 1) % 50 == 0)
                    progress.Report("正在删除：" + (i + 1) + " / " + files.Count);
                try
                {
                    if (!File.Exists(file.Path))
                    {
                        result.Skipped++;
                        _log.Write("清理", file.Path, file.Size, "跳过", "文件已不存在");
                        continue;
                    }
                    FileAttributes attributes = File.GetAttributes(file.Path);
                    if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                        File.SetAttributes(file.Path, attributes & ~FileAttributes.ReadOnly);
                    File.Delete(file.Path);
                    if (File.Exists(file.Path))
                        throw new IOException("删除后文件仍然存在");
                    result.Deleted++;
                    result.BytesFreed += file.Size;
                    _log.Write("清理", file.Path, file.Size, "成功", "直接删除；规则: " + ruleName);
                }
                catch (Exception ex)
                {
                    string why = DirectDeleteHelper.IsInUseException(ex) ? DirectDeleteHelper.InUseMessage : ex.Message;
                    result.Failed++;
                    result.AddFailure("直接删除失败（文件被程序占用或没有权限，仅报告未删除，不会结束任何进程）: " + file.Path + " (" + why + ")");
                    _log.Write("清理", file.Path, file.Size, "失败", "直接删除失败: " + why);
                }
            }
            if (!result.Canceled)
            {
                List<CleanupTarget> targets = new List<CleanupTarget>();
                for (int i = 0; i < item.Rule.Targets.Count; i++)
                {
                    string root = PathService.NormalizePath(item.Rule.Targets[i].Root);
                    if (root.Length > 0 && Directory.Exists(root) && !SafetyGuard.IsDangerousRoot(root))
                        targets.Add(item.Rule.Targets[i]);
                }
                result.RemovedDirectories = RemoveEmptyDirectories(targets, token);
            }
            string summary = "直接删除 " + result.Deleted + " 个文件，跳过 " + result.Skipped +
                             "，失败 " + result.Failed + "，移除空目录 " + result.RemovedDirectories;
            string state = result.Canceled ? "已取消" : (result.Failed > 0 ? "部分失败" : "完成");
            _log.Write("清理规则", item.Rule.Name, result.BytesFreed, state, summary);
            if (progress != null) progress.Report("已完成：" + summary);
            return result;
        }

        private static CleanupTarget FindMatchingTarget(List<CleanupTarget> targets, string path)
        {
            CleanupTarget best = null;
            int bestLength = -1;
            for (int i = 0; i < targets.Count; i++)
            {
                string root = PathService.NormalizePath(targets[i].Root);
                if (root.Length == 0) continue;
                if (!PathService.IsSameOrUnder(path, root)) continue;
                if (root.Length > bestLength)
                {
                    best = targets[i];
                    bestLength = root.Length;
                }
            }
            return best;
        }

        private static int RemoveEmptyDirectories(List<CleanupTarget> targets, CancellationToken token)
        {
            int removed = 0;
            for (int ti = 0; ti < targets.Count; ti++)
            {
                if (token.IsCancellationRequested) break;
                string root = PathService.NormalizePath(targets[ti].Root);
                if (root.Length == 0 || !Directory.Exists(root) || SafetyGuard.IsDangerousRoot(root)) continue;
                List<string> directories = new List<string>();
                Stack<string> pending = new Stack<string>();
                pending.Push(root);
                while (pending.Count > 0)
                {
                    if (token.IsCancellationRequested) break;
                    string dir = pending.Pop();
                    string[] children;
                    try { children = Directory.GetDirectories(dir); }
                    catch { continue; }
                    for (int i = 0; i < children.Length; i++)
                    {
                        string child = children[i];
                        if (SafetyGuard.IsReparseOrPlaceholder(child)) continue;
                        directories.Add(child);
                        pending.Push(child);
                    }
                }
                directories.Reverse();
                for (int i = 0; i < directories.Count; i++)
                {
                    if (token.IsCancellationRequested) break;
                    string dir = directories[i];
                    try
                    {
                        if (!Directory.Exists(dir)) continue;
                        if (Directory.GetFileSystemEntries(dir).Length > 0) continue;
                        if (SafetyGuard.IsDangerousRoot(dir)) continue;
                        if (SafetyGuard.IsReparseOrPlaceholder(dir)) continue;
                        Directory.Delete(dir, false);
                        removed++;
                    }
                    catch
                    {
                    }
                }
            }
            return removed;
        }
    }
}

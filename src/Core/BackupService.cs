using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace DiskCleaner.Core
{
    public class BackupFileResult
    {
        public string OriginalPath { get; set; }
        public string SourceFile { get; set; }
        public string BackupPath { get; set; }
        public long Size { get; set; }
        public bool Success { get; set; }
        public string Error { get; set; }
    }

    public class BackupBatchResult
    {
        public BackupBatchResult()
        {
            Files = new List<BackupFileResult>();
            FailedPaths = new List<string>();
            Errors = new List<string>();
            BatchDirectories = new List<string>();
        }

        public List<BackupFileResult> Files { get; private set; }
        public List<string> FailedPaths { get; private set; }
        public List<string> Errors { get; private set; }
        public List<string> BatchDirectories { get; private set; }
        public int Succeeded { get; set; }
        public int Failed { get; set; }
        public long BytesBackedUp { get; set; }
        public bool Canceled { get; set; }
    }

    /// <summary>
    /// 备份目录里的一条可恢复记录（来自某个批次 manifest.tsv）。
    /// </summary>
    public class BackupEntry
    {
        public string Drive { get; set; }
        public string BatchDirectory { get; set; }
        public string BatchName { get; set; }
        public string OriginalPath { get; set; }
        public string BackupRelativePath { get; set; }
        public string BackupPath { get; set; }
        public string SourceRelativePath { get; set; }
        public long Size { get; set; }
        public string Operation { get; set; }
        public DateTime BackedUpAt { get; set; }
    }

    public class BackupRestoreResult
    {
        public BackupRestoreResult()
        {
            Errors = new List<string>();
            RestoredPaths = new List<string>();
        }

        public int Restored { get; set; }
        public int Failed { get; set; }
        public long BytesRestored { get; set; }
        public bool Canceled { get; set; }
        public List<string> Errors { get; private set; }
        public List<string> RestoredPaths { get; private set; }
    }

    /// <summary>
    /// 磁盘清理器自有备份：删除前先搬运到程序目录下的 Backup，按盘符和批次保存，
    /// 并记录原始路径清单，30 天后可自动清理。所有删除流程都必须经过这里。
    /// </summary>
    public class BackupService
    {
        public const int DefaultRetentionDays = 30;
        private readonly LogService _log;
        private readonly object _sync = new object();

        public BackupService(string root, LogService log)
        {
            _log = log;
            Root = NormalizeRoot(root);
        }

        public string Root { get; private set; }

        public static string GetDefaultRoot()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Backup");
        }

        private static string NormalizeRoot(string root)
        {
            if (string.IsNullOrEmpty(root)) return GetDefaultRoot();
            return PathService.NormalizePath(root);
        }

        public bool EnsureRoot(out string error)
        {
            error = null;
            try
            {
                lock (_sync)
                {
                    Directory.CreateDirectory(Root);
                    WriteReadmeIfMissing();
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "无法创建备份目录 " + Root + "：" + ex.Message;
                return false;
            }
        }

        private void WriteReadmeIfMissing()
        {
            try
            {
                string readme = Path.Combine(Root, "备份说明.txt");
                if (File.Exists(readme)) return;
                StringBuilder text = new StringBuilder();
                text.AppendLine("磁盘清理器备份目录使用说明");
                text.AppendLine("==================================");
                text.AppendLine("1.磁盘清理器在删除任何清理项、大文件、重复文件或应用卸载残留之前，会先把它们移动到本目录。");
                text.AppendLine("2. 本目录按盘符建立子文件夹（C、D、E ……），每次操作再建立一个带时间戳的批次文件夹。");
                text.AppendLine("3. 每个批次里的 manifest.tsv 记录了“原始路径”和“备份文件路径”的对应关系，可以用文本编辑器打开。");
                text.AppendLine("4. 找回文件：先关闭正在使用该文件的程序，再把批次目录中的文件复制回它的原始路径（覆盖/合并时请先保留副本）。");
                text.AppendLine("5. 备份默认保留 " + DefaultRetentionDays + " 天。超过保留期的批次会在程序启动或清理时自动删除；也可以在“设置”中立即清理过期备份。");
                text.AppendLine("6. 备份路径可在“设置”中修改。修改时旧目录里的全部备份会迁移到新目录。");
                text.AppendLine("7. 本目录属于程序自己的备份，不使用 Windows 系统回收站；恢复方法见批次内 manifest.tsv。");
                File.WriteAllText(readme, text.ToString(), new UTF8Encoding(true));
            }
            catch
            {
            }
        }

        public BackupBatchResult BackupPaths(IList<string> paths, string operation, CancellationToken token = default(CancellationToken), Action<int> progress = null)
        {
            BackupBatchResult result = new BackupBatchResult();
            if (paths == null || paths.Count == 0) return result;
            string error;
            if (!EnsureRoot(out error))
            {
                result.Failed = paths.Count;
                result.FailedPaths.AddRange(paths);
                result.Errors.Add(error);
                return result;
            }

            Dictionary<string, string> batches = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int processed = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                if (token.IsCancellationRequested)
                {
                    result.Canceled = true;
                    break;
                }
                string requested = paths[i];
                if (string.IsNullOrEmpty(requested)) continue;
                string normalized = PathService.NormalizePath(requested);
                string errorForPath = null;
                bool success = false;
                try
                {
                    if (PathService.IsSameOrUnder(normalized, Root))
                    {
                        errorForPath = "不能备份备份目录自身";
                    }
                    else if (File.Exists(normalized))
                    {
                        success = BackupOneFile(normalized, requested, operation, batches, result, token, out errorForPath);
                    }
                    else if (Directory.Exists(normalized))
                    {
                        success = BackupDirectory(normalized, requested, operation, batches, result, token, out errorForPath);
                    }
                    else
                    {
                        errorForPath = "文件或目录已不存在";
                    }
                }
                catch (Exception ex)
                {
                    errorForPath = ex.Message;
                }
                if (!success)
                {
                    result.Failed++;
                    result.FailedPaths.Add(requested);
                    if (!string.IsNullOrEmpty(errorForPath)) result.Errors.Add(errorForPath + " : " + requested);
                }
                processed++;
                if (progress != null && processed % 20 == 0) progress(processed);
            }
            lock (_sync)
            {
                if (result.Files.Count > 0 || result.BatchDirectories.Count > 0)
                {
                    try
                    {
                        _log.Write("备份", string.Join(";", result.BatchDirectories.ToArray()), result.BytesBackedUp,
                            result.Failed > 0 ? "部分失败" : (result.Canceled ? "已取消" : "完成"),
                            "操作=" + (operation ?? "清理") + "，文件=" + result.Succeeded + "，失败=" + result.Failed);
                    }
                    catch
                    {
                    }
                }
            }
            return result;
        }

        private bool BackupDirectory(string directory, string requested, string operation, Dictionary<string, string> batches,
            BackupBatchResult result, CancellationToken token, out string error)
        {
            error = null;
            bool allOk = true;
            List<string> directories = new List<string>();
            Stack<string> pending = new Stack<string>();
            pending.Push(directory);
            while (pending.Count > 0)
            {
                if (token.IsCancellationRequested)
                {
                    result.Canceled = true;
                    return false;
                }
                string dir = pending.Pop();
                if (SafetyGuard.IsReparseOrPlaceholder(dir))
                {
                    allOk = false;
                    error = "目录包含重解析点/占位符，已跳过";
                    continue;
                }
                directories.Add(dir);
                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch (Exception ex)
                {
                    allOk = false;
                    error = ex.Message;
                    continue;
                }
                for (int i = 0; i < files.Length; i++)
                {
                    if (token.IsCancellationRequested)
                    {
                        result.Canceled = true;
                        return false;
                    }
                    bool ok = BackupOneFile(files[i], files[i], operation, batches, result, token, out error);
                    if (!ok) allOk = false;
                }
                string[] subdirs;
                try { subdirs = Directory.GetDirectories(dir); }
                catch (Exception ex)
                {
                    allOk = false;
                    error = ex.Message;
                    continue;
                }
                for (int i = 0; i < subdirs.Length; i++)
                {
                    if (!SafetyGuard.IsReparseOrPlaceholder(subdirs[i])) pending.Push(subdirs[i]);
                }
            }
            if (allOk)
            {
                directories.Reverse();
                for (int i = 0; i < directories.Count; i++)
                {
                    try
                    {
                        if (Directory.Exists(directories[i]) && Directory.GetFileSystemEntries(directories[i]).Length == 0)
                            Directory.Delete(directories[i], false);
                    }
                    catch
                    {
                    }
                }
            }
            return allOk;
        }

        private bool BackupOneFile(string sourceFile, string requestedOriginal, string operation,
            Dictionary<string, string> batches, BackupBatchResult result, CancellationToken token, out string error)
        {
            error = null;
            FileInfo info = new FileInfo(sourceFile);
            long size = 0;
            try
            {
                if (!info.Exists) { error = "文件已不存在"; return false; }
                size = info.Length;
            }
            catch (Exception ex) { error = ex.Message; return false; }

            string sourceRoot = Path.GetPathRoot(sourceFile);
            if (string.IsNullOrEmpty(sourceRoot) || sourceRoot.Length < 2)
            {
                error = "无法识别盘符";
                return false;
            }
            string drive = sourceRoot.Substring(0, 1).ToUpperInvariant();
            string batchDir;
            if (!batches.TryGetValue(drive, out batchDir))
            {
                lock (_sync)
                {
                    batchDir = CreateBatchDirectory(drive);
                    batches[drive] = batchDir;
                    result.BatchDirectories.Add(batchDir);
                }
            }
            string relative = sourceFile.Substring(sourceRoot.Length).TrimStart('\\');
            string destination = Path.Combine(batchDir, relative);
            try
            {
                string parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                destination = MakeUniquePath(destination);
                MoveFile(sourceFile, destination);
                AppendManifest(batchDir, sourceFile, relative, destination, size, operation);
                BackupFileResult item = new BackupFileResult
                {
                    OriginalPath = requestedOriginal,
                    SourceFile = sourceFile,
                    BackupPath = destination,
                    Size = size,
                    Success = true
                };
                result.Files.Add(item);
                result.Succeeded++;
                result.BytesBackedUp += size;
                return true;
            }
            catch (Exception ex)
            {
                error = DirectDeleteHelper.IsInUseException(ex) ? DirectDeleteHelper.InUseMessage : ex.Message;
                return false;
            }
        }

        private string CreateBatchDirectory(string drive)
        {
            string driveDir = Path.Combine(Root, drive);
            Directory.CreateDirectory(driveDir);
            string name = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string batchDir = Path.Combine(driveDir, name);
            Directory.CreateDirectory(batchDir);
            string manifest = Path.Combine(batchDir, "manifest.tsv");
            File.WriteAllText(manifest, "# OriginalPath\tBackupRelativePath\tSourceFile\tSize\tOperation\tTime" + Environment.NewLine, new UTF8Encoding(true));
            return batchDir;
        }

        private void AppendManifest(string batchDir, string originalPath, string relative, string destination, long size, string operation)
        {
            string manifest = Path.Combine(batchDir, "manifest.tsv");
            string backupRelative = destination.Substring(batchDir.Length).TrimStart('\\');
            string line = Escape(originalPath) + "\t" + Escape(backupRelative) + "\t" + Escape(relative) + "\t" + size + "\t" +
                          Escape(operation ?? "清理") + "\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine;
            File.AppendAllText(manifest, line, new UTF8Encoding(true));
        }

        private static string Escape(string value)
        {
            if (value == null) return string.Empty;
            return value.Replace("\t", "%09").Replace("\r", "%0D").Replace("\n", "%0A");
        }

        private static void MoveFile(string source, string destination)
        {
            string sourceRoot = Path.GetPathRoot(source);
            string destRoot = Path.GetPathRoot(destination);
            if (string.Equals(sourceRoot, destRoot, StringComparison.OrdinalIgnoreCase))
            {
                File.Move(source, destination);
                return;
            }
            File.Copy(source, destination, false);
            try
            {
                File.Delete(source);
            }
            catch
            {
                try { File.Delete(destination); }
                catch { }
                throw;
            }
        }

        private static string MakeUniquePath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path) ?? string.Empty;
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 1; i < 10000; i++)
            {
                string candidate = Path.Combine(dir, name + "_" + i + ext);
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }
            throw new IOException("无法生成唯一的备份文件名: " + path);
        }

        public int PurgeExpired(int retentionDays, out string error)
        {
            error = null;
            if (retentionDays < 1) retentionDays = DefaultRetentionDays;
            int removed = 0;
            try
            {
                lock (_sync)
                {
                    if (!Directory.Exists(Root)) return 0;
                    DateTime cutoff = DateTime.UtcNow.AddDays(-retentionDays);
                    string[] driveDirs;
                    try { driveDirs = Directory.GetDirectories(Root); }
                    catch (Exception ex) { error = ex.Message; return 0; }
                    for (int i = 0; i < driveDirs.Length; i++)
                    {
                        string driveDir = driveDirs[i];
                        if (SafetyGuard.IsReparseOrPlaceholder(driveDir)) continue;
                        string[] batchDirs;
                        try { batchDirs = Directory.GetDirectories(driveDir); }
                        catch { continue; }
                        for (int j = 0; j < batchDirs.Length; j++)
                        {
                            string batch = batchDirs[j];
                            if (SafetyGuard.IsReparseOrPlaceholder(batch)) continue;
                            DateTime createdUtc;
                            try { createdUtc = Directory.GetLastWriteTimeUtc(batch); }
                            catch { continue; }
                            DateTime parsed;
                            string name = Path.GetFileName(batch);
                            if (name.Length >= 15 &&
                                DateTime.TryParseExact(name.Substring(0, 15), "yyyyMMdd-HHmmss", null,
                                    System.Globalization.DateTimeStyles.AssumeLocal, out parsed))
                            {
                                createdUtc = parsed.ToUniversalTime();
                            }
                            if (createdUtc > cutoff) continue;
                            try
                            {
                                Directory.Delete(batch, true);
                                removed++;
                            }
                            catch (Exception ex)
                            {
                                if (error == null) error = "无法清理过期备份 " + batch + "：" + ex.Message;
                            }
                        }
                        try
                        {
                            if (Directory.GetFileSystemEntries(driveDir).Length == 0) Directory.Delete(driveDir, false);
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            return removed;
        }

        /// <summary>
        /// 扫描备份目录里的所有 manifest.tsv，返回仍然存在的备份文件记录。
        /// 不会信任 manifest 中的路径：只返回确实位于本备份目录内的文件。
        /// </summary>
        public List<BackupEntry> ListBackupEntries()
        {
            List<BackupEntry> entries = new List<BackupEntry>();
            try
            {
                lock (_sync)
                {
                    if (!Directory.Exists(Root)) return entries;
                    string[] driveDirs = Directory.GetDirectories(Root);
                    for (int i = 0; i < driveDirs.Length; i++)
                    {
                        string driveDir = driveDirs[i];
                        if (SafetyGuard.IsReparseOrPlaceholder(driveDir)) continue;
                        string[] batchDirs;
                        try { batchDirs = Directory.GetDirectories(driveDir); }
                        catch { continue; }
                        for (int j = 0; j < batchDirs.Length; j++)
                        {
                            string batchDir = batchDirs[j];
                            if (SafetyGuard.IsReparseOrPlaceholder(batchDir)) continue;
                            string manifest = Path.Combine(batchDir, "manifest.tsv");
                            if (!File.Exists(manifest)) continue;
                            string[] lines;
                            try { lines = File.ReadAllLines(manifest, Encoding.UTF8); }
                            catch { continue; }
                            for (int k = 0; k < lines.Length; k++)
                            {
                                string line = lines[k];
                                if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                                string[] parts = line.Split('\t');
                                if (parts.Length < 6) continue;
                                string originalPath = UnescapeManifest(parts[0]);
                                string backupRelative = UnescapeManifest(parts[1]);
                                string sourceRelative = UnescapeManifest(parts[2]);
                                string backupFull;
                                try
                                {
                                    if (string.IsNullOrEmpty(originalPath) || !Path.IsPathRooted(originalPath)) continue;
                                    if (string.IsNullOrEmpty(backupRelative)) continue;
                                    backupFull = Path.GetFullPath(Path.Combine(batchDir, backupRelative));
                                }
                                catch { continue; }
                                if (!PathService.IsSameOrUnder(backupFull, batchDir)) continue;
                                if (!File.Exists(backupFull)) continue;
                                long size = 0;
                                long.TryParse(parts[3], out size);
                                DateTime backedUpAt;
                                if (!DateTime.TryParseExact(parts[5].Trim(), "yyyy-MM-dd HH:mm:ss",
                                        System.Globalization.CultureInfo.InvariantCulture,
                                        System.Globalization.DateTimeStyles.None, out backedUpAt))
                                {
                                    try { backedUpAt = File.GetLastWriteTime(backupFull); }
                                    catch { backedUpAt = DateTime.MinValue; }
                                }
                                if (size <= 0)
                                {
                                    try { size = new FileInfo(backupFull).Length; }
                                    catch { }
                                }
                                BackupEntry entry = new BackupEntry();
                                entry.Drive = Path.GetFileName(driveDir);
                                entry.BatchDirectory = batchDir;
                                entry.BatchName = Path.GetFileName(batchDir);
                                entry.OriginalPath = originalPath;
                                entry.BackupRelativePath = backupRelative;
                                entry.BackupPath = backupFull;
                                entry.SourceRelativePath = sourceRelative;
                                entry.Size = size;
                                entry.Operation = UnescapeManifest(parts[4]);
                                entry.BackedUpAt = backedUpAt;
                                entries.Add(entry);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            entries.Sort(delegate(BackupEntry a, BackupEntry b)
            {
                int compare = b.BackedUpAt.CompareTo(a.BackedUpAt);
                if (compare != 0) return compare;
                compare = string.Compare(b.BatchDirectory, a.BatchDirectory, StringComparison.OrdinalIgnoreCase);
                if (compare != 0) return compare;
                return string.Compare(a.OriginalPath, b.OriginalPath, StringComparison.OrdinalIgnoreCase);
            });
            return entries;
        }

        private static string UnescapeManifest(string value)
        {
            if (value == null) return string.Empty;
            return value.Replace("%09", "\t").Replace("%0D", "\r").Replace("%0A", "\n");
        }

        /// <summary>
        /// 一键恢复：把选中的备份文件复制回原始路径（覆盖同名文件），然后从备份中移除该文件。
        /// 只清理备份批次里因此变空的目录，不影响其他仍有文件的目录；整个批次空了才移除清单和批次目录。
        /// </summary>
        public BackupRestoreResult RestoreBackupEntries(IList<BackupEntry> entries)
        {
            return RestoreBackupEntries(entries, CancellationToken.None, null);
        }

        public BackupRestoreResult RestoreBackupEntries(IList<BackupEntry> entries, CancellationToken token, Action<int> progress)
        {
            BackupRestoreResult result = new BackupRestoreResult();
            if (entries == null || entries.Count == 0) return result;
            lock (_sync)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (token.IsCancellationRequested)
                    {
                        result.Canceled = true;
                        break;
                    }
                    BackupEntry entry = entries[i];
                    string label = entry == null || string.IsNullOrEmpty(entry.OriginalPath) ? "(未知文件)" : entry.OriginalPath;
                    try
                    {
                        if (entry == null) throw new ArgumentNullException("entry");
                        string original = Path.GetFullPath(entry.OriginalPath ?? string.Empty);
                        string batch = Path.GetFullPath(entry.BatchDirectory ?? string.Empty);
                        string backup = Path.GetFullPath(entry.BackupPath ?? string.Empty);
                        if (string.IsNullOrEmpty(entry.OriginalPath) || !Path.IsPathRooted(entry.OriginalPath))
                            throw new InvalidOperationException("原始路径无效。");
                        if (!PathService.IsSameOrUnder(batch, Root) || !PathService.IsSameOrUnder(backup, batch) ||
                            string.Equals(backup, batch, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("备份路径不在备份目录内，已拒绝恢复。");
                        if (!File.Exists(backup))
                            throw new FileNotFoundException("备份文件不存在，可能已被恢复或清理。");
                        if (Directory.Exists(original))
                            throw new IOException("原路径现在是一个文件夹，无法恢复：" + original);
                        string parent = Path.GetDirectoryName(original);
                        if (string.IsNullOrEmpty(parent)) throw new InvalidOperationException("原始路径无效。");
                        if (File.Exists(original))
                        {
                            try { File.SetAttributes(original, FileAttributes.Normal); }
                            catch { }
                        }
                        Directory.CreateDirectory(parent);
                        File.Copy(backup, original, true);
                        try { File.SetLastWriteTime(original, File.GetLastWriteTime(backup)); }
                        catch { }
                        long restoredSize;
                        try { restoredSize = new FileInfo(original).Length; }
                        catch { restoredSize = entry.Size; }
                        try { File.Delete(backup); }
                        catch (Exception ex)
                        {
                            throw new IOException("已复制回原路径，但无法从备份中移除该文件：" + ex.Message, ex);
                        }
                        result.Restored++;
                        result.BytesRestored += restoredSize;
                        result.RestoredPaths.Add(original);
                        CleanupEmptyBackupDirectories(batch);
                        try { _log.Write("恢复备份", original, restoredSize, "完成", "来源批次: " + Path.GetFileName(batch)); }
                        catch { }
                    }
                    catch (Exception ex)
                    {
                        result.Failed++;
                        result.Errors.Add(label + "：" + ex.Message);
                        try { _log.Write("恢复备份", label, 0, "失败", ex.Message); }
                        catch { }
                    }
                    if (progress != null) progress(i + 1);
                }
            }
            return result;
        }

        private void CleanupEmptyBackupDirectories(string batchDirectory)
        {
            try
            {
                string batch = Path.GetFullPath(batchDirectory);
                if (!PathService.IsSameOrUnder(batch, Root) || !Directory.Exists(batch)) return;
                PruneEmptySubdirectories(batch);
                string manifest = Path.Combine(batch, "manifest.tsv");
                string[] items = Directory.GetFileSystemEntries(batch);
                for (int i = 0; i < items.Length; i++)
                {
                    if (!string.Equals(items[i], manifest, StringComparison.OrdinalIgnoreCase)) return;
                }
                if (File.Exists(manifest)) File.Delete(manifest);
                if (Directory.GetFileSystemEntries(batch).Length == 0)
                {
                    Directory.Delete(batch, false);
                    try { _log.Write("清理空备份目录", batch, 0, "完成", "恢复后备份批次已空，自动删除"); }
                    catch { }
                    string driveDir = Path.GetDirectoryName(batch);
                    if (!string.IsNullOrEmpty(driveDir) && PathService.IsSameOrUnder(driveDir, Root) &&
                        Directory.Exists(driveDir) && Directory.GetFileSystemEntries(driveDir).Length == 0)
                    {
                        Directory.Delete(driveDir, false);
                    }
                }
            }
            catch
            {
            }
        }

        private static void PruneEmptySubdirectories(string directory)
        {
            string[] subdirs;
            try { subdirs = Directory.GetDirectories(directory); }
            catch { return; }
            for (int i = 0; i < subdirs.Length; i++)
            {
                string sub = subdirs[i];
                if (SafetyGuard.IsReparseOrPlaceholder(sub)) continue;
                PruneEmptySubdirectories(sub);
                try
                {
                    if (Directory.Exists(sub) && Directory.GetFileSystemEntries(sub).Length == 0)
                        Directory.Delete(sub, false);
                }
                catch
                {
                }
            }
        }

        public static bool ValidateRoot(string value, out string normalized, out string error)
        {
            error = null;
            normalized = PathService.NormalizePath(value);
            if (string.IsNullOrEmpty(normalized))
            {
                error = "备份目录不能为空。";
                return false;
            }
            string pathRoot = Path.GetPathRoot(normalized);
            if (string.Equals(normalized.TrimEnd('\\'), pathRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                error = "备份目录不能是磁盘根目录。";
                return false;
            }
            if (SafetyGuard.IsDangerousRoot(normalized))
            {
                error = "不能把备份目录放在系统受保护目录。";
                return false;
            }
            string[] protectedDirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            };
            for (int i = 0; i < protectedDirs.Length; i++)
            {
                if (string.IsNullOrEmpty(protectedDirs[i])) continue;
                if (PathService.IsSameOrUnder(normalized, protectedDirs[i]))
                {
                    error = "不能把备份目录放在 Windows、Program Files 或 ProgramData 内，请选择独立的文件夹。";
                    return false;
                }
            }
            return true;
        }

        public bool ChangeRoot(string newRoot, out string error, out string normalized)
        {
            error = null;
            normalized = null;
            if (!ValidateRoot(newRoot, out normalized, out error)) return false;
            lock (_sync)
            {
                if (string.Equals(Root.TrimEnd('\\'), normalized.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    normalized = Root;
                    return true;
                }
                if (PathService.IsSameOrUnder(normalized, Root) || PathService.IsSameOrUnder(Root, normalized))
                {
                    error = "新旧备份目录不能互相包含，请选择另一个文件夹。";
                    return false;
                }
                try
                {
                    Directory.CreateDirectory(normalized);
                    string oldRoot = Root;
                    if (Directory.Exists(oldRoot))
                    {
                        string[] entries = Directory.GetFileSystemEntries(oldRoot);
                        for (int i = 0; i < entries.Length; i++)
                        {
                            string entry = entries[i];
                            string target = Path.Combine(normalized, Path.GetFileName(entry));
                            if (Directory.Exists(entry))
                            {
                                MoveDirectoryContents(entry, target);
                                try
                                {
                                    if (Directory.Exists(entry) && Directory.GetFileSystemEntries(entry).Length == 0)
                                        Directory.Delete(entry, false);
                                }
                                catch { }
                            }
                            else if (File.Exists(entry))
                            {
                                target = MakeUniquePath(target);
                                MoveFile(entry, target);
                            }
                        }
                        try
                        {
                            if (Directory.GetFileSystemEntries(oldRoot).Length != 0)
                            {
                                error = "旧备份目录仍有内容未能迁移：" + oldRoot;
                                return false;
                            }
                            Directory.Delete(oldRoot, false);
                        }
                        catch (Exception ex)
                        {
                            error = "旧备份目录未能完全移除：" + ex.Message;
                            return false;
                        }
                    }
                    Root = normalized;
                    WriteReadmeIfMissing();
                    try { _log.Write("更改备份目录", oldRoot, 0, "完成", "新目录: " + normalized); }
                    catch { }
                    return true;
                }
                catch (Exception ex)
                {
                    error = "迁移备份目录失败：" + ex.Message;
                    return false;
                }
            }
        }

        private static void MoveDirectoryContents(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            string[] entries = Directory.GetFileSystemEntries(sourceDir);
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                string target = Path.Combine(targetDir, Path.GetFileName(entry));
                if (Directory.Exists(entry))
                {
                    MoveDirectoryContents(entry, target);
                }
                else if (File.Exists(entry))
                {
                    target = MakeUniquePath(target);
                    MoveFile(entry, target);
                }
            }
            try
            {
                if (Directory.Exists(sourceDir) && Directory.GetFileSystemEntries(sourceDir).Length == 0)
                    Directory.Delete(sourceDir, false);
            }
            catch
            {
            }
        }
    }
}

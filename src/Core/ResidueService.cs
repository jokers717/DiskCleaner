using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DiskCleaner.Core
{
    /// <summary>
    /// 扫描卸载后的高置信度残留。只处理当前用户注册表（HKCU）与
    /// 安装目录、AppData、按应用版本隔离的 ProgramData 目录。
    /// 用户文档、共享组件、许可组件与 Microsoft/Classes/策略注册表一律不碰。
    /// </summary>
    public class ResidueService
    {
        private const int MaxFilesPerRoot = 250000;
        private readonly LogService _log;
        private readonly BackupService _backup;

        private static readonly string[] ProtectedRegistryRoots = new string[]
        {
            "Software\\Microsoft", "Software\\Classes", "Software\\Policies",
            "Software\\Clients", "Software\\RegisteredApplications", "Software\\Windows"
        };

        private sealed class DirCandidate
        {
            public string Path;
            public string Kind;
            public bool AllowProgramData;
        }

        public ResidueService()
        {
            _log = new LogService(new PathService().LogDir);
            _backup = new BackupService(BackupService.GetDefaultRoot(), _log);
        }

        public ResidueService(LogService log)
            : this(log, null)
        {
        }

        public ResidueService(LogService log, BackupService backup)
        {
            _log = log ?? new LogService(new PathService().LogDir);
            _backup = backup ?? new BackupService(BackupService.GetDefaultRoot(), _log);
        }

        public ResidueReport ScanResidues(InstalledApp app)
        {
            return ScanResidues(app, CancellationToken.None);
        }

        public ResidueReport ScanResidues(InstalledApp app, CancellationToken token)
        {
            ResidueReport report = new ResidueReport();
            if (app == null || app.IsStoreApp) return report;

            List<DirCandidate> candidates = BuildDirectoryCandidates(app);
            List<DirCandidate> ordered = OrderCandidates(candidates);
            for (int i = 0; i < ordered.Count; i++)
            {
                if (token.IsCancellationRequested) return report;
                DirCandidate candidate = ordered[i];
                if (!IsAllowedDirectory(candidate, app)) continue;
                long bytes = 0;
                int files = 0;
                MeasureDirectory(candidate.Path, out bytes, out files, token);
                if (token.IsCancellationRequested) return report;
                ResidueItem item = new ResidueItem();
                item.Path = candidate.Path;
                item.Kind = candidate.Kind;
                item.IsDirectory = true;
                item.IsRegistry = false;
                item.Bytes = bytes;
                item.FileCount = files;
                item.Detail = "卸载后遗留的专属文件或目录，清理时可选择直接删除或备份后删除；备份可在设置中查看并找回。";
                report.Items.Add(item);
                report.TotalBytes += bytes;
                report.TotalFiles += files;
            }

            List<string> registryKeys = BuildRegistryCandidates(app);
            for (int i = 0; i < registryKeys.Count; i++)
            {
                string subKey = registryKeys[i];
                if (!IsRegistrySubKeySafe(subKey)) continue;
                if (!RegistryCurrentUserKeyExists(subKey)) continue;
                ResidueItem item = new ResidueItem();
                item.Path = "HKCU\\" + subKey;
                item.Kind = "注册表配置残留";
                item.IsRegistry = true;
                item.IsDirectory = false;
                item.RegistrySubKey = subKey;
                item.Detail = "仅删除当前用户 HKCU 下的应用专属配置键；删除前先用 reg export 备份。";
                report.Items.Add(item);
            }
            return report;
        }

        public CleanResidueResult CleanResidues(InstalledApp app, IList<ResidueItem> selected, Action<string> progress)
        {
            return CleanResidues(app, selected, progress, CancellationToken.None, DeleteStrategy.Backup);
        }

        public CleanResidueResult CleanResidues(InstalledApp app, IList<ResidueItem> selected, Action<string> progress, CancellationToken token)
        {
            return CleanResidues(app, selected, progress, token, DeleteStrategy.Backup);
        }

        public CleanResidueResult CleanResidues(InstalledApp app, IList<ResidueItem> selected, Action<string> progress, DeleteStrategy strategy)
        {
            return CleanResidues(app, selected, progress, CancellationToken.None, strategy);
        }

        public CleanResidueResult CleanResidues(InstalledApp app, IList<ResidueItem> selected, Action<string> progress, CancellationToken token, DeleteStrategy strategy)
        {
            CleanResidueResult result = new CleanResidueResult();
            if (app == null || selected == null || selected.Count == 0)
            {
                result.Messages.Add("未选择任何残留项。");
                return result;
            }

            // 重新扫描并以本次扫描结果为准，避免处理过期或来源不明的路径。
            ResidueReport fresh = ScanResidues(app, token);
            if (token.IsCancellationRequested)
            {
                result.Canceled = true;
                result.Messages.Add("已取消，未清理任何残留。");
                return result;
            }
            Dictionary<string, ResidueItem> freshByKey = new Dictionary<string, ResidueItem>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < fresh.Items.Count; i++)
            {
                ResidueItem item = fresh.Items[i];
                freshByKey[ItemKey(item)] = item;
            }

            List<ResidueItem> fileItems = new List<ResidueItem>();
            List<ResidueItem> registryItems = new List<ResidueItem>();
            for (int i = 0; i < selected.Count; i++)
            {
                ResidueItem picked = selected[i];
                if (picked == null) continue;
                ResidueItem verified;
                if (!freshByKey.TryGetValue(ItemKey(picked), out verified)) continue;
                if (verified.IsRegistry) registryItems.Add(verified);
                else fileItems.Add(verified);
            }

            if (fileItems.Count > 0)
            {
                if (token.IsCancellationRequested)
                {
                    result.Canceled = true;
                    result.Messages.Add("已取消，未清理任何残留。");
                    return result;
                }
                if (strategy == DeleteStrategy.Backup)
                {
                    List<string> paths = new List<string>();
                    for (int i = 0; i < fileItems.Count; i++) paths.Add(fileItems[i].Path);
                    if (progress != null) progress("正在将 " + fileItems.Count + " 项文件残留移入磁盘清理器备份目录…");
                    BackupBatchResult batch = _backup.BackupPaths(paths, "卸载残留", token, null);
                    HashSet<string> failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < batch.FailedPaths.Count; i++) failed.Add(batch.FailedPaths[i]);
                    for (int i = 0; i < fileItems.Count; i++)
                    {
                        ResidueItem item = fileItems[i];
                        bool stillThere = failed.Contains(item.Path) || File.Exists(item.Path) || Directory.Exists(item.Path);
                        if (stillThere)
                        {
                            result.Failed++;
                            string detail = batch.Errors.Count > 0 ? batch.Errors[0] : "未能移入磁盘清理器备份目录（文件可能被占用或需要更高权限）。";
                            result.FailureSummaries.Add(item.Path + "：" + detail);
                            _log.Write("卸载残留清理", item.Path, item.Bytes, "失败", detail);
                        }
                        else
                        {
                            result.BytesRecycled += item.Bytes;
                            result.DeletedFiles += item.FileCount;
                            result.Messages.Add("已移入磁盘清理器备份：" + item.Path + "（" + SizeUtil.Format(item.Bytes) + "）");
                            _log.Write("卸载残留清理", item.Path, item.Bytes, "成功",
                                "已移入磁盘清理器备份目录，可在设置中查看并找回；" + item.FileCount + " 个文件");
                        }
                    }
                    if (batch.Errors.Count > 0 && batch.FailedPaths.Count == 0)
                    {
                        result.FailureSummaries.Add(batch.Errors[0]);
                    }
                }
                else
                {
                    if (progress != null) progress("正在直接删除 " + fileItems.Count + " 项文件残留…");
                    for (int i = 0; i < fileItems.Count; i++)
                    {
                        if (token.IsCancellationRequested)
                        {
                            result.Canceled = true;
                            result.Messages.Add("已取消，剩余残留未处理。");
                            break;
                        }
                        ResidueItem item = fileItems[i];
                        string error;
                        bool ok;
                        if (item.IsDirectory)
                        {
                            ok = DirectDeleteHelper.TryDeleteDirectory(item.Path, true, out error);
                        }
                        else
                        {
                            ok = DirectDeleteHelper.TryDeleteFile(item.Path, out error);
                        }
                        bool stillThere = File.Exists(item.Path) || Directory.Exists(item.Path);
                        if (!ok || stillThere)
                        {
                            result.Failed++;
                            string detail = string.IsNullOrEmpty(error) ? "未能直接删除（文件可能被占用或需要更高权限）。" : error;
                            result.FailureSummaries.Add(item.Path + "：" + detail);
                            _log.Write("卸载残留清理", item.Path, item.Bytes, "失败", detail);
                        }
                        else
                        {
                            result.BytesDeleted += item.Bytes;
                            result.DeletedFiles += item.FileCount;
                            result.Messages.Add("已直接删除残留：" + item.Path + "（" + SizeUtil.Format(item.Bytes) + "）");
                            _log.Write("卸载残留清理", item.Path, item.Bytes, "成功",
                                "已直接删除，未创建备份；" + item.FileCount + " 个文件");
                        }
                    }
                }
            }

            for (int i = 0; i < registryItems.Count; i++)
            {
                if (token.IsCancellationRequested)
                {
                    result.Canceled = true;
                    result.Messages.Add("已取消，剩余残留未处理。");
                    break;
                }
                ResidueItem item = registryItems[i];
                if (progress != null) progress("正在备份并删除注册表残留：" + item.Path);
                string error;
                if (CleanRegistryItem(item, out error))
                {
                    result.DeletedRegistryKeys++;
                    result.Messages.Add("已备份并删除注册表键：" + item.Path);
                    _log.Write("卸载残留清理", item.Path, 0, "成功", "已删除 HKCU 注册表键，reg 备份保存在日志目录 RegistryBackups");
                }
                else
                {
                    result.Failed++;
                    result.FailureSummaries.Add(item.Path + "：" + error);
                    _log.Write("卸载残留清理", item.Path, 0, "失败", error);
                }
            }

            if (result.Failed == 0 && !result.Canceled)
            {
                if (strategy == DeleteStrategy.Backup)
                {
                    result.Messages.Add("残留清理完成：文件移入磁盘清理器备份约 " + SizeUtil.Format(result.BytesRecycled) +
                                        "，删除注册表键 " + result.DeletedRegistryKeys + " 个。");
                }
                else
                {
                    result.Messages.Add("残留清理完成：直接删除文件约 " + SizeUtil.Format(result.BytesDeleted) +
                                        "，删除注册表键 " + result.DeletedRegistryKeys + " 个（注册表删除前仍会备份）。");
                }
            }
            return result;
        }

        private static string ItemKey(ResidueItem item)
        {
            if (item == null) return string.Empty;
            if (item.IsRegistry) return "R:" + (item.RegistrySubKey ?? string.Empty);
            return "F:" + (PathService.NormalizePath(item.Path));
        }

        private List<DirCandidate> BuildDirectoryCandidates(InstalledApp app)
        {
            List<DirCandidate> list = new List<DirCandidate>();
            PathService paths = new PathService();
            string local = paths.LocalAppData;
            string roaming = paths.RoamingAppData;
            string programData = paths.ProgramData;
            string name = (app.Name ?? string.Empty).Trim();
            string publisher = (app.Publisher ?? string.Empty).Trim();
            int year = ExtractYear(name);

            bool isAutoCad = name.IndexOf("autocad", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isSolidWorks = name.IndexOf("solidworks", StringComparison.OrdinalIgnoreCase) >= 0;

            if (isAutoCad && year > 0)
            {
                string folder = "AutoCAD " + year;
                AddCandidate(list, Path.Combine(roaming, "Autodesk", folder), "AutoCAD 用户配置残留", false);
                AddCandidate(list, Path.Combine(local, "Autodesk", folder), "AutoCAD 本地数据残留", false);
                AddCandidate(list, Path.Combine(programData, "Autodesk", folder), "AutoCAD 程序数据残留", true);
            }
            if (isSolidWorks && year > 0)
            {
                string folder = "SOLIDWORKS " + year;
                AddCandidate(list, Path.Combine(roaming, "SOLIDWORKS", folder), "SOLIDWORKS 用户配置残留", false);
                AddCandidate(list, Path.Combine(local, "SOLIDWORKS", folder), "SOLIDWORKS 本地数据残留", false);
                AddCandidate(list, Path.Combine(programData, "SOLIDWORKS", folder), "SOLIDWORKS 程序数据残留", true);
            }

            if (!string.IsNullOrWhiteSpace(app.InstallLocation))
            {
                AddCandidate(list, app.InstallLocation.Trim().Trim('"'), "安装目录残留", false);
            }

            List<string> nameVariants = BuildNameVariants(name);
            List<string> publisherVariants = BuildPublisherVariants(publisher);
            for (int i = 0; i < nameVariants.Count; i++)
            {
                string n = nameVariants[i];
                AddCandidate(list, Path.Combine(local, n), "应用数据残留", false);
                AddCandidate(list, Path.Combine(roaming, n), "应用数据残留", false);
                for (int p = 0; p < publisherVariants.Count; p++)
                {
                    string pub = publisherVariants[p];
                    AddCandidate(list, Path.Combine(local, pub, n), "应用数据残留", false);
                    AddCandidate(list, Path.Combine(roaming, pub, n), "应用数据残留", false);
                    AddCandidate(list, Path.Combine(programData, pub, n), "程序数据残留", true);
                }
            }
            return list;
        }

        private static void AddCandidate(List<DirCandidate> list, string path, string kind, bool allowProgramData)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string normalized = PathService.NormalizePath(path);
            if (normalized.Length == 0) return;
            DirCandidate c = new DirCandidate();
            c.Path = normalized;
            c.Kind = kind;
            c.AllowProgramData = allowProgramData;
            list.Add(c);
        }

        private static List<DirCandidate> OrderCandidates(List<DirCandidate> candidates)
        {
            Dictionary<string, DirCandidate> unique = new Dictionary<string, DirCandidate>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < candidates.Count; i++)
            {
                string key = candidates[i].Path;
                if (!unique.ContainsKey(key)) unique[key] = candidates[i];
            }
            List<DirCandidate> all = new List<DirCandidate>(unique.Values);
            all.Sort(delegate(DirCandidate a, DirCandidate b) { return a.Path.Length.CompareTo(b.Path.Length); });
            List<DirCandidate> ordered = new List<DirCandidate>();
            for (int i = 0; i < all.Count; i++)
            {
                bool nested = false;
                for (int j = 0; j < ordered.Count; j++)
                {
                    if (PathService.IsSameOrUnder(all[i].Path, ordered[j].Path))
                    {
                        nested = true;
                        break;
                    }
                }
                if (!nested) ordered.Add(all[i]);
            }
            return ordered;
        }

        private static bool IsAllowedDirectory(DirCandidate candidate, InstalledApp app)
        {
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.Path)) return false;
            if (!Directory.Exists(candidate.Path)) return false;
            if (SafetyGuard.IsReparseOrPlaceholder(candidate.Path)) return false;

            string normalized = PathService.NormalizePath(candidate.Path);
            string userProfile = PathService.NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (normalized.Length == 0) return false;
            if (userProfile.Length > 0 && string.Equals(normalized, userProfile, StringComparison.OrdinalIgnoreCase)) return false;

            bool dangerous = SafetyGuard.IsDangerousRoot(normalized);
            if (dangerous)
            {
                if (!candidate.AllowProgramData || !IsProgramDataResiduePath(normalized)) return false;
            }
            return true;
        }

        private static bool IsProgramDataResiduePath(string normalized)
        {
            string programData = PathService.NormalizePath(new PathService().ProgramData);
            if (programData.Length == 0) return false;
            if (!PathService.IsSameOrUnder(normalized, programData)) return false;
            string relative = normalized.Substring(programData.Length).TrimStart('\\');
            if (relative.Length == 0) return false;
            string[] segments = relative.Split('\\');
            if (segments.Length < 2) return false;
            // 不允许把 ProgramData 下的通用共享根（如 Autodesk、SOLIDWORKS 本身）整体删除。
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i].Length == 0) return false;
            }
            return true;
        }

        private static List<string> BuildNameVariants(string name)
        {
            List<string> variants = new List<string>();
            if (string.IsNullOrWhiteSpace(name)) return variants;
            AddVariant(variants, name.Trim());
            string cleaned = name.Trim();
            string[] suffixes = new string[] { " (64-bit)", " (x64)", " (32-bit)", " (x86)", " 64-bit", " 32-bit" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (cleaned.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    AddVariant(variants, cleaned.Substring(0, cleaned.Length - suffixes[i].Length).Trim());
                }
            }
            return variants;
        }

        private static List<string> BuildPublisherVariants(string publisher)
        {
            List<string> variants = new List<string>();
            if (string.IsNullOrWhiteSpace(publisher)) return variants;
            string p = publisher.Trim();
            AddVariant(variants, p);
            string[] suffixes = new string[] { " Corporation", " Corp.", " Corp", " Inc.", " Inc", " LLC", " Ltd.", " Ltd", " GmbH", " Co., Ltd.", " Co., Ltd", " Company" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (p.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    string trimmed = p.Substring(0, p.Length - suffixes[i].Length).Trim();
                    AddVariant(variants, trimmed);
                }
            }
            return variants;
        }

        private static void AddVariant(List<string> variants, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            value = value.Trim();
            if (value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return;
            for (int i = 0; i < variants.Count; i++)
            {
                if (string.Equals(variants[i], value, StringComparison.OrdinalIgnoreCase)) return;
            }
            variants.Add(value);
        }

        private List<string> BuildRegistryCandidates(InstalledApp app)
        {
            List<string> keys = new List<string>();
            string name = (app.Name ?? string.Empty).Trim();
            string publisher = (app.Publisher ?? string.Empty).Trim();
            bool isAutoCad = name.IndexOf("autocad", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isSolidWorks = name.IndexOf("solidworks", StringComparison.OrdinalIgnoreCase) >= 0;
            int year = ExtractYear(name);

            if (isAutoCad && year > 0)
            {
                string release = GetAutoCadRelease(year);
                if (!string.IsNullOrEmpty(release))
                {
                    AddRegistryKey(keys, "Software\\Autodesk\\AutoCAD\\" + release);
                }
            }
            if (isSolidWorks && year > 0)
            {
                AddRegistryKey(keys, "Software\\SolidWorks\\SOLIDWORKS " + year);
            }

            List<string> nameVariants = BuildNameVariants(name);
            List<string> publisherVariants = BuildPublisherVariants(publisher);
            for (int i = 0; i < nameVariants.Count; i++)
            {
                string n = nameVariants[i];
                AddRegistryKey(keys, "Software\\" + n);
                for (int p = 0; p < publisherVariants.Count; p++)
                {
                    AddRegistryKey(keys, "Software\\" + publisherVariants[p] + "\\" + n);
                }
            }
            return keys;
        }

        private static void AddRegistryKey(List<string> keys, string subKey)
        {
            if (string.IsNullOrWhiteSpace(subKey)) return;
            for (int i = 0; i < keys.Count; i++)
            {
                if (string.Equals(keys[i], subKey, StringComparison.OrdinalIgnoreCase)) return;
            }
            keys.Add(subKey);
        }

        private static int ExtractYear(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            for (int i = 0; i <= name.Length - 4; i++)
            {
                int value;
                if (int.TryParse(name.Substring(i, 4), out value) && value >= 2010 && value <= 2035)
                {
                    bool leftOk = i == 0 || !char.IsDigit(name[i - 1]);
                    bool rightOk = i + 4 >= name.Length || !char.IsDigit(name[i + 4]);
                    if (leftOk && rightOk) return value;
                }
            }
            return 0;
        }

        private static string GetAutoCadRelease(int year)
        {
            switch (year)
            {
                case 2022: return "R24.1";
                case 2023: return "R24.2";
                case 2024: return "R24.3";
                case 2025: return "R25.0";
                case 2026: return "R25.1";
                default: return null;
            }
        }

        private static bool RegistryCurrentUserKeyExists(string subKey)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKey))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool IsRegistrySubKeySafe(string subKey)
        {
            if (string.IsNullOrWhiteSpace(subKey)) return false;
            if (subKey.IndexOf('"') >= 0 || subKey.IndexOf('\r') >= 0 || subKey.IndexOf('\n') >= 0) return false;
            string[] segments = subKey.Split('\\');
            if (segments.Length < 2) return false;
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i].Length == 0) return false;
            }
            if (!string.Equals(segments[0], "Software", StringComparison.OrdinalIgnoreCase)) return false;
            for (int i = 0; i < ProtectedRegistryRoots.Length; i++)
            {
                if (IsRegistryKeySameOrUnder(subKey, ProtectedRegistryRoots[i])) return false;
            }
            return true;
        }

        private static bool IsRegistryKeySameOrUnder(string subKey, string root)
        {
            if (string.IsNullOrEmpty(subKey) || string.IsNullOrEmpty(root)) return false;
            if (string.Equals(subKey, root, StringComparison.OrdinalIgnoreCase)) return true;
            return subKey.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private bool CleanRegistryItem(ResidueItem item, out string error)
        {
            error = null;
            string subKey = item.RegistrySubKey;
            if (!IsRegistrySubKeySafe(subKey))
            {
                error = "注册表路径受保护，已拒绝删除。";
                return false;
            }
            if (!RegistryCurrentUserKeyExists(subKey))
            {
                return true;
            }

            string backupDir = Path.Combine(_log.DirectoryPath, "RegistryBackups");
            string backupPath;
            try
            {
                if (!Directory.Exists(backupDir)) Directory.CreateDirectory(backupDir);
                backupPath = Path.Combine(backupDir, "HKCU_" + SanitizeFileName(subKey) + "_" +
                                           DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".reg");
            }
            catch (Exception ex)
            {
                error = "创建注册表备份目录失败：" + ex.Message;
                return false;
            }

            if (!ExportRegistry(subKey, backupPath, out error)) return false;
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(subKey);
                return true;
            }
            catch (Exception ex)
            {
                error = "删除注册表键失败：" + ex.Message + "；备份位于 " + backupPath;
                return false;
            }
        }

        private static bool ExportRegistry(string subKey, string backupPath, out string error)
        {
            error = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Path.Combine(Environment.SystemDirectory, "reg.exe");
                psi.Arguments = "export \"HKCU\\" + subKey + "\" \"" + backupPath + "\" /y";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process process = Process.Start(psi))
                {
                    if (process == null)
                    {
                        error = "无法启动 reg.exe 备份注册表。";
                        return false;
                    }
                    string output = process.StandardOutput.ReadToEnd();
                    string err = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(20000))
                    {
                        try { process.Kill(); } catch { }
                        error = "备份注册表超时。";
                        return false;
                    }
                    if (process.ExitCode != 0)
                    {
                        error = "注册表备份失败（reg exit " + process.ExitCode + "）：" + (string.IsNullOrWhiteSpace(err) ? output : err).Trim();
                        return false;
                    }
                }
                if (!File.Exists(backupPath))
                {
                    error = "注册表备份文件未生成，已停止删除。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "注册表备份失败：" + ex.Message;
                return false;
            }
        }

        private static string SanitizeFileName(string value)
        {
            if (string.IsNullOrEmpty(value)) return "key";
            StringBuilder sb = new StringBuilder();
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < value.Length && sb.Length < 80; i++)
            {
                char c = value[i];
                bool bad = c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|';
                for (int j = 0; j < invalid.Length && !bad; j++)
                {
                    if (c == invalid[j]) bad = true;
                }
                sb.Append(bad ? '_' : c);
            }
            return sb.Length == 0 ? "key" : sb.ToString();
        }

        private static void MeasureDirectory(string root, out long bytes, out int files, CancellationToken token)
        {
            bytes = 0;
            files = 0;
            Queue<string> queue = new Queue<string>();
            queue.Enqueue(root);
            int visitedFiles = 0;
            while (queue.Count > 0)
            {
                if (token.IsCancellationRequested) return;
                string dir = queue.Dequeue();
                string[] subDirs = null;
                string[] filePaths = null;
                try { subDirs = Directory.GetDirectories(dir); } catch { subDirs = null; }
                try { filePaths = Directory.GetFiles(dir); } catch { filePaths = null; }
                if (subDirs != null)
                {
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        try
                        {
                            FileAttributes attrs = File.GetAttributes(subDirs[i]);
                            if (SafetyGuard.IsReparseOrPlaceholder(attrs)) continue;
                            queue.Enqueue(subDirs[i]);
                        }
                        catch { }
                    }
                }
                if (filePaths != null)
                {
                    for (int i = 0; i < filePaths.Length; i++)
                    {
                        if (visitedFiles >= MaxFilesPerRoot) return;
                        string file = filePaths[i];
                        if (SafetyGuard.IsBlockedFileName(file)) continue;
                        try
                        {
                            FileInfo info = new FileInfo(file);
                            FileAttributes attrs = info.Attributes;
                            if (SafetyGuard.IsReparseOrPlaceholder(attrs)) continue;
                            bytes += info.Length;
                            files++;
                            visitedFiles++;
                        }
                        catch { }
                    }
                }
            }
        }
    }
}

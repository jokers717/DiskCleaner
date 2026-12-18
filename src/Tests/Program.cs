using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using DiskCleaner.Core;

namespace DiskCleaner.Tests
{
    internal static class Program
    {
        private static int _passed;

        private static int Main()
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-work-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                Console.OutputEncoding = Encoding.UTF8;
                Run("SizeUtil.Format", TestSizeFormat);
                Run("PathService.NormalizePath", TestNormalizePath);
                Run("SafetyGuard 危险路径与文件名", TestSafetyGuard);
                Run("FileSafetyClassifier 文件类型与文件头", delegate { TestFileClassifier(root); });
                Run("FileSystemScanner 通配符与扫描", delegate { TestScanner(root); });
                Run("安全保护：存档、浏览器隐私与云同步目录", delegate { TestAlwaysProtected(root); });
                Run("疑似卸载残留判定", delegate { TestOrphanResidue(root); });
                Run("CleanupItem 文件级选择", TestFileSelection);
                Run("CleanupItem 同目录全选", TestDirectorySelection);
                Run("RuleEngine 规则与系统清理规则", TestRuleEngine);
                Run("AppJunkRuleProvider 应用日志、缓存与旧安装包", delegate { TestAppJunkRules(root); });
            Run("AppJunkRuleProvider 扩展目录与下载残留", delegate { TestAppJunkExtendedRules(root); });
            Run("AppJunkRuleProvider 非系统盘顶层目录", delegate { TestAppJunkTopLevelRules(root); });
            Run("AppData 通用自动发现（不依赖软件名）", delegate { TestAppDataAutoRules(root); });
            Run("机器级 ProgramData 通用发现与 Windows 残留规则", delegate { TestMachineJunkRules(root); });
            Run("更新残留识别与被占用文件只报告", delegate { TestUpdaterResidueAndFileLock(root); });
            Run("WeChatQqRuleProvider 规则", TestWeChatRules);
                Run("UserAssist ROT13/TryParse", TestUserAssist);
                Run("BackupService 备份、过期清理与迁移", delegate { TestBackupService(root); });
                Run("备份与恢复：列出备份并还原，恢复后清理空目录", delegate { TestBackupRestore(root); });
                Run("Cleaner 备份清理与日志", delegate { TestCleaner(root); });
                Run("Cleaner 直接删除与残留直接清理", delegate { TestDirectDelete(root); });
                Run("LargeFileScanner 与 DuplicateScanner", delegate { TestFileScanners(root); });
                Run("ResidueService 文件残留扫描", delegate { TestResidueScan(root); });
                Run("LogService 写入与读取", delegate { TestLog(root); });
                Run("AppUninstallService 卸载命令解析", delegate { TestUninstallCommand(root); });
                Run("UpdateService 更新清单、校验与解压", delegate { TestUpdateService(root); });
                Run("UpdateSources 更新源配置、识别与解析", delegate { TestUpdateSources(root); });
                Run("QuarkClientService 客户端识别与分享链接", delegate { TestQuarkClientService(root); });
                Run("DefragService 参数、解析与建议", TestDefragService);
                Run("ReleaseNotesCatalog 版本记录解析与筛选", delegate { TestReleaseNotes(root); });
                Console.WriteLine("全部通过：" + _passed + " 项");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("测试失败：" + ex.ToString());
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        private static void Run(string name, Action test)
        {
            test();
            _passed++;
            Console.WriteLine("[PASS] " + name);
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void AssertEqual(string expected, string actual, string message)
        {
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception(message + "；期望=" + expected + "；实际=" + actual);
            }
        }

        private static void TestSizeFormat()
        {
            AssertTrue(SizeUtil.Format(0) == "0 B", "0 字节格式错误");
            AssertTrue(SizeUtil.Format(1024) == "1 KB", "1KB 格式错误：" + SizeUtil.Format(1024));
            AssertTrue(SizeUtil.Format(1536) == "1.5 KB", "1.5KB 格式错误：" + SizeUtil.Format(1536));
        }

        private static void TestNormalizePath()
        {
            AssertEqual(@"C:\Test\A", PathService.NormalizePath(" \"C:\\Test\\A\\\" "), "路径规范化错误");
            AssertEqual("C:", PathService.GetDriveLetter(@"C:\Test").ToString().ToUpperInvariant() + ":", "盘符读取错误");
            AssertTrue(PathService.IsSameOrUnder(@"C:\Test\A\file.txt", @"C:\Test\A"), "子路径判断错误");
            AssertTrue(!PathService.IsSameOrUnder(@"C:\Test\AB\file.txt", @"C:\Test\A"), "前缀误判");
        }

        private static void TestSafetyGuard()
        {
            AssertTrue(SafetyGuard.IsDangerousRoot(@"C:\"), "盘根必须被阻止");
            AssertTrue(SafetyGuard.IsDangerousRoot(@"C:\Windows"), "Windows 目录必须被阻止");
            AssertTrue(SafetyGuard.IsDangerousRoot(@"C:\ProgramData"), "ProgramData 根必须被阻止");
            AssertTrue(SafetyGuard.IsDangerousRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "用户目录必须被阻止");
            AssertTrue(SafetyGuard.IsDangerousRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive")), "OneDrive 必须被阻止");
            AssertTrue(SafetyGuard.IsBlockedFileName(@"C:\Windows\pagefile.sys"), "pagefile.sys 必须被阻止");
            AssertTrue(SafetyGuard.IsBlockedFileName(@"C:\Users\20829\NTUSER.DAT"), "NTUSER.DAT 必须被阻止");
            AssertTrue(!SafetyGuard.IsDangerousRoot(Path.Combine(Path.GetTempPath(), "DiskCleanerSafeRootTest")), "普通临时子目录不应被误判");
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            AssertTrue(!SafetyGuard.IsDangerousRoot(Path.Combine(windows, "Temp")), "Windows Temp 应允许作为明确白名单清理根");
            AssertTrue(!SafetyGuard.IsDangerousRoot(Path.Combine(windows, "Logs")), "Windows Logs 应允许作为明确白名单清理根");
            AssertTrue(!SafetyGuard.IsDangerousRoot(Path.Combine(windows, "SoftwareDistribution", "Download")), "Windows 更新缓存应允许作为清理根");
            AssertTrue(!SafetyGuard.IsDangerousRoot(Path.Combine(windows, "Minidump")), "Windows Minidump 应允许作为清理根");
            AssertTrue(SafetyGuard.IsDangerousRoot(Path.Combine(windows, "System32")), "Windows System32 必须被阻止");
            AssertTrue(SafetyGuard.IsDangerousRoot(windows), "Windows 根目录必须被阻止");
        }

        private static void TestFileClassifier(string root)
        {
            string dir = Path.Combine(root, "classifier");
            Directory.CreateDirectory(dir);
            string plain = Path.Combine(dir, "cache.dat");
            File.WriteAllText(plain, "harmless cache");
            string exe = Path.Combine(dir, "setup.exe");
            File.WriteAllText(exe, "MZ fake");
            string archive = Path.Combine(dir, "backup.zip");
            File.WriteAllText(archive, "PK fake");
            string sneaky = Path.Combine(dir, "cache.bin");
            File.WriteAllBytes(sneaky, new byte[] { (byte)'M', (byte)'Z', 1, 2, 3 });
            string textLog = Path.Combine(dir, "old.txt");
            File.WriteAllText(textLog, "old log content");
            string fakeTextLog = Path.Combine(dir, "fake.txt");
            File.WriteAllText(fakeTextLog, "MZ fake executable");
            string excluded = Path.Combine(dir, "keep.tmp");
            File.WriteAllText(excluded, "keep");
            CleanupTarget target = new CleanupTarget();
            target.Root = dir;
            target.ExcludePatterns = new string[] { "keep.*" };
            AssertTrue(FileSafetyClassifier.IsAllowedBySafety(plain, target), "普通缓存数据文件应允许清理");
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(exe, target), "exe 安装包/程序应被拒绝");
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(archive, target), "zip 压缩包应被拒绝");
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(sneaky, target), "MZ 文件头的伪装缓存文件应被拒绝");
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(excluded, target), "排除模式命中的文件应被拒绝");
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(textLog, target), "未开启文本日志白名单时 .txt 应被拒绝");
            target.AllowTextFiles = true;
            AssertTrue(FileSafetyClassifier.IsAllowedBySafety(textLog, target), "开启文本日志白名单后普通 .txt 应允许");
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(fakeTextLog, target), "伪装成 .txt 的可执行文件仍应被拒绝");
            target.AllowPackageFiles = true;
            AssertTrue(FileSafetyClassifier.IsAllowedBySafety(exe, target), "显式允许包文件的规则应可清理安装包");
        }

        private static void TestAlwaysProtected(string root)
        {
            string dir = Path.Combine(root, "protected");
            string cache = Path.Combine(dir, "cache");
            Directory.CreateDirectory(cache);
            Directory.CreateDirectory(Path.Combine(dir, "save"));
            Directory.CreateDirectory(Path.Combine(dir, "savedata"));
            Directory.CreateDirectory(Path.Combine(dir, "OneDrive"));
            Directory.CreateDirectory(Path.Combine(dir, "Saved Games"));
            File.WriteAllText(Path.Combine(dir, "Cookies"), "session=secret");
            File.WriteAllText(Path.Combine(dir, "Login Data"), "password=secret");
            File.WriteAllText(Path.Combine(dir, "History"), "visited");
            File.WriteAllText(Path.Combine(dir, "Web Data"), "autofill");
            File.WriteAllText(Path.Combine(dir, "wallet.dat"), "wallet");
            File.WriteAllText(Path.Combine(dir, "game.sav"), "progress");
            File.WriteAllText(Path.Combine(dir, ".env"), "TOKEN=secret");
            File.WriteAllText(Path.Combine(dir, "key.pem"), "private key");
            File.WriteAllText(Path.Combine(dir, "config.kdbx"), "vault");
            File.WriteAllText(Path.Combine(cache, "normal.tmp"), "cache");
            File.WriteAllText(Path.Combine(cache, "Cookies"), "session");
            File.WriteAllText(Path.Combine(cache, "game.sav"), "progress");
            File.WriteAllText(Path.Combine(dir, "save", "slot.tmp"), "save data");
            File.WriteAllText(Path.Combine(dir, "savedata", "a.tmp"), "save data");
            File.WriteAllText(Path.Combine(dir, "OneDrive", "a.tmp"), "cloud");
            File.WriteAllText(Path.Combine(dir, "Saved Games", "a.tmp"), "save data");

            AssertTrue(FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(cache, "Cookies")), "Cookies 必须永久保护");
            AssertTrue(FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(dir, "Login Data")), "Login Data 必须永久保护");
            AssertTrue(FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(dir, "wallet.dat")), "wallet.dat 必须永久保护");
            AssertTrue(FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(dir, "game.sav")), ".sav 存档必须永久保护");
            AssertTrue(FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(dir, ".env")), ".env 凭据必须永久保护");
            AssertTrue(FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(dir, "key.pem")), ".pem 私钥必须永久保护");
            AssertTrue(FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(dir, "config.kdbx")), "KeePass 数据库必须永久保护");
            AssertTrue(!FileSafetyClassifier.IsAlwaysProtectedFile(Path.Combine(cache, "normal.tmp")), "普通缓存文件不应被当成隐私文件");
            AssertTrue(FileSafetyClassifier.IsProtectedDirectoryName("save") && FileSafetyClassifier.IsProtectedDirectoryName("Saved Games") && FileSafetyClassifier.IsProtectedDirectoryName("存档"), "存档目录名应识别");
            AssertTrue(FileSafetyClassifier.IsProtectedDirectoryName("OneDrive") && FileSafetyClassifier.IsProtectedDirectoryName("Dropbox"), "云同步目录名应识别");

            CleanupTarget target = new CleanupTarget();
            target.Root = dir;
            target.IncludePatterns = new string[] { "*" };
            target.Recursive = true;
            target.MinAgeDays = 0;
            target.AllowTextFiles = true;
            target.AllowPackageFiles = true;
            target.AllowProtectedFiles = true;
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(Path.Combine(cache, "Cookies"), target), "即使 AllowProtectedFiles 也不能放行 Cookies");
            AssertTrue(!FileSafetyClassifier.IsAllowedBySafety(Path.Combine(cache, "game.sav"), target), "即使 AllowProtectedFiles 也不能放行存档文件");
            AssertTrue(FileSafetyClassifier.IsAllowedBySafety(Path.Combine(cache, "normal.tmp"), target), "普通缓存文件应保留");

            ScanSnapshot snapshot = FileSystemScanner.Scan(new List<CleanupTarget> { target }, CancellationToken.None, null);
            List<string> names = new List<string>();
            for (int i = 0; i < snapshot.Files.Count; i++) names.Add(Path.GetFileName(snapshot.Files[i].Path));
            AssertTrue(names.Contains("normal.tmp"), "普通缓存文件应被扫描到");
            AssertTrue(!names.Contains("Cookies") && !names.Contains("game.sav") && !names.Contains("Login Data") && !names.Contains("History"), "隐私与存档文件不应进入扫描结果");
            AssertTrue(!names.Contains("slot.tmp") && !names.Contains("a.tmp"), "存档目录和云同步目录里的文件不应进入扫描结果");
            AssertTrue(names.Count == 1, "受保护目录/文件应全部被跳过，实际扫描到：" + names.Count + " 个：" + string.Join(",", names.ToArray()));
        }

        private static void TestOrphanResidue(string root)
        {
            string dir = Path.Combine(root, "orphan");
            string oldApp = Path.Combine(dir, "OldApp");
            Directory.CreateDirectory(Path.Combine(oldApp, "logs"));
            Directory.CreateDirectory(Path.Combine(oldApp, "cache"));
            File.WriteAllText(Path.Combine(oldApp, "logs", "app.log"), "log");
            File.WriteAllText(Path.Combine(oldApp, "cache", "a.tmp"), "tmp");
            File.WriteAllText(Path.Combine(oldApp, "setup.exe"), "MZ fake");
            File.WriteAllText(Path.Combine(oldApp, "notes.md"), "docs");
            DateTime old = DateTime.UtcNow.AddDays(-200);
            SetTreeOld(oldApp, old);
            AssertTrue(OrphanResidueRuleProvider.LooksLikeOrphanResidue(oldApp, DateTime.UtcNow.AddDays(-180)), "超过 180 天且有缓存/日志文件的旧目录应判为疑似残留");

            string game = Path.Combine(dir, "OldGame");
            Directory.CreateDirectory(Path.Combine(game, "saves"));
            Directory.CreateDirectory(Path.Combine(game, "cache"));
            File.WriteAllText(Path.Combine(game, "saves", "slot.sav"), "save");
            File.WriteAllText(Path.Combine(game, "cache", "a.tmp"), "tmp");
            SetTreeOld(game, old);
            AssertTrue(!OrphanResidueRuleProvider.LooksLikeOrphanResidue(game, DateTime.UtcNow.AddDays(-180)), "含 saves 存档目录的旧目录不应当成残留");

            string cloud = Path.Combine(dir, "OldCloud");
            Directory.CreateDirectory(Path.Combine(cloud, "OneDrive"));
            File.WriteAllText(Path.Combine(cloud, "OneDrive", "a.tmp"), "tmp");
            SetTreeOld(cloud, old);
            AssertTrue(!OrphanResidueRuleProvider.LooksLikeOrphanResidue(cloud, DateTime.UtcNow.AddDays(-180)), "含 OneDrive 目录的不应当成残留");

            string fresh = Path.Combine(dir, "FreshApp");
            Directory.CreateDirectory(Path.Combine(fresh, "cache"));
            File.WriteAllText(Path.Combine(fresh, "cache", "b.tmp"), "new");
            SetTreeDirOld(fresh, old);
            SetTreeDirOld(Path.Combine(fresh, "cache"), old);
            File.SetLastWriteTimeUtc(Path.Combine(fresh, "cache", "b.tmp"), DateTime.UtcNow);
            AssertTrue(!OrphanResidueRuleProvider.LooksLikeOrphanResidue(fresh, DateTime.UtcNow.AddDays(-180)), "近期仍有更新的目录不应当成残留");

            string plain = Path.Combine(dir, "PlainApp");
            Directory.CreateDirectory(Path.Combine(plain, "docs"));
            File.WriteAllText(Path.Combine(plain, "docs", "readme.md"), "docs only");
            SetTreeOld(plain, old);
            AssertTrue(!OrphanResidueRuleProvider.LooksLikeOrphanResidue(plain, DateTime.UtcNow.AddDays(-180)), "没有日志/缓存/旧包文件时不应当成残留");
        }

        private static void SetTreeDirOld(string dir, DateTime oldUtc)
        {
            Directory.SetLastWriteTimeUtc(dir, oldUtc);
        }

        private static void SetTreeOld(string dir, DateTime oldUtc)
        {
            string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++) File.SetLastWriteTimeUtc(files[i], oldUtc);
            string[] dirs = Directory.GetDirectories(dir, "*", SearchOption.AllDirectories);
            for (int i = 0; i < dirs.Length; i++) Directory.SetLastWriteTimeUtc(dirs[i], oldUtc);
            Directory.SetLastWriteTimeUtc(dir, oldUtc);
        }

        private static void TestFileSelection()
        {
            CleanupRule rule = new CleanupRule();
            rule.Id = "selection";
            rule.Name = "选择测试";
            rule.Risk = RiskLevel.Safe;
            rule.Kind = RuleKind.Files;
            rule.DeleteMode = DeleteMode.Permanent;
            ScanSnapshot snapshot = new ScanSnapshot();
            snapshot.Files.Add(new ScannedFile { Path = @"C:\cache\a.tmp", Size = 1 });
            snapshot.Files.Add(new ScannedFile { Path = @"C:\cache\b.tmp", Size = 2 });
            snapshot.Files.Add(new ScannedFile { Path = @"C:\cache\c.tmp", Size = 3 });
            snapshot.Bytes = 6;
            snapshot.FileCount = 3;
            CleanupItem item = new CleanupItem(rule);
            item.ApplyScan(snapshot, SelectionPolicy.None);
            AssertTrue(item.SelectedCount == 0 && item.IsChecked == false, "全部不选策略错误");
            item.SetAllFilesSelected(true);
            AssertTrue(item.SelectedCount == 3 && item.SelectedBytes == 6 && item.IsChecked == true, "全选后统计错误");
            item.Files[0].IsSelected = false;
            AssertTrue(item.IsChecked == null && item.SelectedCount == 2 && item.SelectedBytes == 5, "部分选择应为三态且统计正确");
            item.InvertFilesSelection();
            AssertTrue(item.SelectedCount == 1 && item.Files[0].IsSelected, "文件级反选错误");
            item.ApplyScan(snapshot, SelectionPolicy.All);
            AssertTrue(item.SelectedCount == 3, "全部勾选策略错误");
            rule.RequiresCheckConfirmation = true;
            item.ApplyScan(snapshot, SelectionPolicy.Recommended);
            AssertTrue(item.SelectedCount == 0, "需确认规则在推荐策略下不应默认勾选");
        }

        private static void TestDirectorySelection()
        {
            CleanupRule rule = new CleanupRule();
            rule.Id = "directory_selection";
            rule.Name = "同目录选择测试";
            rule.Risk = RiskLevel.Safe;
            rule.Kind = RuleKind.Files;
            rule.DeleteMode = DeleteMode.Permanent;
            ScanSnapshot snapshot = new ScanSnapshot();
            snapshot.Files.Add(new ScannedFile { Path = @"C:\cache\a.tmp", Size = 1 });
            snapshot.Files.Add(new ScannedFile { Path = @"C:\cache\b.tmp", Size = 2 });
            snapshot.Files.Add(new ScannedFile { Path = @"C:\other\c.tmp", Size = 3 });
            snapshot.Bytes = 6;
            snapshot.FileCount = 3;
            CleanupItem item = new CleanupItem(rule);
            item.ApplyScan(snapshot, SelectionPolicy.None);
            int changed = item.SetDirectorySelection(@"C:\cache\a.tmp", true);
            AssertTrue(changed == 2, "同目录勾选数错误：" + changed);
            AssertTrue(item.Files[0].IsSelected && item.Files[1].IsSelected && !item.Files[2].IsSelected, "同目录勾选范围错误");
            AssertTrue(item.IsChecked == null && item.SelectedCount == 2 && item.SelectedBytes == 3, "同目录勾选三态/统计错误");
            changed = item.SetDirectorySelection(@"C:\other\c.tmp", true);
            AssertTrue(changed == 1 && item.SelectedCount == 3 && item.IsChecked == true, "另一目录全选错误");
            changed = item.SetDirectorySelection(@"C:\cache\a.tmp", false);
            AssertTrue(changed == 2 && item.SelectedCount == 1 && item.Files[2].IsSelected, "同目录取消勾选错误");
        }

        private static void TestScanner(string root)
        {
            AssertTrue(FileSystemScanner.WildcardMatch("abc.tmp", "*.tmp"), "通配符匹配失败");
            AssertTrue(!FileSystemScanner.WildcardMatch("abc.tmp", "*.log"), "通配符误匹配");
            string cache = Path.Combine(root, "cache");
            Directory.CreateDirectory(cache);
            File.WriteAllText(Path.Combine(cache, "a.tmp"), "12345");
            File.WriteAllText(Path.Combine(cache, "b.log"), "1234567");
            CleanupRule rule = new CleanupRule();
            rule.Id = "test";
            rule.Name = "测试规则";
            rule.Risk = RiskLevel.Safe;
            rule.Kind = RuleKind.Files;
            rule.DeleteMode = DeleteMode.Permanent;
            CleanupTarget target = new CleanupTarget();
            target.Root = cache;
            target.IncludePatterns = new string[] { "*.tmp" };
            target.Recursive = true;
            rule.Targets.Add(target);
            ScanSnapshot snap = new RuleScanner().Scan(rule, CancellationToken.None);
            AssertTrue(snap.FileCount == 1 && snap.Bytes == 5, "扫描数量/字节错误");
            CleanupItem item = new CleanupItem(rule);
            item.ApplyScan(snap);
            AssertTrue(item.FileCount == 1 && item.Bytes == 5 && item.CanSelect, "CleanupItem 应用扫描结果错误");
            AssertTrue(item.IsSelected, "安全规则扫描后应默认选中");
            AssertTrue(item.Roots.Count == 1 && PathService.NormalizePath(item.Roots[0].Path).Equals(PathService.NormalizePath(cache), StringComparison.OrdinalIgnoreCase), "根路径记录错误");
        }

        private static void TestRuleEngine()
        {
            RuleEngine engine = new RuleEngine(new PathService());
            List<CleanupRule> rules = engine.BuildRulesForDrive('C');
            AssertTrue(rules != null && rules.Count > 0, "C 盘规则为空");
            bool hasRecycle = false;
            bool hasHibernate = false;
            bool hasRestore = false;
            bool hasWindowsTemp = false;
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].Kind == RuleKind.RecycleBin)
                {
                    hasRecycle = true;
                }
                else if (rules[i].Kind == RuleKind.System)
                {
                    AssertTrue(rules[i].Risk == RiskLevel.Confirm, "系统规则应为需确认：" + rules[i].Id);
                    AssertTrue(rules[i].RequiresCheckConfirmation, "系统规则必须逐项勾选确认：" + rules[i].Id);
                    AssertTrue(!string.IsNullOrEmpty(rules[i].SystemAction), "系统规则缺少 SystemAction：" + rules[i].Id);
                    if (rules[i].SystemAction == SystemCleanupService.HibernateAction) hasHibernate = true;
                    if (rules[i].SystemAction == SystemCleanupService.RestorePointsAction) hasRestore = true;
                }
                else
                {
                    if (rules[i].Id == "windows_temp") hasWindowsTemp = true;
                    for (int t = 0; t < rules[i].Targets.Count; t++)
                    {
                        AssertTrue(PathService.GetDriveLetter(rules[i].Targets[t].Root) == 'C', "发现了非 C 盘目标");
                    }
                }
            }
            AssertTrue(!hasRecycle, "清理页不应再返回系统回收站规则");
            AssertTrue(hasHibernate, "缺少休眠文件规则");
            AssertTrue(hasRestore, "缺少系统还原点规则");
            AssertTrue(hasWindowsTemp, "缺少 Windows 临时文件规则");
            List<CleanupRule> dRules = engine.BuildRulesForDrive('D');
            for (int i = 0; i < dRules.Count; i++)
            {
                AssertTrue(dRules[i].Kind != RuleKind.System, "系统规则不应出现在非 C 盘");
            }
        }

        private static void TestAppJunkRules(string root)
        {
            string testRoot = Path.Combine(root, "app-junk");
            string container = Path.Combine(testRoot, "apps");
            string app = Path.Combine(container, "DemoApp");
            string cache = Path.Combine(app, "Cache");
            string log = Path.Combine(app, "logs");
            string skipWeChat = Path.Combine(container, "WeChat", "cache");
            string installers = Path.Combine(testRoot, "Downloads");
            Directory.CreateDirectory(cache);
            Directory.CreateDirectory(log);
            Directory.CreateDirectory(skipWeChat);
            Directory.CreateDirectory(installers);

            string oldCache = Path.Combine(cache, "old.tmp");
            string newCache = Path.Combine(cache, "new.tmp");
            string cacheFont = Path.Combine(cache, "font.ttf");
            string cacheModel = Path.Combine(cache, "model.model");
            string cacheThumb = Path.Combine(cache, "thumb_photo.jpg");
            string cachePhoto = Path.Combine(cache, "photo.jpg");
            string oldLog = Path.Combine(log, "old.log");
            string oldText = Path.Combine(log, "old.txt");
            string newLog = Path.Combine(log, "new.log");
            string skipped = Path.Combine(skipWeChat, "old.dat");
            string oldInstaller = Path.Combine(installers, "old-setup.exe");
            string newInstaller = Path.Combine(installers, "new-setup.exe");
            File.WriteAllText(oldCache, "cache");
            File.WriteAllText(newCache, "cache");
            File.WriteAllText(cacheFont, "font");
            File.WriteAllText(cacheModel, "model");
            File.WriteAllText(cacheThumb, "thumb photo");
            File.WriteAllText(cachePhoto, "user photo");
            File.WriteAllText(oldLog, "log");
            File.WriteAllText(oldText, "text log");
            File.WriteAllText(newLog, "log");
            File.WriteAllText(skipped, "wechat cache must be skipped");
            File.WriteAllText(oldInstaller, "MZ fake installer");
            File.WriteAllText(newInstaller, "MZ fake installer");
            DateTime old = DateTime.UtcNow.AddDays(-40);
            SetAge(oldCache, old);
            SetAge(cacheFont, old);
            SetAge(cacheModel, old);
            SetAge(cacheThumb, old);
            SetAge(cachePhoto, old);
            SetAge(oldLog, old);
            SetAge(oldText, old);
            SetAge(skipped, old);
            SetAge(oldInstaller, old);

            AppJunkRuleProvider provider = new AppJunkRuleProvider(new PathService());
            List<string> containers = new List<string> { container };
            List<string> downloads = new List<string> { installers };
            List<CleanupRule> rules = provider.BuildRulesForDrive("T", containers, downloads);
            CleanupRule cacheRule = FindRule(rules, "app_caches_T");
            CleanupRule candidateRule = FindRule(rules, "app_caches_other_T");
            CleanupRule logRule = FindRule(rules, "app_logs_T");
            CleanupRule installerRule = FindRule(rules, "old_installers_T");
            AssertTrue(cacheRule != null && candidateRule != null && logRule != null && installerRule != null, "应用垃圾规则缺失");
            AssertTrue(cacheRule.Category == "应用缓存" && cacheRule.Risk == RiskLevel.Safe, "缓存规则分类/风险错误");
            AssertTrue(candidateRule.Risk == RiskLevel.Confirm && candidateRule.DeleteMode == DeleteMode.Recycle, "缓存中的其他文件应为需确认+备份清理");
            AssertTrue(logRule.Category == "应用日志" && logRule.Risk == RiskLevel.Safe, "日志规则分类/风险错误");
            AssertTrue(installerRule.Risk == RiskLevel.Confirm && installerRule.DeleteMode == DeleteMode.Recycle, "旧安装包应为需确认+备份清理");

            RuleScanner scanner = new RuleScanner();
            ScanSnapshot cacheSnap = scanner.Scan(cacheRule, CancellationToken.None);
            AssertTrue(cacheSnap.FileCount == 2 && ContainsPath(cacheSnap.Files, oldCache) && ContainsPath(cacheSnap.Files, cacheThumb),
                "推荐缓存规则应扫描旧缓存文件和缩略图");
            AssertTrue(!ContainsPath(cacheSnap.Files, cacheFont) && !ContainsPath(cacheSnap.Files, cacheModel) && !ContainsPath(cacheSnap.Files, cachePhoto),
                "缓存目录里的字体、模型和用户图片不能直接当缓存清理");
            ScanSnapshot candidateSnap = scanner.Scan(candidateRule, CancellationToken.None);
            AssertTrue(ContainsPath(candidateSnap.Files, cacheFont) && ContainsPath(candidateSnap.Files, cacheModel) && ContainsPath(candidateSnap.Files, cachePhoto),
                "需确认规则应列出缓存目录中的字体、模型和图片供用户自行决定");
            AssertTrue(!ContainsPath(candidateSnap.Files, oldCache) && !ContainsPath(candidateSnap.Files, cacheThumb) && !ContainsPath(candidateSnap.Files, newCache),
                "需确认规则不应重复收录已归入推荐清理的文件或未满 7 天的新文件");
            ScanSnapshot logSnap = scanner.Scan(logRule, CancellationToken.None);
            AssertTrue(logSnap.FileCount == 2 && ContainsPath(logSnap.Files, oldLog) && ContainsPath(logSnap.Files, oldText),
                "日志规则应扫描旧 .log 与旧 .txt，且不扫描新日志");
            ScanSnapshot installerSnap = scanner.Scan(installerRule, CancellationToken.None);
            AssertTrue(installerSnap.FileCount == 1 && ContainsPath(installerSnap.Files, oldInstaller),
                "旧安装包规则只应扫描超过 30 天的安装包");
            AssertTrue(!ContainsPath(cacheSnap.Files, skipped) && !ContainsPath(logSnap.Files, skipped), "微信缓存应留给微信专清模块");
        }

        private static void TestAppJunkExtendedRules(string root)
        {
            string testRoot = Path.Combine(root, "app-junk-ext");
            string container = Path.Combine(testRoot, "apps");
            string app = Path.Combine(container, "Demo");
            string downloads = Path.Combine(testRoot, "Downloads");
            string nestedDownloads = Path.Combine(container, "downloads");
            string appLog = Path.Combine(app, "logs", "old.log");
            string downloadLog = Path.Combine(downloads, "logs", "old.log");
            string nestedLog = Path.Combine(nestedDownloads, "logs", "old.log");
            string rootLog = Path.Combine(testRoot, "logs", "old.log");
            string appCache = Path.Combine(app, "Cache", "old.tmp");
            string cacheFont = Path.Combine(app, "Cache", "old.ttf");
            string downloadCache = Path.Combine(downloads, "cache", "old.cache");
            string steamCache = Path.Combine(testRoot, "SteamLibrary", "steamapps", "shadercache", "old.tmp");
            string tempFile = Path.Combine(testRoot, "Temp", "old.tmp");
            string delivery = Path.Combine(testRoot, "DeliveryOptimization", "Cache", "old.tmp");
            string deliveryContent = Path.Combine(testRoot, "DeliveryOptimization", "Cache", "content.bin");
            string oldExe = Path.Combine(downloads, "old-setup.exe");
            string oldZip = Path.Combine(downloads, "old-archive.zip");
            string oldPart = Path.Combine(downloads, "old-download.part");
            string nestedZip = Path.Combine(nestedDownloads, "old-archive.zip");
            string nestedToolExe = Path.Combine(downloads, "UnpackedTool", "bin", "tool.exe");
            string newZip = Path.Combine(downloads, "new-archive.zip");
            string newExe = Path.Combine(downloads, "new-setup.exe");
            DateTime old = DateTime.UtcNow.AddDays(-40);

            WriteAgedFile(appLog, "app log", old);
            WriteAgedFile(downloadLog, "download log", old);
            WriteAgedFile(nestedLog, "nested log", old);
            WriteAgedFile(rootLog, "root log", old);
            WriteAgedFile(appCache, "app cache", old);
            WriteAgedFile(cacheFont, "font in cache", old);
            WriteAgedFile(downloadCache, "download cache", old);
            WriteAgedFile(steamCache, "shader cache", old);
            WriteAgedFile(tempFile, "temp", old);
            WriteAgedFile(delivery, "delivery cache", old);
            WriteAgedFile(deliveryContent, "delivery content", old);
            WriteAgedFile(oldExe, "MZ fake", old);
            WriteAgedFile(oldZip, "PK fake", old);
            WriteAgedFile(oldPart, "PK fake partial", old);
            WriteAgedFile(nestedZip, "PK fake nested", old);
            WriteAgedFile(nestedToolExe, "MZ unpacked tool", old);
            WriteAgedFile(newZip, "PK new", DateTime.UtcNow);
            WriteAgedFile(newExe, "MZ new", DateTime.UtcNow);

            AppJunkRuleProvider provider = new AppJunkRuleProvider(new PathService());
            List<string> containers = new List<string> { container };
            List<string> dl = new List<string> { downloads, nestedDownloads };
            List<CleanupRule> rules = provider.BuildRulesForDrive("T", containers, dl, testRoot);
            CleanupRule logRule = FindRule(rules, "app_logs_T");
            CleanupRule cacheRule = FindRule(rules, "app_caches_T");
            CleanupRule tempRule = FindRule(rules, "system_temp_T");
            CleanupRule deliveryRule = FindRule(rules, "delivery_optimization_T");
            CleanupRule installerRule = FindRule(rules, "old_installers_T");
            AssertTrue(logRule != null && cacheRule != null && tempRule != null && installerRule != null, "扩展垃圾规则缺失");
            AssertTrue(deliveryRule != null && deliveryRule.Risk == RiskLevel.Safe, "传递优化缓存应为单独的安全规则");

            RuleScanner scanner = new RuleScanner();
            ScanSnapshot logSnap = scanner.Scan(logRule, CancellationToken.None);
            AssertTrue(logSnap.FileCount == 4
                && ContainsPath(logSnap.Files, appLog)
                && ContainsPath(logSnap.Files, downloadLog)
                && ContainsPath(logSnap.Files, nestedLog)
                && ContainsPath(logSnap.Files, rootLog),
                "日志规则应扫描应用、下载目录和磁盘根目录日志且不重复");
            ScanSnapshot cacheSnap = scanner.Scan(cacheRule, CancellationToken.None);
            AssertTrue(cacheSnap.FileCount == 3
                && ContainsPath(cacheSnap.Files, appCache)
                && ContainsPath(cacheSnap.Files, downloadCache)
                && ContainsPath(cacheSnap.Files, steamCache),
                "缓存规则应扫描应用、下载目录和 Steam 着色器缓存");
            AssertTrue(!ContainsPath(cacheSnap.Files, cacheFont), "缓存目录里的字体素材不能当缓存清理");
            CleanupRule candidateRule = FindRule(rules, "app_caches_other_T");
            AssertTrue(candidateRule != null && candidateRule.Risk == RiskLevel.Confirm, "缺少缓存中其他文件的需确认规则");
            ScanSnapshot candidateSnap = scanner.Scan(candidateRule, CancellationToken.None);
            AssertTrue(ContainsPath(candidateSnap.Files, cacheFont), "需确认规则应能列出缓存里的字体供用户查看");
            ScanSnapshot tempSnap = scanner.Scan(tempRule, CancellationToken.None);
            AssertTrue(tempSnap.FileCount == 1
                && ContainsPath(tempSnap.Files, tempFile),
                "临时文件规则只应扫描 Temp；传递优化缓存已独立成安全规则");
            ScanSnapshot deliverySnap = scanner.Scan(deliveryRule, CancellationToken.None);
            AssertTrue(deliverySnap.FileCount == 2
                && ContainsPath(deliverySnap.Files, delivery)
                && ContainsPath(deliverySnap.Files, deliveryContent),
                "传递优化缓存应扫描 content.bin 等全部可重建更新缓存文件");
            ScanSnapshot installerSnap = scanner.Scan(installerRule, CancellationToken.None);
            AssertTrue(installerSnap.FileCount == 4
                && ContainsPath(installerSnap.Files, oldExe)
                && ContainsPath(installerSnap.Files, oldZip)
                && ContainsPath(installerSnap.Files, oldPart)
                && ContainsPath(installerSnap.Files, nestedZip)
                && !ContainsPath(installerSnap.Files, newZip)
                && !ContainsPath(installerSnap.Files, newExe)
                && !ContainsPath(installerSnap.Files, nestedToolExe),
                "下载残留规则只应扫描下载目录顶层的旧安装包/压缩包/未完成下载，不能把解压后的工具程序当旧安装包");
        }

        private static void TestAppJunkTopLevelRules(string root)
        {
            string testRoot = Path.Combine(root, "app-junk-top");
            string topAppLog = Path.Combine(testRoot, "CustomPrograms", "NotesApp", "logs", "old.log");
            string topAppCache = Path.Combine(testRoot, "CustomPrograms", "NotesApp", "Cache", "old.tmp");
            string rootLog = Path.Combine(testRoot, "logs", "old.log");
            string rootCache = Path.Combine(testRoot, "Cache", "old.tmp");
            string weChatLog = Path.Combine(testRoot, "WeChat", "logs", "old.log");
            string weChatCache = Path.Combine(testRoot, "WeChat", "Cache", "old.dat");
            string gameCache = Path.Combine(testRoot, "game", "yysls", "Cache", "old.tmp");
            string gamesLog = Path.Combine(testRoot, "Games", "Demo", "logs", "old.log");
            string programFilesLog = Path.Combine(testRoot, "Program Files", "DemoApp", "logs", "old.log");
            DateTime old = DateTime.UtcNow.AddDays(-40);
            WriteAgedFile(topAppLog, "top app log", old);
            WriteAgedFile(topAppCache, "top app cache", old);
            WriteAgedFile(rootLog, "root log", old);
            WriteAgedFile(rootCache, "root cache", old);
            WriteAgedFile(weChatLog, "wechat log", old);
            WriteAgedFile(weChatCache, "wechat cache", old);
            WriteAgedFile(gameCache, "game engine cache", old);
            WriteAgedFile(gamesLog, "game log", old);
            WriteAgedFile(programFilesLog, "program files log", old);

            AppJunkRuleProvider provider = new AppJunkRuleProvider(new PathService());
            List<CleanupRule> rules = provider.BuildRulesForDrive("T", new List<string>(), new List<string>(), testRoot, true);
            CleanupRule logRule = FindRule(rules, "app_logs_T");
            CleanupRule cacheRule = FindRule(rules, "app_caches_T");
            AssertTrue(logRule != null && cacheRule != null, "非系统盘顶层目录未生成日志/缓存规则");

            RuleScanner scanner = new RuleScanner();
            ScanSnapshot logSnap = scanner.Scan(logRule, CancellationToken.None);
            AssertTrue(ContainsPath(logSnap.Files, topAppLog) && ContainsPath(logSnap.Files, rootLog),
                "应扫描顶层自定义应用日志和磁盘根目录日志");
            AssertTrue(!ContainsPath(logSnap.Files, weChatLog) && !ContainsPath(logSnap.Files, programFilesLog),
                "微信日志和 Program Files 不应由通用规则清理");
            ScanSnapshot cacheSnap = scanner.Scan(cacheRule, CancellationToken.None);
            AssertTrue(ContainsPath(cacheSnap.Files, topAppCache) && ContainsPath(cacheSnap.Files, rootCache),
                "应扫描顶层自定义应用缓存和磁盘根目录缓存");
            AssertTrue(!ContainsPath(cacheSnap.Files, weChatCache), "微信缓存应留给微信专清模块");
            AssertTrue(!ContainsPath(cacheSnap.Files, gameCache) && !ContainsPath(logSnap.Files, gamesLog),
                "game/games 游戏目录不应作为应用容器被通用规则扫描");
        }

        private static void TestAppDataAutoRules(string root)
        {
            string testRoot = Path.Combine(root, "appdata-auto");
            string local = Path.Combine(testRoot, "Local");
            string roaming = Path.Combine(testRoot, "Roaming");
            DateTime old = DateTime.UtcNow.AddDays(-40);
            string profile = Path.Combine(local, "VendorX", "Browser", "User Data", "Default");
            string cacheData = Path.Combine(profile, "Cache", "Cache_Data", "data_3");
            string codeJs = Path.Combine(profile, "Code Cache", "js", "index");
            string gpuData = Path.Combine(profile, "GPUCache", "data_0");
            string swCache = Path.Combine(profile, "Service Worker", "CacheStorage", "abc");
            string swScript = Path.Combine(profile, "Service Worker", "ScriptCache", "abc");
            string localStorage = Path.Combine(profile, "Local Storage", "leveldb", "000003.ldb");
            string cookies = Path.Combine(profile, "Network", "Cookies");
            string dictionary = Path.Combine(profile, "Dictionaries", "en-US.bdic");
            string swDatabase = Path.Combine(profile, "Service Worker", "Database", "000003.log");

            string genericCache = Path.Combine(roaming, "AnyTool", "Cache");
            string oldTmp = Path.Combine(genericCache, "old.tmp");
            string cacheFont = Path.Combine(genericCache, "font.ttf");
            string thumbnail = Path.Combine(genericCache, "thumb_photo.jpg");
            string newTmp = Path.Combine(genericCache, "new.tmp");
            string appLogs = Path.Combine(roaming, "AnyTool", "logs");
            string oldLog = Path.Combine(appLogs, "old.log");
            string oldText = Path.Combine(appLogs, "old.txt");
            string updates = Path.Combine(local, "AnyTool", "updates");
            string patch = Path.Combine(updates, "patch.exe");
            string updateData = Path.Combine(updates, "data.tbox.gz");
            string updaterReadme = Path.Combine(updates, "readme.txt");
            string wechatLog = Path.Combine(roaming, "Tencent", "WeChat", "Cache", "old.log");
            string topTemp = Path.Combine(local, "Temp", "old.tmp");

            WriteAgedFile(cacheData, "cachedata", old);
            WriteAgedFile(codeJs, "console.log(1);", old);
            WriteAgedFile(gpuData, "gpu cache", old);
            WriteAgedFile(swCache, "sw cache", old);
            WriteAgedFile(swScript, "sw script", old);
            WriteAgedFile(localStorage, "ldb", old);
            WriteAgedFile(cookies, "cookies", old);
            WriteAgedFile(dictionary, "BDic", old);
            WriteAgedFile(swDatabase, "log", old);
            WriteAgedFile(oldTmp, "tmp", old);
            WriteAgedFile(cacheFont, "font", old);
            WriteAgedFile(thumbnail, "thumb", old);
            WriteAgedFile(newTmp, "tmp", DateTime.UtcNow);
            WriteAgedFile(oldLog, "log", old);
            WriteAgedFile(oldText, "text", old);
            WriteAgedFile(patch, "MZ patch", old);
            WriteAgedFile(updateData, "gz data", old);
            WriteAgedFile(updaterReadme, "readme", old);
            WriteAgedFile(wechatLog, "wechat cache must be skipped", old);
            WriteAgedFile(topTemp, "top temp must be skipped", old);

            AppDataJunkRuleProvider provider = new AppDataJunkRuleProvider(new PathService());
            List<CleanupRule> rules = provider.BuildRules(new List<string> { local, roaming });
            CleanupRule safeRule = FindRule(rules, "auto_appdata_safe");
            CleanupRule otherRule = FindRule(rules, "auto_appdata_other");
            CleanupRule updaterRule = FindRule(rules, "auto_appdata_updater");
            AssertTrue(safeRule != null && safeRule.Risk == RiskLevel.Safe, "通用发现应生成自动发现安全规则");
            AssertTrue(otherRule != null && otherRule.Risk == RiskLevel.Confirm && otherRule.DeleteMode == DeleteMode.Recycle,
                "通用发现应把缓存中的其他文件列为需确认+备份清理");
            AssertTrue(updaterRule != null && updaterRule.Risk == RiskLevel.Confirm, "通用发现应把更新下载残留列为需确认");

            RuleScanner scanner = new RuleScanner();
            ScanSnapshot safeSnap = scanner.Scan(safeRule, CancellationToken.None);
            AssertTrue(ContainsPath(safeSnap.Files, cacheData) && ContainsPath(safeSnap.Files, codeJs)
                && ContainsPath(safeSnap.Files, gpuData) && ContainsPath(safeSnap.Files, swCache)
                && ContainsPath(safeSnap.Files, swScript),
                "通用发现应按缓存目录结构识别任意软件的 Chromium 缓存（含无后缀文件）");
            AssertTrue(ContainsPath(safeSnap.Files, oldTmp) && ContainsPath(safeSnap.Files, thumbnail)
                && ContainsPath(safeSnap.Files, oldLog) && ContainsPath(safeSnap.Files, oldText),
                "通用发现应识别普通 Cache/Temp/Log 目录中的旧垃圾后缀与日志");
            AssertTrue(!ContainsPath(safeSnap.Files, localStorage) && !ContainsPath(safeSnap.Files, cookies)
                && !ContainsPath(safeSnap.Files, dictionary) && !ContainsPath(safeSnap.Files, swDatabase),
                "通用发现不能把 Local Storage、Network、Cookies、Dictionaries、Service Worker Database 当成垃圾");
            AssertTrue(!ContainsPath(safeSnap.Files, cacheFont) && !ContainsPath(safeSnap.Files, newTmp),
                "安全规则不应收录缓存里的字体或未满 7 天的新文件");
            AssertTrue(!ContainsPath(safeSnap.Files, wechatLog) && !ContainsPath(safeSnap.Files, topTemp),
                "Tencent 目录与顶层 Temp 不应由通用发现重复扫描");

            ScanSnapshot otherSnap = scanner.Scan(otherRule, CancellationToken.None);
            AssertTrue(ContainsPath(otherSnap.Files, cacheFont), "需确认规则应列出缓存目录里的字体供用户查看");
            AssertTrue(!ContainsPath(otherSnap.Files, oldTmp) && !ContainsPath(otherSnap.Files, localStorage)
                && !ContainsPath(otherSnap.Files, cookies) && !ContainsPath(otherSnap.Files, swDatabase)
                && !ContainsPath(otherSnap.Files, dictionary),
                "需确认规则只应包含缓存目录内不分类型的其余文件，不能扩展到持久数据目录");

            ScanSnapshot updaterSnap = scanner.Scan(updaterRule, CancellationToken.None);
            AssertTrue(ContainsPath(updaterSnap.Files, patch) && updaterSnap.FileCount == 1,
                "通用更新残留规则只应收旧安装包，不收更新数据包 *.gz 或 readme.txt");
            AssertTrue(!ContainsPath(updaterSnap.Files, updateData) && !ContainsPath(updaterSnap.Files, updaterReadme),
                "更新数据包 *.tbox.gz 与说明文本不是安装包");
        }

        private static void TestMachineJunkRules(string root)
        {
            string testRoot = Path.Combine(root, "machine-auto");
            string pd = Path.Combine(testRoot, "ProgramData");
            DateTime old = DateTime.UtcNow.AddDays(-40);
            string profile = Path.Combine(pd, "VendorA", "Browser", "User Data", "Default");
            string cacheData = Path.Combine(profile, "Cache", "Cache_Data", "data_3");
            string codeJs = Path.Combine(profile, "Code Cache", "js", "index");
            string gpuData = Path.Combine(profile, "GPUCache", "data_0");
            string localStorage = Path.Combine(profile, "Local Storage", "leveldb", "000003.ldb");
            string genericCache = Path.Combine(pd, "VendorB", "Tool", "Cache");
            string oldTmp = Path.Combine(genericCache, "old.tmp");
            string cacheFont = Path.Combine(genericCache, "font.ttf");
            string newTmp = Path.Combine(genericCache, "new.tmp");
            string appLogs = Path.Combine(pd, "VendorB", "Tool", "logs");
            string oldLog = Path.Combine(appLogs, "old.log");
            string updates = Path.Combine(pd, "VendorC", "Tool", "updates");
            string patch = Path.Combine(updates, "patch.exe");
            string updateData = Path.Combine(updates, "data.tbox.gz");
            string microsoftLog = Path.Combine(pd, "Microsoft", "Windows", "System", "cache", "old.log");
            string packageCache = Path.Combine(pd, "Package Cache", "VendorX", "old.cache");

            WriteAgedFile(cacheData, "cachedata", old);
            WriteAgedFile(codeJs, "console.log(1);", old);
            WriteAgedFile(gpuData, "gpu cache", old);
            WriteAgedFile(localStorage, "ldb", old);
            WriteAgedFile(oldTmp, "tmp", old);
            WriteAgedFile(cacheFont, "font", old);
            WriteAgedFile(newTmp, "tmp", DateTime.UtcNow);
            WriteAgedFile(oldLog, "log", old);
            WriteAgedFile(patch, "MZ patch", old);
            WriteAgedFile(updateData, "gz data", old);
            WriteAgedFile(microsoftLog, "must be skipped", old);
            WriteAgedFile(packageCache, "must be skipped", old);

            MachineJunkRuleProvider provider = new MachineJunkRuleProvider(new PathService());
            List<CleanupRule> rules = provider.BuildRules(new List<string> { pd });
            CleanupRule safeRule = FindRule(rules, "auto_programdata_safe");
            CleanupRule otherRule = FindRule(rules, "auto_programdata_other");
            CleanupRule updaterRule = FindRule(rules, "auto_programdata_updater");
            AssertTrue(safeRule != null && safeRule.Risk == RiskLevel.Safe, "ProgramData 通用发现应生成安全规则");
            AssertTrue(otherRule != null && otherRule.Risk == RiskLevel.Confirm && otherRule.DeleteMode == DeleteMode.Recycle,
                "ProgramData 缓存中的其他文件应需确认并备份");
            AssertTrue(updaterRule != null && updaterRule.Risk == RiskLevel.Confirm, "ProgramData 更新残留应需确认");

            RuleScanner scanner = new RuleScanner();
            ScanSnapshot safeSnap = scanner.Scan(safeRule, CancellationToken.None);
            AssertTrue(ContainsPath(safeSnap.Files, cacheData) && ContainsPath(safeSnap.Files, codeJs)
                && ContainsPath(safeSnap.Files, gpuData) && ContainsPath(safeSnap.Files, oldTmp) && ContainsPath(safeSnap.Files, oldLog),
                "ProgramData 通用规则应按目录结构识别 Chromium 缓存与常见缓存后缀");
            AssertTrue(!ContainsPath(safeSnap.Files, localStorage) && !ContainsPath(safeSnap.Files, cacheFont)
                && !ContainsPath(safeSnap.Files, newTmp) && !ContainsPath(safeSnap.Files, microsoftLog)
                && !ContainsPath(safeSnap.Files, packageCache),
                "ProgramData 安全规则不能收持久数据、字体、新文件或 Microsoft/Package Cache");
            ScanSnapshot otherSnap = scanner.Scan(otherRule, CancellationToken.None);
            AssertTrue(ContainsPath(otherSnap.Files, cacheFont) && !ContainsPath(otherSnap.Files, localStorage),
                "ProgramData 需确认规则应列出缓存里的其他文件，但不扩展到持久数据");
            ScanSnapshot updaterSnap = scanner.Scan(updaterRule, CancellationToken.None);
            AssertTrue(ContainsPath(updaterSnap.Files, patch) && updaterSnap.FileCount == 1 && !ContainsPath(updaterSnap.Files, updateData),
                "ProgramData 更新残留只应收旧安装包，不收更新数据包");

            AssertTrue(SafetyGuard.IsDangerousRoot("C:\\ProgramData"), "ProgramData 根必须始终受保护");
            AssertTrue(SafetyGuard.IsDangerousRoot("C:\\ProgramData\\VendorX"), "ProgramData 厂商顶层目录必须受保护");
            AssertTrue(!SafetyGuard.IsDangerousRoot("C:\\ProgramData\\VendorX\\Tool\\logs"), "ProgramData 下语义日志目录应可作清理根");
            AssertTrue(!SafetyGuard.IsDangerousRoot("C:\\ProgramData\\Microsoft\\Windows\\WER\\ReportArchive"), "机器级 WER 目录应可作清理根");
            AssertTrue(SafetyGuard.IsDangerousRoot("C:\\ProgramData\\VendorX\\Tool\\data"), "ProgramData 下普通数据目录必须受保护");
            AssertTrue(!SafetyGuard.IsDangerousRoot("C:\\Windows\\Prefetch") && !SafetyGuard.IsDangerousRoot("C:\\Windows\\LiveKernelReports"),
                "Windows Prefetch/LiveKernelReports 应可作清理根");
            AssertTrue(!SafetyGuard.IsDangerousRoot("C:\\Windows\\ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization"),
                "传递优化服务缓存应可作清理根");
            AssertTrue(SafetyGuard.IsDangerousRoot("C:\\Windows\\System32"), "Windows System32 必须受保护");

            List<CleanupRule> windowsRules = provider.BuildWindowsRules();
            AssertTrue(windowsRules != null, "Windows 残留规则列表不能为空引用");
            RuleEngine engine = new RuleEngine(new PathService());
            AssertTrue(FindRule(engine.BuildRulesForDrive('C'), "windows_memory_dump") != null, "C 盘应包含内存转储系统规则");
            AssertTrue(FindRule(engine.BuildRulesForDrive('D'), "windows_memory_dump") == null, "Windows 专用规则只应出现在 C 盘");
        }

        private static void TestDefragService()
        {
            AssertEqual("E: /A /V", DefragService.BuildArguments('e', DefragOperation.Analyze), "分析参数错误");
            AssertEqual("E: /O /V", DefragService.BuildArguments('E', DefragOperation.Optimize), "优化参数错误");

            string english = "Volume fragmentation\r\n  Total fragmentation = 12 %\r\n" +
                "Files with fragmented extents: = 1,234\r\nAverage fragments per file: = 1.25\r\n" +
                "Movable files and folders = 10\r\nUnmovable files and folders = 2\r\n";
            DefragAnalysis data = DefragService.ParseAnalysis(english);
            AssertTrue(data.Parsed && data.FragmentationPercent.HasValue
                && Math.Abs(data.FragmentationPercent.Value - 12d) < 0.001
                && data.FragmentedFiles == 1234
                && data.MovableFiles == 10
                && data.UnmovableFiles == 2
                && data.AverageFragmentsPerFile.HasValue
                && Math.Abs(data.AverageFragmentsPerFile.Value - 1.25d) < 0.001,
                "英文分析输出解析错误");

            string chinese = "总碎片空间 = 8.5%\n具有碎片扩展的文件数 = 600\n每个文件的平均碎片数 = 1.5";
            DefragAnalysis chineseData = DefragService.ParseAnalysis(chinese);
            AssertTrue(chineseData.Parsed
                && chineseData.FragmentationPercent == 8.5d
                && chineseData.FragmentedFiles == 600
                && chineseData.AverageFragmentsPerFile == 1.5d, "中文分析输出解析错误");
            AssertTrue(!DefragService.ParseAnalysis(string.Empty).Parsed, "空输出不应解析成功");

            DefragVolumeInfo hdd = new DefragVolumeInfo();
            hdd.MediaType = "HDD";
            AssertTrue(DefragService.GetRecommendation(hdd, data).IndexOf("建议执行优化", StringComparison.Ordinal) >= 0,
                "机械硬盘碎片多时应建议优化");
            DefragAnalysis low = new DefragAnalysis();
            low.Parsed = true;
            low.FragmentationPercent = 2d;
            low.FragmentedFiles = 500;
            AssertTrue(DefragService.GetRecommendation(hdd, low).IndexOf("暂不优化", StringComparison.Ordinal) >= 0,
                "碎片程度低时应提示暂不优化");
            DefragVolumeInfo ssd = new DefragVolumeInfo();
            ssd.MediaType = "SSD";
            AssertTrue(DefragService.GetRecommendation(ssd, data).IndexOf("TRIM", StringComparison.Ordinal) >= 0,
                "SSD 应提示 TRIM");
            DefragVolumeInfo unknown = new DefragVolumeInfo();
            unknown.MediaType = "Unknown";
            AssertTrue(DefragService.GetRecommendation(unknown, null).IndexOf("自动选择", StringComparison.Ordinal) >= 0,
                "未知介质应提示 Windows 自动选择");

            List<DriveInfoModel> drives = new DriveService().GetFixedDrives();
            if (drives.Count > 0)
            {
                DefragVolumeInfo info = new DefragService().GetVolumeInfo(drives[0]);
                AssertTrue(info != null && info.Letter == drives[0].Letter
                    && info.TotalBytes == drives[0].TotalBytes, "卷信息读取错误");
            }
        }

        private static void WriteAgedFile(string path, string content, DateTime utc)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, utc);
        }

        private static CleanupRule FindRule(List<CleanupRule> rules, string id)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].Id == id) return rules[i];
            }
            return null;
        }

        private static bool ContainsPath(List<ScannedFile> files, string path)
        {
            for (int i = 0; i < files.Count; i++)
            {
                if (string.Equals(PathService.NormalizePath(files[i].Path), PathService.NormalizePath(path), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void SetAge(string path, DateTime utc)
        {
            File.SetLastWriteTimeUtc(path, utc);
        }

        private static void TestWeChatRules()
        {
            RuleEngine engine = new RuleEngine(new PathService());
            List<CleanupRule> rules = engine.BuildWeChatRules();
            AssertTrue(rules != null, "微信规则为空引用");
            for (int i = 0; i < rules.Count; i++)
            {
                AssertTrue(rules[i].Category == "微信" || rules[i].Category == "QQ", "微信/QQ 分类错误：" + rules[i].Category);
            }
        }

        private static void TestUserAssist()
        {
            AssertEqual(@"C:\Users\find.exe", UserAssistReader.Rot13(@"P:\Hfref\svaq.rkr"), "ROT13 错误");
            byte[] data = new byte[72];
            Array.Copy(BitConverter.GetBytes(7), 0, data, 4, 4);
            DateTime now = DateTime.UtcNow.AddDays(-3);
            Array.Copy(BitConverter.GetBytes(now.ToFileTimeUtc()), 0, data, 60, 8);
            int count;
            DateTime? last;
            AssertTrue(UserAssistReader.TryParse(data, out count, out last), "TryParse 应返回 true");
            AssertTrue(count == 7, "运行次数错误");
            AssertTrue(last.HasValue && Math.Abs((last.Value - now.ToLocalTime()).TotalMinutes) < 1, "最近使用时间错误");
        }

        private static void TestBackupService(string root)
        {
            string backupRoot = Path.Combine(root, "backup-service");
            string source = Path.Combine(root, "backup-src");
            Directory.CreateDirectory(source);
            string first = Path.Combine(source, "a.txt");
            string second = Path.Combine(source, "b.txt");
            File.WriteAllText(first, "aaa");
            File.WriteAllText(second, "bbbb");
            LogService log = new LogService(Path.Combine(root, "backup-logs"));
            BackupService backup = new BackupService(backupRoot, log);
            BackupBatchResult result = backup.BackupPaths(new string[] { first, second }, "单元测试", CancellationToken.None, null);
            AssertTrue(result.Succeeded == 2 && result.Failed == 0 && result.Errors.Count == 0, "备份失败");
            AssertTrue(!File.Exists(first) && !File.Exists(second), "备份后原文件应被移除");
            AssertTrue(Directory.GetFiles(backupRoot, "a.txt", SearchOption.AllDirectories).Length == 1 &&
                       Directory.GetFiles(backupRoot, "b.txt", SearchOption.AllDirectories).Length == 1, "备份文件数量错误");
            string[] manifests = Directory.GetFiles(backupRoot, "manifest.tsv", SearchOption.AllDirectories);
            AssertTrue(manifests.Length >= 1, "缺少备份清单 manifest.tsv");
            string manifestText = File.ReadAllText(manifests[0]);
            AssertTrue(manifestText.Contains("a.txt") && manifestText.Contains("b.txt"), "备份清单缺少来源路径");

            string oldBatchName = DateTime.Now.AddDays(-31).ToString("yyyyMMdd-HHmmss") + "_old";
            string oldBatch = Path.Combine(backupRoot, "C", oldBatchName);
            Directory.CreateDirectory(oldBatch);
            File.WriteAllText(Path.Combine(oldBatch, "old.txt"), "old");
            string purgeError;
            int removed = backup.PurgeExpired(30, out purgeError);
            AssertTrue(removed >= 1 && !Directory.Exists(oldBatch), "过期备份未清理：" + purgeError);

            string newRoot = Path.Combine(root, "backup-service-moved");
            string normalized;
            string error;
            bool changed = backup.ChangeRoot(newRoot, out error, out normalized);
            AssertTrue(changed && Directory.Exists(newRoot), "备份目录迁移失败：" + error);
            AssertTrue(Directory.GetFiles(newRoot, "a.txt", SearchOption.AllDirectories).Length == 1 &&
                       Directory.GetFiles(newRoot, "b.txt", SearchOption.AllDirectories).Length == 1, "迁移后备份文件数量错误");
            AssertTrue(!Directory.Exists(backupRoot), "旧备份目录未移除");
            string badNormalized;
            string badError;
            AssertTrue(!BackupService.ValidateRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "BackupTest"),
                out badNormalized, out badError), "Windows 目录不应被允许作为备份根");
        }

        private static void TestBackupRestore(string root)
        {
            string backupRoot = Path.Combine(root, "backup-restore");
            string source = Path.Combine(root, "brsrc");
            string cacheDir = Path.Combine(source, "Cache");
            string nested = Path.Combine(cacheDir, "n");
            Directory.CreateDirectory(nested);
            string a = Path.Combine(cacheDir, "a.nvph");
            string b = Path.Combine(cacheDir, "b.nvph");
            string c = Path.Combine(nested, "c.nvph");
            File.WriteAllText(a, "AAAA");
            File.WriteAllText(b, "BBBB");
            File.WriteAllText(c, "CCCC");
            LogService log = new LogService(Path.Combine(root, "backup-restore-logs"));
            BackupService backup = new BackupService(backupRoot, log);
            BackupBatchResult result = backup.BackupPaths(new string[] { a, b, c }, "恢复测试", CancellationToken.None, null);
            AssertTrue(result.Succeeded == 3 && !File.Exists(a), "恢复测试备份失败 succeeded=" + result.Succeeded + " failed=" + result.Failed + " errors=" + string.Join("; ", result.Errors.ToArray()));

            List<BackupEntry> entries = backup.ListBackupEntries();
            AssertTrue(entries.Count == 3, "备份记录数量应为 3，实际 " + entries.Count);
            BackupEntry entryA = null;
            BackupEntry entryB = null;
            BackupEntry entryC = null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].OriginalPath, a, StringComparison.OrdinalIgnoreCase)) entryA = entries[i];
                else if (string.Equals(entries[i].OriginalPath, b, StringComparison.OrdinalIgnoreCase)) entryB = entries[i];
                else if (string.Equals(entries[i].OriginalPath, c, StringComparison.OrdinalIgnoreCase)) entryC = entries[i];
            }
            AssertTrue(entryA != null && entryB != null && entryC != null, "清单没有解析出全部原路径");
            AssertTrue(entryA.BatchDirectory == entryB.BatchDirectory && entryB.BatchDirectory == entryC.BatchDirectory, "同批备份应属于同一个批次目录");
            AssertTrue(entryA.Operation == "恢复测试" && entryA.Size == 4, "备份记录的操作或大小不正确");
            string batchDir = entryA.BatchDirectory;
            string backupA = entryA.BackupPath;
            string backupB = entryB.BackupPath;
            string backupC = entryC.BackupPath;
            string backupCacheDir = Path.Combine(batchDir, cacheDir.Substring(Path.GetPathRoot(cacheDir).Length).TrimStart('\\'));
            string backupNestedDir = Path.Combine(backupCacheDir, "n");
            AssertTrue(Directory.Exists(backupCacheDir) && Directory.Exists(backupNestedDir), "备份目录应保留原目录结构");

            BackupRestoreResult first = backup.RestoreBackupEntries(new List<BackupEntry> { entryA });
            AssertTrue(first.Restored == 1 && first.Failed == 0, "恢复单个文件失败：" + string.Join("; ", first.Errors.ToArray()));
            AssertTrue(File.Exists(a) && File.ReadAllText(a) == "AAAA", "单文件未恢复到原路径");
            AssertTrue(!File.Exists(backupA) && File.Exists(backupB) && File.Exists(backupC), "已恢复文件的备份应删除，其他备份应保留");
            AssertTrue(Directory.Exists(cacheDir) && Directory.Exists(backupCacheDir) && Directory.Exists(backupNestedDir), "备份目录还有其他备份文件时不能删除目录");
            AssertTrue(Directory.Exists(batchDir), "批次还有备份文件时不能删除批次目录");
            AssertTrue(backup.ListBackupEntries().Count == 2, "恢复单个文件后备份列表应剩下 2 条");

            BackupRestoreResult second = backup.RestoreBackupEntries(new List<BackupEntry> { entryB, entryC });
            AssertTrue(second.Restored == 2 && second.Failed == 0, "恢复剩余文件失败：" + string.Join("; ", second.Errors.ToArray()));
            AssertTrue(File.ReadAllText(b) == "BBBB" && File.ReadAllText(c) == "CCCC", "剩余文件恢复内容错误");
            AssertTrue(Directory.Exists(cacheDir) && File.Exists(a) && File.Exists(b) && File.Exists(c), "恢复后的原目录应保留且文件回到原路径");
            AssertTrue(!Directory.Exists(backupNestedDir) && !Directory.Exists(backupCacheDir), "全部恢复后空的备份文件夹应自动删除；仍存在：" + (Directory.Exists(backupCacheDir) ? string.Join(" | ", Directory.GetFileSystemEntries(backupCacheDir)) : "") + "；batch=" + Directory.Exists(batchDir));
            AssertTrue(!Directory.Exists(batchDir), "全部恢复后空批次目录应自动删除");
            AssertTrue(!Directory.Exists(backupRoot + "\\" + Path.GetPathRoot(a).Substring(0, 1).ToUpperInvariant()), "空盘符目录应自动删除");
            AssertTrue(backup.ListBackupEntries().Count == 0, "全部恢复后备份列表应为空");

            File.WriteAllText(a, "NEW");
            BackupBatchResult again = backup.BackupPaths(new string[] { a }, "覆盖恢复测试", CancellationToken.None, null);
            AssertTrue(again.Succeeded == 1 && !File.Exists(a), "再次备份失败");
            File.WriteAllText(a, "OLD");
            List<BackupEntry> againEntries = backup.ListBackupEntries();
            AssertTrue(againEntries.Count == 1, "再次备份后应只有 1 条记录");
            BackupRestoreResult overwrite = backup.RestoreBackupEntries(againEntries);
            AssertTrue(overwrite.Restored == 1 && File.ReadAllText(a) == "NEW", "恢复时应覆盖已存在的同名文件");
            AssertTrue(!Directory.Exists(againEntries[0].BatchDirectory), "覆盖恢复后空批次目录应删除");
        }

        private static void TestCleaner(string root)
        {
            string cache = Path.Combine(root, "clean");
            string nested = Path.Combine(cache, "nested");
            Directory.CreateDirectory(nested);
            File.WriteAllText(Path.Combine(cache, "x.tmp"), "123");
            File.WriteAllText(Path.Combine(nested, "y.tmp"), "456");
            CleanupRule rule = new CleanupRule();
            rule.Id = "test_clean";
            rule.Name = "测试清理";
            rule.Risk = RiskLevel.Safe;
            rule.Kind = RuleKind.Files;
            rule.DeleteMode = DeleteMode.Permanent;
            CleanupTarget target = new CleanupTarget();
            target.Root = cache;
            target.IncludePatterns = new string[] { "*.tmp" };
            target.Recursive = true;
            rule.Targets.Add(target);
            CleanupItem item = new CleanupItem(rule);
            item.ApplyScan(new RuleScanner().Scan(rule, CancellationToken.None));
            AssertTrue(item.IsSelected, "安全项在推荐策略下应默认选中");
            for (int i = 0; i < item.Files.Count; i++)
            {
                if (string.Equals(Path.GetFileName(item.Files[i].Path), "y.tmp", StringComparison.OrdinalIgnoreCase))
                    item.Files[i].IsSelected = false;
            }
            LogService log = new LogService(Path.Combine(root, "clean-logs"));
            BackupService backup = new BackupService(Path.Combine(root, "clean-backup"), log);
            CleanResult result = new Cleaner(log, backup).Clean(item, CancellationToken.None, null);
            AssertTrue(result.Deleted == 1 && result.BytesFreed == 3 && result.Failed == 0, "清理结果错误");
            AssertTrue(!File.Exists(Path.Combine(cache, "x.tmp")), "选中的文件未清理");
            AssertTrue(File.Exists(Path.Combine(nested, "y.tmp")), "未选中的文件被误删");
            AssertTrue(Directory.GetFiles(backup.Root, "x.tmp", SearchOption.AllDirectories).Length == 1, "清理前未生成备份");
            AssertTrue(Directory.GetFiles(backup.Root, "manifest.tsv", SearchOption.AllDirectories).Length >= 1, "缺少备份清单");
            string logText = log.ReadRecentLines(20);
            AssertTrue(logText.Contains("x.tmp") && logText.Contains("备份"), "日志未记录备份清理");
        }

        private static void TestDirectDelete(string root)
        {
            string cache = Path.Combine(root, "direct-clean");
            string nested = Path.Combine(cache, "nested");
            Directory.CreateDirectory(nested);
            string first = Path.Combine(cache, "one.tmp");
            string second = Path.Combine(nested, "two.tmp");
            File.WriteAllText(first, "direct");
            File.WriteAllText(second, "delete");
            File.SetAttributes(first, File.GetAttributes(first) | FileAttributes.ReadOnly);

            CleanupRule rule = new CleanupRule();
            rule.Id = "test_direct_clean";
            rule.Name = "直接删除测试";
            rule.Risk = RiskLevel.Safe;
            rule.Kind = RuleKind.Files;
            rule.DeleteMode = DeleteMode.Permanent;
            CleanupTarget target = new CleanupTarget();
            target.Root = cache;
            target.IncludePatterns = new string[] { "*.tmp" };
            target.Recursive = true;
            rule.Targets.Add(target);
            CleanupItem item = new CleanupItem(rule);
            item.ApplyScan(new RuleScanner().Scan(rule, CancellationToken.None));
            LogService log = new LogService(Path.Combine(root, "direct-clean-logs"));
            BackupService backup = new BackupService(Path.Combine(root, "direct-clean-backup"), log);
            CleanResult result = new Cleaner(log, backup).Clean(item, CancellationToken.None, null, DeleteStrategy.Direct);
            AssertTrue(result.Deleted == 2 && result.BytesFreed == 12 && result.Failed == 0, "直接删除结果错误");
            AssertTrue(!File.Exists(first) && !File.Exists(second), "直接删除后文件仍然存在");
            int backupFiles = Directory.Exists(backup.Root) ? Directory.GetFiles(backup.Root, "*", SearchOption.AllDirectories).Length : 0;
            AssertTrue(backupFiles == 0, "直接删除不应生成备份文件");
            string logText = log.ReadRecentLines(30);
            AssertTrue(logText.Contains("直接删除") && !logText.Contains("已备份"), "直接删除日志错误");

            string blocked = Path.Combine(root, "blocked-file");
            Directory.CreateDirectory(blocked);
            string blockedFile = Path.Combine(blocked, "pagefile.sys");
            File.WriteAllText(blockedFile, "keep");
            string blockedError;
            AssertTrue(!DirectDeleteHelper.TryDeleteFile(blockedFile, out blockedError) && File.Exists(blockedFile), "系统保护文件名不应被直接删除");
            File.Delete(blockedFile);

            string residueDir = Path.Combine(root, "CleanerDirectResidueApp");
            Directory.CreateDirectory(residueDir);
            File.WriteAllText(Path.Combine(residueDir, "residue.dat"), "abc");
            InstalledApp app = new InstalledApp();
            app.Name = "CleanerDirectResidueApp";
            app.Publisher = "";
            app.InstallLocation = residueDir;
            LogService residueLog = new LogService(Path.Combine(root, "direct-residue-logs"));
            BackupService residueBackup = new BackupService(Path.Combine(root, "direct-residue-backup"), residueLog);
            ResidueService residue = new ResidueService(residueLog, residueBackup);
            ResidueReport report = residue.ScanResidues(app);
            ResidueItem residueItem = null;
            for (int i = 0; i < report.Items.Count; i++)
            {
                if (string.Equals(report.Items[i].Path, residueDir, StringComparison.OrdinalIgnoreCase)) residueItem = report.Items[i];
            }
            AssertTrue(residueItem != null, "未发现测试残留目录：" + residueDir);
            CleanResidueResult residueResult = residue.CleanResidues(app, new ResidueItem[] { residueItem }, null, DeleteStrategy.Direct);
            AssertTrue(residueResult.Failed == 0 && residueResult.DeletedFiles == 1 && residueResult.BytesDeleted == 3, "残留直接清理结果错误");
            AssertTrue(!Directory.Exists(residueDir), "残留目录直接删除后仍然存在");
            int residueBackupFiles = Directory.Exists(residueBackup.Root) ? Directory.GetFiles(residueBackup.Root, "*", SearchOption.AllDirectories).Length : 0;
            AssertTrue(residueBackupFiles == 0, "残留直接清理不应生成备份文件");
        }

        private static void TestUpdaterResidueAndFileLock(string root)
        {
            string testRoot = Path.Combine(root, "updater-residue");
            string container = Path.Combine(testRoot, "apps");
            string app = Path.Combine(container, "Demo");
            string inExe = Path.Combine(app, "Old-Updater", "pending", "update.exe");
            string inMsi = Path.Combine(app, "update-cache", "patch.msi");
            string freshExe = Path.Combine(app, "New-Updater", "new.exe");
            string note = Path.Combine(app, "New-Updater", "readme.txt");
            string otherExe = Path.Combine(app, "data", "old.exe");
            DateTime old = DateTime.UtcNow.AddDays(-10);
            WriteAgedFile(inExe, "MZ old", old);
            WriteAgedFile(inMsi, "fake msi", old);
            WriteAgedFile(freshExe, "MZ new", DateTime.UtcNow);
            WriteAgedFile(note, "notes", old);
            WriteAgedFile(otherExe, "MZ other", old);

            AssertTrue(AppJunkRuleProvider.IsUpdaterDirectoryName("Foo-Updater") && AppJunkRuleProvider.IsUpdaterDirectoryName("updater-cache") && AppJunkRuleProvider.IsUpdaterDirectoryName("Updates"), "更新器目录名识别失败");
            AssertTrue(!AppJunkRuleProvider.IsUpdaterDirectoryName("MyData"), "普通目录不应识别为更新器目录");

            List<CleanupRule> rules = new AppJunkRuleProvider(new PathService()).BuildRulesForDrive("T", new List<string> { container }, new List<string>(), testRoot);
            CleanupRule updaterRule = FindRule(rules, "update_residue_T");
            AssertTrue(updaterRule != null && updaterRule.Risk == RiskLevel.Confirm, "缺少更新残留规则或不是需确认级别");
            RuleScanner scanner = new RuleScanner();
            ScanSnapshot snap = scanner.Scan(updaterRule, CancellationToken.None);
            AssertTrue(snap.FileCount == 2 && ContainsPath(snap.Files, inExe) && ContainsPath(snap.Files, inMsi), "更新残留规则应只收更新器目录中的安装包/补丁");
            AssertTrue(!ContainsPath(snap.Files, freshExe) && !ContainsPath(snap.Files, note) && !ContainsPath(snap.Files, otherExe), "更新残留规则不应收新文件、非安装包或非更新器目录文件");
            CleanupItem updaterItem = new CleanupItem(updaterRule);
            updaterItem.ApplyScan(snap);
            AssertTrue(!updaterItem.IsSelected, "更新残留规则默认不应勾选");

            CleanupRule confirmRule = new CleanupRule();
            confirmRule.Id = "confirm_default";
            confirmRule.Name = "需确认默认值测试";
            confirmRule.Risk = RiskLevel.Confirm;
            confirmRule.Kind = RuleKind.Files;
            AssertTrue(!new CleanupItem(confirmRule).IsSelected, "需确认规则默认不应勾选");

            string lockDir = Path.Combine(testRoot, "locked");
            Directory.CreateDirectory(lockDir);
            string lockedFile = Path.Combine(lockDir, "busy.tmp");
            File.WriteAllText(lockedFile, "busy");
            string lockedError = null;
            using (FileStream hold = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                AssertTrue(!DirectDeleteHelper.TryDeleteFile(lockedFile, out lockedError) && File.Exists(lockedFile), "被占用文件不应被删除");
                AssertTrue(lockedError != null && lockedError.Contains("占用"), "被占用文件应给出明确报告：" + lockedError);
                CleanupRule lockRule = new CleanupRule();
                lockRule.Id = "lock_test";
                lockRule.Name = "占用文件测试";
                lockRule.Risk = RiskLevel.Safe;
                lockRule.Kind = RuleKind.Files;
                CleanupTarget lockTarget = new CleanupTarget();
                lockTarget.Root = lockDir;
                lockTarget.IncludePatterns = new string[] { "*.tmp" };
                lockTarget.Recursive = true;
                lockRule.Targets.Add(lockTarget);
                CleanupItem lockItem = new CleanupItem(lockRule);
                lockItem.ApplyScan(scanner.Scan(lockRule, CancellationToken.None));
                LogService lockLog = new LogService(Path.Combine(testRoot, "lock-logs"));
                BackupService lockBackup = new BackupService(Path.Combine(testRoot, "lock-backup"), lockLog);
                CleanResult lockResult = new Cleaner(lockLog, lockBackup).Clean(lockItem, CancellationToken.None, null, DeleteStrategy.Direct);
                AssertTrue(lockResult.Failed == 1 && lockResult.Deleted == 0 && File.Exists(lockedFile), "被占用文件应只报告失败而不删除 failed=" + lockResult.Failed + " deleted=" + lockResult.Deleted + " exists=" + File.Exists(lockedFile) + " fail0=" + (lockResult.FailureSummaries.Count > 0 ? lockResult.FailureSummaries[0] : "none"));
                string failText = lockResult.FailureSummaries.Count > 0 ? lockResult.FailureSummaries[0] : string.Empty;
                AssertTrue(failText.Contains("占用") && failText.Contains("不会结束任何进程"), "占用失败报告应说明不会强杀进程：" + failText);
                AssertTrue(lockLog.ReadRecentLines(20).Contains("占用"), "占用失败应写入本地日志");
            }
            AssertTrue(File.Exists(lockedFile), "占用解除前文件应仍在原处");
            string afterError;
            AssertTrue(DirectDeleteHelper.TryDeleteFile(lockedFile, out afterError) && !File.Exists(lockedFile), "占用解除后文件应可删除");
        }

        private static void TestFileScanners(string root)
        {
            string dir = Path.Combine(root, "files");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "big1.bin"), new string('a', 2048));
            File.WriteAllText(Path.Combine(dir, "big2.bin"), new string('a', 2048));
            File.WriteAllText(Path.Combine(dir, "small.bin"), "tiny");
            LargeFileScanner large = new LargeFileScanner();
            LargeScanResult ls = large.Scan(dir, 1000, 100, CancellationToken.None, null);
            AssertTrue(ls.Files.Count == 2, "大文件数量错误：" + ls.Files.Count);
            AssertTrue(!ls.Files[0].IsImportant && !ls.Files[0].IsSelected, "大文件默认不应标记重要或选中");
            DuplicateScanner dup = new DuplicateScanner();
            DuplicateScanResult ds = dup.Scan(dir, 1000, 100, CancellationToken.None, null);
            AssertTrue(ds.Groups.Count == 1 && ds.Groups[0].Files.Count == 2, "重复文件分组错误");
            AssertTrue(ds.Groups[0].Files[0].IsKeep && !ds.Groups[0].Files[0].IsSelected, "重复文件保留项错误");
            AssertTrue(ds.Groups[0].Files[1].IsSelected, "重复文件默认应选中副本");

            string quickDir = Path.Combine(root, "quickfiles");
            Directory.CreateDirectory(quickDir);
            byte[] pattern = new byte[128 * 1024];
            for (int i = 0; i < pattern.Length; i++) pattern[i] = (byte)(i % 251);
            File.WriteAllBytes(Path.Combine(quickDir, "a1.bin"), pattern);
            File.WriteAllBytes(Path.Combine(quickDir, "a2.bin"), pattern);
            byte[] b1 = (byte[])pattern.Clone();
            byte[] b2 = (byte[])pattern.Clone();
            b1[100000] = 1;
            b2[100000] = 2;
            File.WriteAllBytes(Path.Combine(quickDir, "b1.bin"), b1);
            File.WriteAllBytes(Path.Combine(quickDir, "b2.bin"), b2);
            byte[] c1 = (byte[])pattern.Clone();
            byte[] c2 = (byte[])pattern.Clone();
            c1[100] = 3;
            c2[100] = 4;
            File.WriteAllBytes(Path.Combine(quickDir, "c1.bin"), c1);
            File.WriteAllBytes(Path.Combine(quickDir, "c2.bin"), c2);
            DuplicateScanResult prefixTest = dup.Scan(quickDir, 100000, 100, CancellationToken.None, null);
            AssertTrue(prefixTest.Groups.Count == 1 && prefixTest.Groups[0].Files.Count == 2, "前缀快速筛选后的重复分组错误");
            AssertTrue(prefixTest.Groups[0].Files[0].Name.IndexOf("a", StringComparison.OrdinalIgnoreCase) == 0
                && prefixTest.Groups[0].Files[1].Name.IndexOf("a", StringComparison.OrdinalIgnoreCase) == 0, "前缀快速筛选误判重复文件");
        }

        private static void TestResidueScan(string root)
        {
            string testDir = Path.Combine(root, "DiskCleanerResidueTestApp");
            try
            {
                if (Directory.Exists(testDir)) Directory.Delete(testDir, true);
                Directory.CreateDirectory(testDir);
                File.WriteAllText(Path.Combine(testDir, "residue.dat"), "abc");
                InstalledApp app = new InstalledApp();
                app.Name = "DiskCleanerResidueTestApp";
                app.Publisher = "";
                app.InstallLocation = testDir;
                ResidueService svc = new ResidueService(new LogService(Path.Combine(root, "residue-logs")));
                ResidueReport report = svc.ScanResidues(app);
                bool found = false;
                for (int i = 0; i < report.Items.Count; i++)
                {
                    if (report.Items[i].Path.Equals(testDir, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        AssertTrue(report.Items[i].Bytes == 3 && report.Items[i].FileCount == 1, "残留文件统计错误");
                    }
                }
                AssertTrue(found, "未发现测试残留目录：" + testDir);
            }
            finally
            {
                try { if (Directory.Exists(testDir)) Directory.Delete(testDir, true); } catch { }
            }
        }

        private static void TestLog(string root)
        {
            LogService log = new LogService(Path.Combine(root, "log_test"));
            log.Write("测试", @"C:\a b\c", 123, "成功", "包含\t制表符\n换行");
            string lines = log.ReadRecentLines(5);
            AssertTrue(lines.Contains("测试") && lines.Contains("123"), "日志读回失败");
            AssertTrue(lines.IndexOf('\t') >= 0, "日志格式错误");
        }

        private static void TestUninstallCommand(string root)
        {
            AppUninstallService svc = new AppUninstallService(new LogService(Path.Combine(root, "uninstall-test-logs")));
            string error;

            InstalledApp msi = new InstalledApp();
            msi.Name = "MSI 测试程序";
            msi.UninstallString = "\"C:\\Windows\\System32\\msiexec.exe\" /I{11111111-1111-1111-1111-111111111111}";
            UninstallLaunchInfo info = svc.BuildUninstallCommand(msi, out error);
            AssertTrue(info != null && string.IsNullOrEmpty(error), "MSI 卸载命令解析失败");
            AssertTrue(info.FileName.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase), "MSI 应调用 msiexec.exe");
            AssertTrue(info.Arguments.IndexOf("/X{11111111-1111-1111-1111-111111111111}", StringComparison.OrdinalIgnoreCase) >= 0, "MSI 的 /I 未转换为 /X：" + info.Arguments);

            InstalledApp plain = new InstalledApp();
            plain.Name = "普通测试程序";
            plain.UninstallString = "\"C:\\Program Files\\Test App\\unins000.exe\" /SILENT";
            info = svc.BuildUninstallCommand(plain, out error);
            AssertTrue(info != null && info.FileName == @"C:\Program Files\Test App\unins000.exe", "普通卸载程序路径解析错误");
            AssertTrue(info.UseShellExecute, "普通卸载应使用 ShellExecute");

            InstalledApp msiFile = new InstalledApp();
            msiFile.Name = "MSI 文件测试";
            msiFile.UninstallString = "\"C:\\Temp\\setup test.msi\" /Q";
            info = svc.BuildUninstallCommand(msiFile, out error);
            AssertTrue(info != null && info.Arguments.StartsWith("/x \"C:\\Temp\\setup test.msi\"", StringComparison.OrdinalIgnoreCase), "MSI 文件命令错误：" + (info == null ? error : info.Arguments));

            InstalledApp store = new InstalledApp();
            store.Name = "商店测试程序";
            store.IsStoreApp = true;
            store.StorePackageFullName = "Test.Package_1.0.0.0_x64__abcdef";
            info = svc.BuildUninstallCommand(store, out error);
            AssertTrue(info != null && !info.UseShellExecute && info.Arguments.Contains("Remove-AppxPackage"), "商店应用卸载命令错误");

            InstalledApp missing = new InstalledApp();
            missing.Name = "缺少卸载命令";
            info = svc.BuildUninstallCommand(missing, out error);
            AssertTrue(info == null && !string.IsNullOrEmpty(error), "缺少卸载命令时应返回错误");
        }

        private static void TestUpdateService(string root)
        {
            string work = Path.Combine(root, "update-service");
            string sourceDir = Path.Combine(work, "source");
            string appDir = Path.Combine(work, "app");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(appDir);
            string exeName = "磁盘清理器-v0.3.1.exe";
            File.WriteAllText(Path.Combine(sourceDir, exeName), "fake update payload");
            string zipPath = Path.Combine(work, "update.zip");
            ZipFile.CreateFromDirectory(sourceDir, zipPath);
            string hash = UpdateService.ComputeSha256(zipPath);
            string manifestPath = Path.Combine(work, "update.json");
            string json = "{\"version\":\"v0.3.1\",\"packageUrl\":\"update.zip\",\"sha256\":\"" + hash
                + "\",\"exeName\":\"" + exeName + "\",\"notes\":\"line1\\nline2\"}";
            File.WriteAllText(manifestPath, json, new UTF8Encoding(false));

            UpdatePackageInfo info = UpdateService.CheckForUpdate(manifestPath, new Version(0, 3, 0, 0), appDir);
            AssertTrue(info.IsNewer, "应检测到新版本");
            AssertEqual("0.3.1", info.VersionText, "更新版本格式错误");
            AssertEqual("line1\nline2", info.Notes, "更新说明 JSON 转义解析错误");
            AssertEqual(Path.Combine(work, "update.zip"), info.ResolvedPackageSource, "相对更新包地址解析错误");
            AssertEqual(Path.Combine(appDir, "update.json"), UpdateService.ResolveManifestSource("", appDir), "默认更新清单路径错误");

            UpdatePackageInfo same = UpdateService.CheckForUpdate(manifestPath, new Version(0, 3, 1, 0), appDir);
            AssertTrue(!same.IsNewer, "相同版本不应判定为可更新");

            string staging = UpdateService.PrepareUpdate(info, appDir, null);
            AssertTrue(File.Exists(Path.Combine(staging, "payload", exeName)), "更新包未正确解压");
            string currentExe = Path.Combine(appDir, "磁盘清理器-v0.3.1.exe");
            string oldExe = Path.Combine(appDir, "磁盘清理器-v0.3.0.exe");
            string otherExe = Path.Combine(appDir, "other-tool.exe");
            File.WriteAllText(currentExe, "current");
            File.WriteAllText(oldExe, "old");
            File.WriteAllText(Path.ChangeExtension(oldExe, ".pdb"), "oldpdb");
            File.WriteAllText(otherExe, "other");
            UpdateService.CleanupUpdateResidue(appDir, "磁盘清理器-v0.3.1.exe");
            AssertTrue(!Directory.Exists(Path.Combine(appDir, "UpdateStaging")), "更新后应自动删除整个 UpdateStaging 目录");
            AssertTrue(!File.Exists(oldExe) && !File.Exists(Path.ChangeExtension(oldExe, ".pdb")), "更新后应自动删除旧版本 exe 及同名 pdb");
            AssertTrue(File.Exists(currentExe) && File.Exists(otherExe), "更新清理不应删除当前版本或其他程序文件");

            UpdatePackageInfo badHash = UpdateService.ParseManifest(json.Replace(hash, new string('0', 64)), manifestPath);
            badHash.ResolvedPackageSource = info.ResolvedPackageSource;
            bool rejected = false;
            try { UpdateService.PrepareUpdate(badHash, appDir, null); }
            catch (InvalidDataException) { rejected = true; }
            AssertTrue(rejected, "SHA256 不匹配时应拒绝更新包");

            bool invalidExe = false;
            try { UpdateService.ParseManifest("{\"version\":\"0.3.1\",\"exeName\":\"../evil.exe\"}", manifestPath); }
            catch (InvalidDataException) { invalidExe = true; }
            AssertTrue(invalidExe, "包含路径的 exeName 应被拒绝");
        }

        private static void TestUpdateSources(string root)
        {
            string work = Path.Combine(root, "update-sources");
            Directory.CreateDirectory(work);
            string configJson = "{\"sources\":[{"
                + "\"id\":\"quark-default\",\"name\":\"夸克网盘（默认）\",\"type\":\"quark\","
                + "\"url\":\"https://pan.quark.cn/s/f812c106b17f\",\"assetPattern\":\"*.zip\","
                + "\"enabled\":true,\"isDefault\":true},"
                + "{\"id\":\"github\",\"name\":\"GitHub Releases\",\"type\":\"github_release\","
                + "\"url\":\"https://github.com/example/repo\",\"enabled\":false}]}";
            File.WriteAllText(Path.Combine(work, UpdateSourceCatalog.FileName), configJson, new UTF8Encoding(false));

            string error;
            List<UpdateSourceDefinition> sources = UpdateSourceCatalog.Load(work, out error);
            AssertTrue(error == null && sources.Count == 2, "更新源配置解析失败：" + error);
            AssertEqual("quark_share", sources[0].Type, "夸克更新源类型规范化错误");
            UpdateSourceDefinition defaultSource = UpdateSourceCatalog.FindDefault(sources);
            AssertEqual("quark-default", defaultSource.Id, "默认更新源选择错误");
            UpdateSourceDefinition byUrl = UpdateSourceCatalog.FindByInput(sources, "https://pan.quark.cn/s/f812c106b17f");
            AssertTrue(byUrl != null && byUrl.Id == "quark-default", "更新源 URL 匹配错误");
            AssertTrue(UpdateSourceCatalog.FindByInput(sources, "github") == null, "已停用的更新源不应参与匹配");

            string fallbackError;
            string emptyDir = Path.Combine(work, "empty");
            Directory.CreateDirectory(emptyDir);
            List<UpdateSourceDefinition> fallback = UpdateSourceCatalog.Load(emptyDir, out fallbackError);
            AssertTrue(fallbackError == null && fallback.Count == 2, "缺少配置文件时应回退为内置 GitHub 与夸克双源");
            AssertEqual(UpdateSourceCatalog.DefaultGitHubRepositoryUrl, fallback[0].Url, "内置默认 GitHub 链接错误");
            AssertEqual("github_release", fallback[0].Type, "内置默认更新源类型错误");
            AssertEqual("github-release", fallback[0].Id, "内置默认更新源 id 错误");
            AssertTrue(fallback[0].Enabled && fallback[0].IsDefault, "内置 GitHub 源应默认启用并设为默认");
            AssertEqual("quark-main", fallback[1].Id, "内置备用夸克源 id 错误");
            AssertEqual(QuarkShareClient.DefaultShareUrl, fallback[1].Url, "内置备用夸克源链接错误");
            AssertTrue(fallback[1].Enabled && !fallback[1].IsDefault, "内置夸克源应启用但非默认");
            UpdateSourceDefinition githubByType = UpdateSourceCatalog.FindEnabledByType(fallback, "github");
            AssertTrue(githubByType != null && githubByType.Id == "github-release", "按类型查找启用 GitHub 源错误");
            UpdateSourceDefinition quarkByType = UpdateSourceCatalog.FindEnabledByType(fallback, "quark_share");
            AssertTrue(quarkByType != null && quarkByType.Id == "quark-main", "按类型查找启用夸克源错误");

            UpdateCheckResult githubChoice = new UpdateCheckResult
            {
                Input = fallback[0].Url,
                Source = fallback[0],
                Package = new UpdatePackageInfo
                {
                    Version = new Version(0, 5, 2, 0), VersionText = "0.5.2", IsNewer = true
                }
            };
            UpdateCheckResult higherQuarkChoice = new UpdateCheckResult
            {
                Input = fallback[1].Url,
                Source = fallback[1],
                Package = new UpdatePackageInfo
                {
                    Version = new Version(0, 5, 3, 0), VersionText = "0.5.3", IsNewer = true
                }
            };
            List<UpdateCheckResult> candidates = new List<UpdateCheckResult>();
            candidates.Add(githubChoice);
            candidates.Add(higherQuarkChoice);
            AssertTrue(ReferenceEquals(UpdateCheckSelection.SelectBest(candidates, fallback[0].Url), higherQuarkChoice),
                "双源检查应优先选择版本更高的来源");

            UpdateCheckResult sameVersionQuark = new UpdateCheckResult
            {
                Input = fallback[1].Url,
                Source = fallback[1],
                Package = new UpdatePackageInfo
                {
                    Version = new Version(0, 5, 2, 0), VersionText = "0.5.2", IsNewer = true
                }
            };
            candidates = new List<UpdateCheckResult>();
            candidates.Add(githubChoice);
            candidates.Add(sameVersionQuark);
            AssertTrue(ReferenceEquals(UpdateCheckSelection.SelectBest(candidates, fallback[0].Url), githubChoice),
                "同版本时应优先使用用户选择的 GitHub 默认源");
            AssertTrue(ReferenceEquals(UpdateCheckSelection.SelectBest(candidates, fallback[1].Url), sameVersionQuark),
                "同版本时应优先使用用户选择的夸克默认源");

            AssertEqual("f812c106b17f", QuarkShareClient.ExtractShareId("https://pan.quark.cn/s/f812c106b17f"),
                "夸克分享链接解析错误");
            AssertEqual("quark_share", UpdateSourceResolver.InferSource("https://pan.quark.cn/s/f812c106b17f").Type,
                "夸克链接自动识别错误");
            AssertEqual("github_release", UpdateSourceResolver.InferSource("https://github.com/owner/repo").Type,
                "GitHub 链接自动识别错误");
            AssertEqual("github_release", UpdateSourceResolver.InferSource("owner/repo").Type,
                "GitHub 简写自动识别错误");
            AssertEqual("direct_zip", UpdateSourceResolver.InferSource("https://example.com/磁盘清理器-v0.4.0-win.zip").Type,
                "zip 直链自动识别错误");
            AssertEqual("manifest", UpdateSourceResolver.InferSource("https://example.com/update.json").Type,
                "更新清单自动识别错误");

            Version parsed;
            AssertTrue(UpdateService.TryParseVersionFromFileName("磁盘清理器-v0.4.0-win.zip", out parsed)
                && parsed == new Version(0, 4, 0, 0), "版本文件名解析错误");
            AssertTrue(!UpdateService.TryParseVersionFromFileName("磁盘清理器-win.zip", out parsed),
                "无版本号的文件名不应解析出版本");

            string zipName = "磁盘清理器-v0.4.0-win.zip";
            File.WriteAllText(Path.Combine(work, zipName), "dummy update package");
            UpdateCheckResult direct = UpdateSourceResolver.Check(zipName, new Version(0, 3, 0, 0), work, sources);
            AssertTrue(direct.Package.IsNewer, "直链更新包应被判定为更新版本");
            AssertEqual("direct_zip", direct.Package.SourceType, "直链更新源类型错误");
            AssertEqual(Path.Combine(work, zipName), direct.Package.ResolvedPackageSource, "直链更新包路径解析错误");
            AssertEqual("磁盘清理器-v0.4.0.exe", direct.Package.ExeName, "直链更新包默认 exeName 错误");
            AssertTrue(direct.Package.DownloadAvailable && direct.Package.AllowUnverifiedPackage,
                "直链更新包应允许下载并在缺少哈希时标记为未校验");

            AssertTrue(UpdateSourceResolver.NormalizeVersion(new Version(0, 4)) == new Version(0, 4, 0, 0),
                "版本号规范化错误");

            string manifestPath = Path.Combine(work, "blank-source-update.json");
            string manifestJson = "{\"version\":\"0.4.1\",\"packageUrl\":\"" + zipName
                + "\",\"sha256\":\"" + new string('a', 64) + "\",\"exeName\":\"磁盘清理器-v0.4.1.exe\"}";
            File.WriteAllText(manifestPath, manifestJson, new UTF8Encoding(false));
            List<UpdateSourceDefinition> blankCatalog = new List<UpdateSourceDefinition>();
            blankCatalog.Add(new UpdateSourceDefinition
            {
                Id = "local-manifest",
                Name = "本地清单",
                Type = "manifest",
                Url = manifestPath,
                AssetPattern = "*.zip",
                Enabled = true,
                IsDefault = true
            });
            blankCatalog.Add(new UpdateSourceDefinition
            {
                Id = "disabled-quark",
                Name = "停用夸克",
                Type = "quark_share",
                Url = QuarkShareClient.DefaultShareUrl,
                Enabled = false
            });
            UpdateCheckResult blankResult = UpdateSourceResolver.Check(string.Empty, new Version(0, 4, 0, 0), work, blankCatalog);
            AssertEqual("local-manifest", blankResult.Source.Id, "空白输入应回退到默认启用更新源");
            AssertTrue(blankResult.Package.IsNewer, "空白输入回退默认源后应正确比较版本");
        }

        private static void TestReleaseNotes(string root)
        {
            string work = Path.Combine(root, "release-notes");
            Directory.CreateDirectory(work);
            string error;
            List<ReleaseNoteEntry> missing = ReleaseNotesCatalog.Load(work, out error);
            AssertTrue(missing.Count == 0 && !string.IsNullOrEmpty(error), "缺少版本记录文件时应返回空列表和错误");

            string json = "{\"versions\":["
                + "{\"version\":\"v0.5.2\",\"title\":\"删除方式可选\",\"date\":\"2026-12-17\","
                + "\"summary\":\"摘要内容\",\"items\":[\"第一项\",\" \",\"第二项\"]},"
                + "{\"version\":\"0.5.0\",\"title\":\"旧版本\",\"items\":[\"旧项\"]},"
                + "{\"version\":\"0.5.1\",\"title\":\"主题\"}]}";
            File.WriteAllText(Path.Combine(work, ReleaseNotesCatalog.FileName), json, new UTF8Encoding(false));
            List<ReleaseNoteEntry> loaded = ReleaseNotesCatalog.Load(work, out error);
            AssertTrue(error == null && loaded.Count == 3, "版本记录加载或排序失败：" + error);
            AssertEqual("0.5.2", loaded[0].VersionText, "版本记录应按版本降序排列");
            AssertTrue(loaded[0].Items.Count == 2 && loaded[0].Items[0] == "第一项" && loaded[0].Items[1] == "第二项",
                "版本记录条目解析错误");
            AssertEqual("v0.5.2 · 删除方式可选", loaded[0].DisplayHeading, "版本标题格式错误");
            ReleaseNoteEntry current = ReleaseNotesCatalog.Find(loaded, new Version(0, 5, 1, 0));
            AssertTrue(current != null && current.Title == "主题", "按版本查找更新记录失败");

            List<ReleaseNoteEntry> range = ReleaseNotesCatalog.SelectRange(loaded,
                new Version(0, 5, 0, 0), new Version(0, 5, 2, 0));
            AssertTrue(range.Count == 2 && range[0].Version == new Version(0, 5, 2, 0) && range[1].Version == new Version(0, 5, 1, 0),
                "版本范围筛选错误（应包含当前版本、排除旧版本）");
            List<ReleaseNoteEntry> emptyRange = ReleaseNotesCatalog.SelectRange(loaded,
                new Version(0, 5, 2, 0), new Version(0, 5, 2, 0));
            AssertTrue(emptyRange.Count == 0, "相同版本的更新后范围应为空");
            string formatted = ReleaseNotesCatalog.FormatEntry(loaded[0], true);
            AssertTrue(formatted.Contains("v0.5.2 · 删除方式可选") && formatted.Contains("• 第一项")
                && formatted.Contains("摘要内容"), "更新记录格式化错误：" + formatted);
            ReleaseNoteEntry fallback = ReleaseNotesCatalog.CreateFallback(new Version(0, 5, 2, 0), "回退说明");
            AssertTrue(fallback.Version == new Version(0, 5, 2, 0) && fallback.Summary == "回退说明"
                && fallback.DisplayVersion == "v0.5.2", "更新记录回退项创建错误");
        }

        private static void TestQuarkClientService(string root)
        {
            string browserDirectory = Path.Combine(root, "quark-browser");
            Directory.CreateDirectory(browserDirectory);
            string browserExe = Path.Combine(browserDirectory, "Quark.exe");
            File.WriteAllText(browserExe, "fake quark");
            AssertEqual(browserExe, QuarkClientService.FindExecutableInDirectory(browserDirectory), "夸克客户端可执行文件识别错误");

            string cloudDirectory = Path.Combine(root, "quark-cloud");
            Directory.CreateDirectory(cloudDirectory);
            string cloudExe = Path.Combine(cloudDirectory, "QuarkCloudDrive.exe");
            File.WriteAllText(cloudExe, "fake quark cloud");
            AssertEqual(cloudExe, QuarkClientService.FindExecutableInDirectory(cloudDirectory), "夸克网盘可执行文件识别错误");

            AssertEqual(@"C:\Apps\Quark\Quark.exe",
                QuarkClientService.ParseExecutableFromCommand("\"C:\\Apps\\Quark\\Quark.exe\" --clouddrive-action=upload"),
                "带引号命令的客户端路径解析错误");
            AssertEqual(@"C:\Program Files\Quark\Quark.exe",
                QuarkClientService.ParseExecutableFromCommand("C:\\Program Files\\Quark\\Quark.exe --foo"),
                "无引号命令的客户端路径解析错误");
            AssertTrue(QuarkClientService.IsQuarkShareUrl("https://pan.quark.cn/s/f812c106b17f"), "夸克分享链接识别错误");
            AssertTrue(!QuarkClientService.IsQuarkShareUrl("https://example.com/share"), "非夸克链接不应识别为分享页");

            QuarkClientInfo client = new QuarkClientInfo();
            client.ExecutablePath = browserExe;
            client.DisplayName = "夸克";
            string error;
            AssertTrue(!QuarkClientService.StartShare(client, "https://example.com/share", out error), "非夸克链接不应启动客户端");
            AssertTrue(error != null && error.IndexOf("不是夸克网盘", StringComparison.Ordinal) >= 0, "非夸克链接错误提示不正确");
            bool usedClient;
            string clientName;
            AssertTrue(!QuarkClientService.OpenUpdateLink("file:///C:/update.zip", out usedClient, out clientName, out error),
                "非 HTTP 更新链接应被拒绝");
            AssertEqual("f812c106b17f", QuarkShareClient.ExtractShareId("https://pan.quark.cn/s/f812c106b17f"), "夸克分享 ID 提取错误");
        }
    }
}

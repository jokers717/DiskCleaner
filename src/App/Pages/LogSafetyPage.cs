using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class LogSafetyPage : UserControl, INavPage
    {
        private readonly AppServices _services;
        private readonly TextBox _logBox = new TextBox();
        private readonly TextBlock _logInfo = Ui.Text(string.Empty, 11.5, "MutedBrush", false);

        public LogSafetyPage(AppServices services)
        {
            _services = services;
            StackPanel page = new StackPanel();
            page.Margin = new Thickness(24, 22, 24, 24);
            page.Children.Add(Ui.PageHeader("日志与安全", "这里说明工具会做什么、绝不会做什么，以及每一项实际操作留下的记录。"));

            StackPanel safety = new StackPanel();
            safety.Children.Add(Ui.SectionHeader("安全边界", "清理默认遵循保守策略；不满足条件的文件会被跳过并记录，而不是强行删除。"));
            safety.Children.Add(SafetyItem("只从规则目标内清理",
                "清理根目录来自内置规则。磁盘根目录、Windows、Program Files、ProgramData 根目录及未列入白名单的系统子目录、系统还原和回收站自身等位置不会被当作普通清理根；用户文档、桌面、图片等受保护目录不会被整目录删除。"));
            safety.Children.Add(SafetyItem("不跟随链接，不碰系统文件",
                "扫描和删除都会跳过符号链接、目录联接、云占位文件，以及 pagefile.sys、hiberfil.sys、swapfile.sys、bootmgr 等系统文件。"));
            safety.Children.Add(SafetyItem("C 盘规则单独设计并强制确认",
                "清理 C 盘时，确认窗口会额外显示系统盘提醒；所有“需确认”项必须逐项确认，系统级高后果操作会额外警告并需要单独勾选确认。"));
            safety.Children.Add(SafetyItem("文件删除方式",
                "所有垃圾文件删除都可在确认窗口选择直接删除或备份后删除，默认方式为直接删除（可在设置中修改）。直接删除不可恢复；备份后删除的文件进入磁盘清理器备份文件夹（默认保留 30 天，可在设置中修改），备份失败则不会删除原文件。文件级明细和勾选选择也会在确认窗口再次核对；每删除或移动一个项目前都会再次检查路径、通配符和文件年龄。"));
            safety.Children.Add(SafetyItem("扫描规则与分级：先看目录，再看文件名",
                "普通磁盘清理按磁盘、按软件生成规则，只扫描已识别的 Cache、Temp、log/logs、CrashDumps 等日志、缓存和临时目录，不会把整个磁盘或用户文档目录当清理目标。默认勾选的“安全推荐”项（应用缓存与临时文件、系统与软件临时文件）只收超过 7 天的日志/崩溃转储（.log、.txt、.dmp、.mdmp、.etl、.out、.err、.trace、.stackdump、.bak、.old）、明确的缓存/临时后缀（.tmp、.temp、.cache、.log、.old、.bak、.dmp、.mdmp、.etl）和缩略图（文件名带 thumb 或“缩略图”的图片，以及资源管理器的 thumbcache_*.db）。所有文件还会经过文件头检查：伪装成 .txt 的程序、压缩包、文档或数据库会被剔除。扫描结果为 0 的规则不生成卡片。"));
            safety.Children.Add(SafetyItem("缓存中的其他文件：能看到，但默认不勾选",
                "缓存目录里不属于上述后缀的图片、音视频、文档、字体、模型、着色器和未知文件不会被悄悄丢掉，也不会被自动当成垃圾：它们会出现在“<应用名> 缓存中的其他文件（需确认）”（或“缓存中的其他文件（需确认）”、“磁盘根目录缓存中的其他文件（需确认）”）规则里，默认不勾选。点“查看文件”可按文件夹展开确认用途，再自行勾选需要清理的部分（可单独勾选文件）。这类候选项同样要求超过 7 天，清理时默认“备份后删除”，备份失败不会删除原文件。缩略图可被系统或应用自动重建，所以列入默认勾选的推荐清理；普通图片不属于缩略图，只作为需确认候选。"));
            safety.Children.Add(SafetyItem("扫描规则补充：游戏目录不扫，传递优化缓存单列安全规则",
                "扫描规则补充：① 非 C 盘顶层目录扫描跳过 game、games 整个游戏目录以及名称属于常见游戏平台或游戏数据的目录（如 Steam、SteamApps、Epic Games、WeGame、Battle.net、Minecraft、我的世界、游戏、游戏目录、游戏数据、游戏文件、游戏存档等）；游戏目录里的引擎资源、更新包和反作弊数据不能按普通应用缓存扫描；SteamLibrary、OneDrive、WindowsApps、XboxGames、$Recycle.Bin、System Volume Information 等仍不纳入通用规则。② 对剪映、微信等应用：只把常见缓存/日志后缀和 *thumb* 缩略图列为默认勾选；Cache 里的 .png、.ttf、.json、.ldb 等资源、字体或代码缓存只进“需确认”规则，不默认勾选。③ 磁盘根目录 DeliveryOptimization\\Cache 单独列为“Windows 传递优化缓存”安全规则：content.bin、content.phf 等并非 .tmp/.cache 后缀，原白名单匹配不到；该目录整体是 Windows 更新传递用的可重建缓存，超过 7 天的可安全清理（删后系统按需重新下载）。④ 回收站仍必须由用户手动确认并输入确认文字，绝不自动清空；下载目录中的安装包只作为 30 天以上“需确认”候选。"));
            safety.Children.Add(SafetyItem("通用 AppData 识别：按目录语义与结构，不依赖软件名",
                "普通磁盘清理的 C 盘规则不再按本机安装过的软件名逐条列出，而是对当前用户 AppData（Local / Roaming / LocalLow）做有界只读遍历：Chromium/Electron 内核的 Cache_Data、Code Cache、GPUCache、ShaderCache、GrShaderCache、GraphiteDawnCache、DawnGraphiteCache、DawnWebGPUCache、DawnCache、Media Cache、Service Worker\\CacheStorage、ScriptCache、component_crx_cache、extensions_crx_cache 是纯缓存目录，归入“自动发现：应用缓存与日志”默认勾选；其它 Cache/Temp/Log/Crashpad 等目录只默认勾选超过 7 天的旧日志、崩溃转储、缩略图和 .tmp/.temp/.cache/.log/.old/.bak/.dmp/.mdmp/.etl 等明确垃圾后缀，同目录的其余旧文件（图片、音视频、文档、字体、模型、程序、未知文件等）只进入“自动发现：缓存中的其他文件（需确认）”，默认不勾选，清理默认使用备份后删除；名字属于更新器的目录只把超过 2 天的安装包、补丁、未完成下载列入“自动发现：更新下载残留（需确认）”，不把更新数据包当垃圾。Local Storage、Session Storage、Network、Cookies、密码、收藏夹、数据库、微信/QQ 聊天数据不纳入。判断依据是目录作用、文件后缀和内核缓存结构，不是软件名单；换一台电脑、换一个用户名同样适用。"));
            safety.Children.Add(SafetyItem("机器级通用垃圾识别与 Windows 残留（仅 C 盘）",
                "同样的目录语义与结构判断也用于 C:\\ProgramData 下任意厂商目录（不对 Microsoft、Package Cache、Windows Defender 等系统/安装器目录整树下探）：Chromium 纯缓存目录整目录安全；Cache/Temp/Log 目录只默认勾选 7 天以上的垃圾后缀，其余旧文件进入“需确认”；更新器目录只收 2 天以上的安装包。对应“自动发现：机器级应用缓存与日志 / 缓存中的其他文件（需确认）/ 更新下载残留（需确认）”。"
                + " Windows 固定残留按风险分级：C:\\Windows\\Prefetch 的 *.pf 预读缓存（7 天以上，安全，自动重建）、C:\\Windows\\LiveKernelReports 的 *.dmp 内核转储（需确认）、C:\\ProgramData\\Microsoft\\Windows\\WER 下 7 天以上的机器级错误报告（需确认）、C:\\Windows\\ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization 的传递优化服务缓存（安全，可重建），以及 C:\\Windows\\MEMORY.DMP 完整内存转储（需确认，默认不勾选）。"
                + " Windows.old、WinSxS、SoftwareDistribution 外的系统组件目录不提供手删规则：请用 Windows 设置→系统→存储→临时文件或“磁盘清理（cleanmgr）/DISM”维护，不要手动删除。"));
            safety.Children.Add(SafetyItem("存档、浏览器隐私与云同步数据始终保护",
                "参考 dsh-disk-cleanup 的删除思路，以下内容无论在哪条规则里、即使规则允许了“其他文件”或“安装包”也不会被清理：用户存档文件（.sav、.save、.srm、.sl2 等）和存档目录（save、saves、savedata、Saved Games、存档、游戏存档等）；浏览器隐私与凭据文件（Cookies、Login Data、History、Web Data、wallet.dat、.env、.pem、.kdbx、.pfx、.ovpn 等）；OneDrive、Dropbox、Google Drive、iCloud Drive、坚果云等云同步目录。扫描遇到存档目录或云同步目录时不再向下递归。"));
            safety.Children.Add(SafetyItem("疑似卸载残留（需复核）",
                "借鉴 dsh-disk-cleanup 的判断思路：C 盘 AppData（Local / Roaming / LocalLow）下超过 180 天未更新、在系统“已安装程序”登记里找不到同名程序、仍留有日志/缓存/旧安装包等文件、且不含存档标记的目录，会作为“疑似卸载残留（需复核）”列出。该规则只列出其中的日志、缓存、旧安装包类文件，默认不勾选，也不属于“安全推荐”；它只是线索（也可能是便携软件或驱动组件的数据），请先点“查看文件”确认，清理时建议选择“备份后删除”。目录太大无法在查看预算内确认、或近期仍有更新时，不会列为残留。"));
            safety.Children.Add(SafetyItem("更新残留只在更新器目录中识别（需确认）",
                "只有名字明确属于更新器的目录（updater、update、updates、updater-cache、以 -updater / -update / -updates 结尾等）才被视为更新残留候选，而且只收安装包、补丁和差分类文件（.exe、.msi、.msp、.msu、.zip、.cab、.patch、.diff、.delta 等）。其他目录即使带 Update 字样也不会被当成更新残留，更不会因为目录名是 Cache/Temp 就整目录删除。命中项列入“需确认”规则（如“软件名 更新残留（需确认）”），默认不勾选，扫描时不会修改任何文件。"));
            safety.Children.Add(SafetyItem("被程序占用的文件只报告，不强杀进程",
                "扫描不会为了清理而结束任何程序：正被其他程序打开的文件也会被列出（无法读取文件头时按后缀白名单放行）。清理时如果文件被占用或拒绝访问，会原样保留，并在结果中写明“文件正被其他程序占用，已跳过（不会结束任何进程；请关闭相关程序后重试）”；关闭相关程序后可再次扫描重试。"));
            safety.Children.Add(SafetyItem("扫描全程在本机完成",
                "扫描、分类和清理判断都在本机完成，不会把扫描到的文件名、路径、大小或内容上传到任何网络服务。只有你主动点击“检查更新”或官方链接时，软件才会访问 GitHub 或夸克网盘获取版本信息或打开网页。"));
            safety.Children.Add(SafetyItem("普通清理不碰微信 / QQ 聊天数据",
                "微信和 QQ 的聊天记录、聊天文件、图片视频和接收文件不在普通磁盘清理中扫描，只在“微信 / QQ 专清”里按分类单独查看和处理。下载目录里超过 30 天的旧安装包、压缩包与未完成下载属于“需确认”项，默认不勾选。"));
            safety.Children.Add(SafetyItem("卸载残留的范围",
                "只有在官方卸载完成且系统不再检测到该程序后，才会扫描残留。范围限于当前用户 AppData、开始菜单快捷方式和 HKCU 下可确认归属的专属键；不会清理 HKLM、共享组件、许可服务或用户文档、图纸。"));
            safety.Children.Add(SafetyItem("注册表先备份再删除",
                "卸载残留中的 HKCU 注册表键会先通过 reg export 备份到日志目录下的 RegistryBackups，再删除；无法备份时不删除。"));
            safety.Children.Add(SafetyItem("权限与日志",
                "发布版以标准权限打开时会先弹出“是否以管理员身份运行磁盘清理器？”询问窗：点“以管理员身份重启”会通过 UAC 请求管理员权限；也可选择“以标准权限继续”直接进入软件。部分系统缓存、其他用户目录和卸载信息需要管理员权限才能读取或处理。标准权限下受限操作会明确失败并写入日志，不会静默跳过，也可从界面以管理员身份重启。清理、备份和卸载相关操作都会记入 actions-yyyyMMdd.log。"));
            Border safetyCard = Ui.Card(safety, 18);
            safetyCard.Margin = new Thickness(0, 0, 0, 16);
            page.Children.Add(safetyCard);

            StackPanel logPanel = new StackPanel();
            logPanel.Children.Add(Ui.SectionHeader("最近清理记录", "显示日志目录中最近的 300 行操作记录；更早的记录可以用“打开日志目录”直接查看。"));
            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 0, 0, 10);
            Button refresh = Ui.Button("刷新日志", "SecondaryButton", delegate { RefreshLogs(); });
            refresh.MinWidth = 96;
            actions.Children.Add(refresh);
            Button openDir = Ui.Link("打开日志目录", delegate { OpenLogDirectory(); });
            openDir.Margin = new Thickness(14, 0, 0, 0);
            openDir.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(openDir);
            _logInfo.Margin = new Thickness(14, 0, 0, 0);
            _logInfo.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(_logInfo);
            logPanel.Children.Add(actions);

            _logBox.IsReadOnly = true;
            _logBox.AcceptsReturn = true;
            _logBox.TextWrapping = TextWrapping.NoWrap;
            _logBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _logBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _logBox.MinHeight = 260;
            _logBox.Height = 300;
            _logBox.FontFamily = new FontFamily("Consolas");
            _logBox.FontSize = 12;
            Ui.UseResource(_logBox, TextBox.BackgroundProperty, "BgBrush");
            Ui.UseResource(_logBox, TextBox.ForegroundProperty, "TextBrush");
            Ui.UseResource(_logBox, TextBox.BorderBrushProperty, "BorderBrush");
            _logBox.Padding = new Thickness(10);
            logPanel.Children.Add(_logBox);
            Border logCard = Ui.Card(logPanel, 18);
            page.Children.Add(logCard);

            Content = Ui.Scroll(page);
            RefreshLogs();
        }

        public void OnNavigatedTo()
        {
            RefreshLogs();
        }

        private static Grid SafetyItem(string title, string detail)
        {
            Grid grid = new Grid();
            grid.Margin = new Thickness(0, 0, 0, 13);
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(18)));
            grid.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            TextBlock dot = Ui.Text("•", 14, "AccentBrush", true);
            dot.VerticalAlignment = VerticalAlignment.Top;
            dot.Margin = new Thickness(0, -1, 0, 0);
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);

            StackPanel body = new StackPanel();
            body.Children.Add(Ui.Text(title, 13, "TextBrush", true));
            TextBlock description = Ui.Text(detail, 12, "MutedBrush", false);
            description.Margin = new Thickness(0, 3, 0, 0);
            description.LineHeight = 19;
            body.Children.Add(description);
            Grid.SetColumn(body, 1);
            grid.Children.Add(body);
            return grid;
        }

        private void RefreshLogs()
        {
            try
            {
                string content = _services.Log.ReadRecentLines(300);
                _logBox.Text = string.IsNullOrEmpty(content) ? "暂无清理记录。" : content;
                _logBox.ScrollToEnd();
            }
            catch (Exception ex)
            {
                _logBox.Text = "读取日志失败：" + ex.Message;
            }
            _logInfo.Text = "日志目录：" + _services.Log.DirectoryPath;
        }

        private void OpenLogDirectory()
        {
            Window owner = Window.GetWindow(this);
            try
            {
                if (!Directory.Exists(_services.Log.DirectoryPath)) Directory.CreateDirectory(_services.Log.DirectoryPath);
            }
            catch
            {
            }
            AppDialogs.OpenLocation(owner, _services.Log.DirectoryPath);
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DiskCleaner.Core
{
    public sealed class QuarkClientInfo
    {
        public string ExecutablePath { get; set; }
        public string DisplayName { get; set; }
        public bool IsCloudDrive { get; set; }
    }

    /// <summary>
    /// 检测本机夸克/夸克网盘客户端，并优先用本地客户端打开更新分享页。
    /// 检测来源包括运行中的进程、资源管理器上传/备份菜单注册项、
    /// 卸载信息以及常见安装位置；不依赖固定安装盘符。
    /// </summary>
    public static class QuarkClientService
    {
        private static readonly string[] ClientExecutableNames = new string[]
        {
            "Quark.exe", "QuarkCloudDrive.exe", "quark-cloud-drive.exe"
        };

        public static bool IsQuarkShareUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            return Regex.IsMatch(url.Trim(), @"(?i)^https?://pan\.quark\.cn/s/[A-Za-z0-9]+");
        }

        public static string FindExecutableInDirectory(string directory)
        {
            if (string.IsNullOrEmpty(directory)) return null;
            string expanded;
            try
            {
                expanded = Environment.ExpandEnvironmentVariables(directory.Trim().Trim('"'));
            }
            catch
            {
                return null;
            }
            if (expanded.Length == 0) return null;
            if (File.Exists(expanded))
            {
                return IsClientExecutable(expanded) ? expanded : null;
            }
            if (!Directory.Exists(expanded)) return null;
            for (int i = 0; i < ClientExecutableNames.Length; i++)
            {
                string candidate = Path.Combine(expanded, ClientExecutableNames[i]);
                if (File.Exists(candidate)) return candidate;
            }
            string applicationDirectory = Path.Combine(expanded, "Application");
            if (Directory.Exists(applicationDirectory))
            {
                for (int i = 0; i < ClientExecutableNames.Length; i++)
                {
                    string candidate = Path.Combine(applicationDirectory, ClientExecutableNames[i]);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            return null;
        }

        public static string ParseExecutableFromCommand(string command)
        {
            if (string.IsNullOrEmpty(command)) return null;
            string text;
            try
            {
                text = Environment.ExpandEnvironmentVariables(command.Trim());
            }
            catch
            {
                return null;
            }
            if (text.Length == 0) return null;
            string candidate;
            if (text[0] == '"')
            {
                int end = text.IndexOf('"', 1);
                candidate = end > 1 ? text.Substring(1, end - 1) : text.Trim('"');
            }
            else
            {
                int exeIndex = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exeIndex >= 0)
                {
                    candidate = text.Substring(0, exeIndex + 4);
                }
                else
                {
                    int space = text.IndexOf(' ');
                    candidate = space > 0 ? text.Substring(0, space) : text;
                }
            }
            return candidate.Trim().Trim('"');
        }

        public static QuarkClientInfo FindClient()
        {
            QuarkClientInfo best = null;
            CollectRunningProcesses(ref best);
            CollectShellCommands(ref best);
            CollectUninstallEntries(ref best);
            CollectKnownPaths(ref best);
            return best;
        }

        public static bool StartShare(QuarkClientInfo client, string url, out string error)
        {
            error = null;
            if (client == null || string.IsNullOrEmpty(client.ExecutablePath) || !File.Exists(client.ExecutablePath))
            {
                error = "没有检测到本机夸克客户端。";
                return false;
            }
            string link = (url ?? string.Empty).Trim();
            if (!IsQuarkShareUrl(link))
            {
                error = "该链接不是夸克网盘分享页。";
                return false;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = client.ExecutablePath;
                info.Arguments = "\"" + link + "\"";
                info.UseShellExecute = true;
                Process.Start(info);
                return true;
            }
            catch (Exception ex)
            {
                error = "无法启动" + client.DisplayName + "：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 打开更新链接：夸克分享页优先交给本地客户端；没有客户端或启动失败时回退默认浏览器。
        /// </summary>
        public static bool OpenUpdateLink(string url, out bool usedClient, out string clientName, out string error)
        {
            usedClient = false;
            clientName = null;
            error = null;
            string link = (url ?? string.Empty).Trim();
            if (!link.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !link.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                error = "更新链接无效。";
                return false;
            }
            if (IsQuarkShareUrl(link))
            {
                QuarkClientInfo client = FindClient();
                if (client != null)
                {
                    clientName = client.DisplayName;
                    if (StartShare(client, link, out error))
                    {
                        usedClient = true;
                        return true;
                    }
                }
            }
            return ShellService.OpenUrl(link, out error);
        }

        private static bool IsClientExecutable(string path)
        {
            string fileName = Path.GetFileName(path);
            for (int i = 0; i < ClientExecutableNames.Length; i++)
            {
                if (string.Equals(fileName, ClientExecutableNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void ConsiderCandidate(string path, ref QuarkClientInfo best)
        {
            if (string.IsNullOrEmpty(path)) return;
            string candidate;
            try
            {
                candidate = Path.GetFullPath(path.Trim().Trim('"'));
            }
            catch
            {
                return;
            }
            if (!File.Exists(candidate)) return;
            string fileName = Path.GetFileName(candidate);
            bool browser = string.Equals(fileName, "Quark.exe", StringComparison.OrdinalIgnoreCase);
            bool cloudDrive = string.Equals(fileName, "QuarkCloudDrive.exe", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "quark-cloud-drive.exe", StringComparison.OrdinalIgnoreCase);
            if (!browser && !cloudDrive) return;
            QuarkClientInfo info = new QuarkClientInfo();
            info.ExecutablePath = candidate;
            info.IsCloudDrive = cloudDrive && !browser;
            info.DisplayName = info.IsCloudDrive ? "夸克网盘" : "夸克";
            if (best == null || (best.IsCloudDrive && !info.IsCloudDrive))
            {
                best = info;
            }
        }

        private static void CollectRunningProcesses(ref QuarkClientInfo best)
        {
            string[] processNames = new string[] { "Quark", "QuarkCloudDrive" };
            for (int i = 0; i < processNames.Length; i++)
            {
                Process[] processes = null;
                try
                {
                    processes = Process.GetProcessesByName(processNames[i]);
                }
                catch
                {
                    processes = null;
                }
                if (processes == null) continue;
                for (int j = 0; j < processes.Length; j++)
                {
                    try
                    {
                        if (processes[j].MainModule != null)
                        {
                            ConsiderCandidate(processes[j].MainModule.FileName, ref best);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        processes[j].Dispose();
                    }
                }
            }
        }

        private static void CollectShellCommands(ref QuarkClientInfo best)
        {
            string[] keys = new string[]
            {
                "*\\shell\\Quark.upload\\command",
                "Directory\\shell\\Quark.upload\\command",
                "Directory\\shell\\Quark.backup\\command",
                "Folder\\shell\\Quark.upload\\command"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                try
                {
                    using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(keys[i]))
                    {
                        if (key == null) continue;
                        string command = key.GetValue(string.Empty) as string;
                        ConsiderCandidate(ParseExecutableFromCommand(command), ref best);
                    }
                }
                catch
                {
                }
            }
        }

        private static void CollectUninstallEntries(ref QuarkClientInfo best)
        {
            RegistryHive[] hives = new RegistryHive[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser };
            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            for (int h = 0; h < hives.Length; h++)
            {
                for (int v = 0; v < views.Length; v++)
                {
                    RegistryKey baseKey = null;
                    RegistryKey uninstall = null;
                    try
                    {
                        baseKey = RegistryKey.OpenBaseKey(hives[h], views[v]);
                        uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                        if (uninstall == null) continue;
                        string[] names = uninstall.GetSubKeyNames();
                        for (int i = 0; i < names.Length; i++)
                        {
                            using (RegistryKey item = uninstall.OpenSubKey(names[i]))
                            {
                                if (item == null) continue;
                                string displayName = item.GetValue("DisplayName") as string;
                                string publisher = item.GetValue("Publisher") as string;
                                if (!LooksLikeQuarkApp(displayName, publisher)) continue;
                                string installLocation = item.GetValue("InstallLocation") as string;
                                if (!string.IsNullOrEmpty(installLocation))
                                {
                                    ConsiderCandidate(FindExecutableInDirectory(installLocation), ref best);
                                }
                                string displayIcon = item.GetValue("DisplayIcon") as string;
                                ConsiderCandidate(ParseExecutableFromCommand(displayIcon), ref best);
                                ConsiderSiblingExecutable(ParseExecutableFromCommand(displayIcon), ref best);
                                string uninstallString = item.GetValue("UninstallString") as string;
                                ConsiderSiblingExecutable(ParseExecutableFromCommand(uninstallString), ref best);
                            }
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (uninstall != null) uninstall.Close();
                        if (baseKey != null) baseKey.Close();
                    }
                }
            }
        }

        private static void ConsiderSiblingExecutable(string executable, ref QuarkClientInfo best)
        {
            if (string.IsNullOrEmpty(executable)) return;
            try
            {
                string directory = Path.GetDirectoryName(executable);
                if (!string.IsNullOrEmpty(directory))
                {
                    ConsiderCandidate(FindExecutableInDirectory(directory), ref best);
                }
            }
            catch
            {
            }
        }

        private static bool LooksLikeQuarkApp(string displayName, string publisher)
        {
            if (string.IsNullOrEmpty(displayName)) return false;
            if (displayName.IndexOf("夸克", StringComparison.Ordinal) >= 0) return true;
            string lowerName = displayName.ToLowerInvariant();
            if (lowerName.StartsWith("quark")) return true;
            if (lowerName.IndexOf("quark cloud") >= 0 || lowerName.IndexOf("quark drive") >= 0) return true;
            string lowerPublisher = (publisher ?? string.Empty).ToLowerInvariant();
            return (lowerPublisher.IndexOf("quark") >= 0 || (publisher ?? string.Empty).IndexOf("夸克", StringComparison.Ordinal) >= 0)
                && lowerName.IndexOf("quark") >= 0;
        }

        private static void CollectKnownPaths(ref QuarkClientInfo best)
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string localPrograms = Path.Combine(localAppData, "Programs");
            string[] baseDirectories = new string[]
            {
                programFiles, programFilesX86, localAppData, localPrograms
            };
            string[] relativePaths = new string[]
            {
                "Quark\\Quark.exe",
                "QuarkCloudDrive\\QuarkCloudDrive.exe",
                "quark-cloud-drive\\QuarkCloudDrive.exe",
                "Quark\\QuarkCloudDrive.exe"
            };
            for (int i = 0; i < baseDirectories.Length; i++)
            {
                if (string.IsNullOrEmpty(baseDirectories[i])) continue;
                for (int j = 0; j < relativePaths.Length; j++)
                {
                    ConsiderCandidate(Path.Combine(baseDirectories[i], relativePaths[j]), ref best);
                }
            }

            DriveInfo[] drives;
            try
            {
                drives = DriveInfo.GetDrives();
            }
            catch
            {
                drives = new DriveInfo[0];
            }
            string[] driveRelativePaths = new string[]
            {
                "apps\\Quark\\Quark.exe",
                "Quark\\Quark.exe",
                "apps\\QuarkCloudDrive\\QuarkCloudDrive.exe",
                "QuarkCloudDrive\\QuarkCloudDrive.exe",
                "Program Files\\Quark\\Quark.exe",
                "Program Files (x86)\\Quark\\Quark.exe",
                "Program Files\\QuarkCloudDrive\\QuarkCloudDrive.exe",
                "Program Files (x86)\\QuarkCloudDrive\\QuarkCloudDrive.exe",
                "Program Files\\quark-cloud-drive\\QuarkCloudDrive.exe",
                "Program Files (x86)\\quark-cloud-drive\\QuarkCloudDrive.exe"
            };
            for (int i = 0; i < drives.Length; i++)
            {
                try
                {
                    if (!drives[i].IsReady || drives[i].DriveType != DriveType.Fixed) continue;
                    string root = drives[i].RootDirectory.FullName;
                    for (int j = 0; j < driveRelativePaths.Length; j++)
                    {
                        ConsiderCandidate(Path.Combine(root, driveRelativePaths[j]), ref best);
                    }
                }
                catch
                {
                }
            }
        }
    }
}

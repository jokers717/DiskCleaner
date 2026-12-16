using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DiskCleaner.Core
{
    public class AppUninstallService
    {
        private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private readonly LogService _log;

        public AppUninstallService(LogService log)
        {
            _log = log;
            LastStoreError = null;
        }

        public string LastStoreError { get; private set; }

        public List<InstalledApp> ReadInstalledApps(bool includeStoreApps)
        {
            List<InstalledApp> apps = ReadRegistryApps();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < apps.Count; i++) seen.Add(apps[i].Id ?? string.Empty);
            if (includeStoreApps) ReadStoreApps(apps, seen);
            List<UserAssistEntry> entries = UserAssistReader.ReadAll();
            for (int i = 0; i < apps.Count; i++) apps[i].Usage = ComputeUsage(apps[i], entries);
            return apps;
        }

        public bool IsStillInstalled(InstalledApp app)
        {
            if (app == null) return false;
            if (app.IsStoreApp) return IsStorePackagePresent(app.StorePackageFullName);
            List<InstalledApp> current = ReadRegistryApps();
            for (int i = 0; i < current.Count; i++)
            {
                if (!string.IsNullOrEmpty(app.Id) && string.Equals(current[i].Id, app.Id, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public UninstallLaunchInfo BuildUninstallCommand(InstalledApp app, out string error)
        {
            error = null;
            if (app == null) { error = "未选择应用。"; return null; }
            if (app.IsStoreApp)
            {
                if (string.IsNullOrWhiteSpace(app.StorePackageFullName)) { error = "缺少商店包完整名称。"; return null; }
                string script = "$ProgressPreference='SilentlyContinue'; Remove-AppxPackage -Package '" + EscapePowerShell(app.StorePackageFullName) + "'";
                UninstallLaunchInfo storeInfo = new UninstallLaunchInfo();
                storeInfo.FileName = GetPowerShellPath();
                storeInfo.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script + "\"";
                storeInfo.UseShellExecute = false;
                storeInfo.DisplayCommand = script;
                return storeInfo;
            }
            string raw = !string.IsNullOrWhiteSpace(app.UninstallString) ? app.UninstallString : app.QuietUninstallString;
            if (string.IsNullOrWhiteSpace(raw)) { error = "该应用没有可用的卸载命令。"; return null; }
            raw = Environment.ExpandEnvironmentVariables(raw.Trim());
            string exe;
            string arguments;
            ParseCommandLine(raw, out exe, out arguments);
            if (string.IsNullOrWhiteSpace(exe)) { error = "无法解析卸载命令。"; return null; }
            if (exe.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            {
                arguments = "/x \"" + exe + "\" " + arguments;
                exe = "msiexec.exe";
            }
            string exeName = Path.GetFileName(exe.Trim().Trim('"'));
            if (string.Equals(exeName, "msiexec.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(exeName, "msiexec", StringComparison.OrdinalIgnoreCase))
            {
                // Some vendors store the install verb (/I) in the Uninstall key.
                arguments = Regex.Replace(arguments, @"(?i)(^|\s)/I(?=\s*[""{A-Za-z0-9])", "$1/X");
            }
            UninstallLaunchInfo info = new UninstallLaunchInfo();
            info.FileName = exe.Trim().Trim('"');
            info.Arguments = arguments.Trim();
            info.UseShellExecute = true;
            info.DisplayCommand = raw;
            return info;
        }

        public bool LaunchUninstall(InstalledApp app, out string error)
        {
            error = null;
            UninstallLaunchInfo info = BuildUninstallCommand(app, out error);
            if (info == null) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(info.FileName, info.Arguments);
                psi.UseShellExecute = info.UseShellExecute;
                if (app.IsStoreApp)
                {
                    psi.CreateNoWindow = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.RedirectStandardError = true;
                    psi.RedirectStandardOutput = false;
                }
                else if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                {
                    psi.WorkingDirectory = app.InstallLocation;
                }
                using (Process process = Process.Start(psi))
                {
                    if (process == null) { error = "无法启动卸载程序。"; _log.Write("卸载", app.Name, 0, "失败", error); return false; }
                    if (app.IsStoreApp)
                    {
                        if (!process.WaitForExit(120000))
                        {
                            try { process.Kill(); } catch { }
                            error = "移除商店应用超时。";
                            _log.Write("卸载", app.Name, 0, "失败", error);
                            return false;
                        }
                        string stderr = process.StandardError.ReadToEnd();
                        if (process.ExitCode != 0)
                        {
                            error = string.IsNullOrWhiteSpace(stderr) ? ("Remove-AppxPackage 退出码: " + process.ExitCode) : stderr.Trim();
                            _log.Write("卸载", app.Name, 0, "失败", error);
                            return false;
                        }
                    }
                }
                _log.Write("卸载", app.Name, 0, "开始卸载", info.DisplayCommand);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                _log.Write("卸载", app.Name, 0, "失败", ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        private List<InstalledApp> ReadRegistryApps()
        {
            List<InstalledApp> apps = new List<InstalledApp>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadUninstallView(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM", "64 位", apps, seen);
            ReadUninstallView(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM", "32 位", apps, seen);
            ReadUninstallView(RegistryHive.CurrentUser, RegistryView.Registry64, "HKCU", "64 位", apps, seen);
            return apps;
        }

        private static void ReadUninstallView(RegistryHive hive, RegistryView view, string hiveName, string viewName, List<InstalledApp> apps, HashSet<string> seen)
        {
            RegistryKey baseKey = null;
            RegistryKey uninstall = null;
            try
            {
                baseKey = RegistryKey.OpenBaseKey(hive, view);
                uninstall = baseKey.OpenSubKey(UninstallKeyPath);
                if (uninstall == null) return;
                string[] subKeys = uninstall.GetSubKeyNames();
                for (int i = 0; i < subKeys.Length; i++)
                {
                    RegistryKey key = null;
                    try
                    {
                        key = uninstall.OpenSubKey(subKeys[i]);
                        if (key == null) continue;
                        string name = GetString(key, "DisplayName");
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        if (GetInt(key, "NoDisplay") == 1) continue;
                        string id = hiveName + "|" + viewName + "|" + subKeys[i];
                        if (!seen.Add(id)) continue;
                        InstalledApp app = new InstalledApp();
                        app.Id = id;
                        app.Name = name.Trim();
                        app.Publisher = GetString(key, "Publisher");
                        app.Version = GetString(key, "DisplayVersion");
                        app.UninstallString = Expand(GetString(key, "UninstallString"));
                        app.QuietUninstallString = Expand(GetString(key, "QuietUninstallString"));
                        app.DisplayIcon = ParseIconPath(GetString(key, "DisplayIcon"));
                        string location = Expand(GetString(key, "InstallLocation")).Trim().Trim('"');
                        if (!string.IsNullOrWhiteSpace(location))
                        {
                            try { location = PathService.NormalizePath(location); } catch { }
                        }
                        app.InstallLocation = location;
                        string rawDate = GetString(key, "InstallDate");
                        app.InstallDateText = FormatInstallDate(rawDate);
                        app.EstimatedSizeBytes = ReadEstimatedSize(key);
                        app.RegistryRoot = hiveName + " " + viewName;
                        app.RegistryPath = hiveName + "\\" + UninstallKeyPath + "\\" + subKeys[i];
                        string releaseType = GetString(key, "ReleaseType");
                        bool parentKey = !string.IsNullOrWhiteSpace(GetString(key, "ParentKeyName"));
                        bool isUpdate = parentKey || releaseType.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0
                            || app.Name.StartsWith("Update for ", StringComparison.OrdinalIgnoreCase)
                            || app.Name.StartsWith("Security Update for ", StringComparison.OrdinalIgnoreCase)
                            || app.Name.StartsWith("Hotfix for ", StringComparison.OrdinalIgnoreCase);
                        app.IsUpdate = isUpdate;
                        app.IsSystemComponent = isUpdate || GetInt(key, "SystemComponent") == 1 || IsSystemName(app.Name);
                        apps.Add(app);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (key != null) key.Close();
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

        private void ReadStoreApps(List<InstalledApp> apps, HashSet<string> seen)
        {
            LastStoreError = null;
            string storeError;
            string output = RunPowerShell(
                "$ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
                "Get-AppxPackage | ForEach-Object { [string]$_.Name + [char]1 + [string]$_.PackageFullName + [char]1 + " +
                "[string]$_.PackageFamilyName + [char]1 + [string]$_.Version + [char]1 + [string]$_.Publisher + [char]1 + [string]$_.InstallLocation }",
                30000, out storeError);
            LastStoreError = storeError;
            if (string.IsNullOrEmpty(output))
            {
                if (!string.IsNullOrEmpty(LastStoreError)) return;
                return;
            }
            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('\u0001');
                if (parts.Length < 6) continue;
                string name = parts[0].Trim();
                string fullName = parts[1].Trim();
                if (name.Length == 0 || fullName.Length == 0) continue;
                string id = "Store|" + fullName;
                if (!seen.Add(id)) continue;
                InstalledApp app = new InstalledApp();
                app.Id = id;
                app.Name = name;
                app.Publisher = SimplifyDistinguishedName(parts[4].Trim());
                app.Version = parts[3].Trim();
                app.InstallLocation = parts[5].Trim();
                app.IsStoreApp = true;
                app.IsSystemComponent = IsStoreFrameworkName(name);
                app.StorePackageFullName = fullName;
                app.StorePackageFamilyName = parts[2].Trim();
                app.RegistryRoot = "Microsoft Store";
                app.RegistryPath = "Microsoft Store\\" + fullName;
                app.UninstallString = "Remove-AppxPackage -Package '" + fullName + "'";
                app.QuietUninstallString = app.UninstallString;
                apps.Add(app);
            }
        }

        private static AppUsageSummary ComputeUsage(InstalledApp app, List<UserAssistEntry> entries)
        {
            AppUsageSummary summary = new AppUsageSummary();
            if (app == null || entries == null || entries.Count == 0) return summary;
            string install = string.Empty;
            if (!string.IsNullOrWhiteSpace(app.InstallLocation))
            {
                try { install = PathService.NormalizePath(app.InstallLocation); } catch { }
            }
            string iconPath = string.Empty;
            if (!string.IsNullOrWhiteSpace(app.DisplayIcon))
            {
                try { iconPath = PathService.NormalizePath(app.DisplayIcon); } catch { }
            }
            string iconDir = string.Empty;
            bool iconIsExe = iconPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && LooksLikeFullPath(iconPath);
            if (iconIsExe)
            {
                try { iconDir = Path.GetDirectoryName(iconPath); } catch { }
            }
            bool canFallbackByName = string.IsNullOrEmpty(install) && !iconIsExe;
            HashSet<string> aliases = canFallbackByName ? BuildAliases(app.Name) : null;
            for (int i = 0; i < entries.Count; i++)
            {
                UserAssistEntry entry = entries[i];
                if (string.IsNullOrEmpty(entry.ExecutableName)) continue;
                if (IsGenericExecutable(entry.ExecutableName)) continue;
                bool match = false;
                string decodedPath = string.Empty;
                bool hasPath = LooksLikeFullPath(entry.DecodedName);
                if (hasPath)
                {
                    try { decodedPath = PathService.NormalizePath(entry.DecodedName); } catch { hasPath = false; }
                }
                if (hasPath && install.Length > 0 && PathService.IsSameOrUnder(decodedPath, install)) match = true;
                if (!match && hasPath && iconIsExe && string.Equals(decodedPath, iconPath, StringComparison.OrdinalIgnoreCase)) match = true;
                if (!match && hasPath && iconDir.Length > 0 && IsSpecificDirectory(iconDir) && PathService.IsSameOrUnder(decodedPath, iconDir)) match = true;
                if (!match && canFallbackByName && aliases.Count > 0)
                {
                    string baseName = string.Empty;
                    try { baseName = Path.GetFileNameWithoutExtension(entry.ExecutableName); } catch { }
                    baseName = NormalizeToken(baseName);
                    if (baseName.Length >= 3 && aliases.Contains(baseName)) match = true;
                }
                if (!match) continue;
                summary.EntryCount++;
                if (entry.RunCount > 0) summary.RunCount += entry.RunCount;
                if (entry.LastUsed.HasValue && (!summary.LastUsed.HasValue || entry.LastUsed.Value > summary.LastUsed.Value))
                {
                    summary.LastUsed = entry.LastUsed;
                }
            }
            return summary;
        }

        private static HashSet<string> BuildAliases(string appName)
        {
            HashSet<string> tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(appName)) return tokens;
            StringBuilder current = new StringBuilder();
            for (int i = 0; i <= appName.Length; i++)
            {
                char c = i < appName.Length ? appName[i] : ' ';
                if (char.IsLetterOrDigit(c)) current.Append(char.ToLowerInvariant(c));
                else
                {
                    if (current.Length >= 4 && !IsStopToken(current.ToString())) tokens.Add(current.ToString());
                    current.Length = 0;
                }
            }
            return tokens;
        }

        private static bool IsStopToken(string token)
        {
            string[] stops = new string[]
            {
                "microsoft", "windows", "corporation", "corp", "software", "systems", "system",
                "technologies", "technology", "professional", "premium", "edition", "client", "desktop",
                "manager", "office", "update", "updater", "runtime", "redistributable", "driver",
                "service", "services", "suite", "tool", "tools", "utility", "utilities", "component",
                "components", "shared", "certificate", "security", "install", "installer", "setup"
            };
            for (int i = 0; i < stops.Length; i++) if (string.Equals(token, stops[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsGenericExecutable(string exeName)
        {
            string lower = exeName.ToLowerInvariant();
            return lower.StartsWith("unins") || lower.StartsWith("uninstall") || lower == "setup.exe" || lower == "install.exe"
                || lower == "msiexec.exe" || lower == "rundll32.exe" || lower == "regsvr32.exe" || lower == "cmd.exe"
                || lower == "powershell.exe" || lower == "explorer.exe";
        }

        private static bool IsSpecificDirectory(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            if (SafetyGuard.IsDangerousRoot(dir)) return false;
            try
            {
                string full = Path.GetFullPath(dir).TrimEnd('\\');
                string[] parts = full.Split('\\');
                return parts.Length >= 3;
            }
            catch
            {
                return false;
            }
        }

        private static bool LooksLikeFullPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string s = value.Trim();
            if (s.StartsWith("\\\\")) return true;
            return s.Length >= 3 && char.IsLetter(s[0]) && s[1] == ':';
        }

        private static string NormalizeToken(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
            }
            return builder.ToString();
        }

        private static string RunPowerShell(string script, int timeoutMs, out string error)
        {
            error = null;
            Process process = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = GetPowerShellPath();
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                process = Process.Start(psi);
                if (process == null) { error = "无法启动 PowerShell。"; return null; }
                Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                Task<string> errorTask = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeoutMs))
                {
                    try { process.Kill(); } catch { }
                    error = "PowerShell 超时。";
                    return null;
                }
                string output = outputTask.Wait(2000) ? outputTask.Result : string.Empty;
                string stderr = errorTask.Wait(2000) ? errorTask.Result : string.Empty;
                if (process.ExitCode != 0) error = SummarizePowerShellError(stderr, process.ExitCode);
                return output;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
            finally
            {
                if (process != null) process.Dispose();
            }
        }

        private static bool IsStorePackagePresent(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return false;
            string script = "$ProgressPreference='SilentlyContinue'; $p = Get-AppxPackage -Package '" + EscapePowerShell(fullName) + "' -ErrorAction SilentlyContinue; if ($p) { [Console]::Out.Write('YES') }";
            string err;
            string output = RunPowerShell(script, 15000, out err);
            return !string.IsNullOrEmpty(output) && output.IndexOf("YES", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetPowerShellPath()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            return File.Exists(path) ? path : "powershell.exe";
        }

        private static string EscapePowerShell(string value)
        {
            return (value ?? string.Empty).Replace("'", "''");
        }

        private static string SummarizePowerShellError(string stderr, int exitCode)
        {
            if (string.IsNullOrWhiteSpace(stderr))
            {
                return "PowerShell 退出码: " + exitCode;
            }
            string[] lines = stderr.Replace("\r", "\n").Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("所在位置", StringComparison.Ordinal)) continue;
                if (line.StartsWith("+", StringComparison.Ordinal)) continue;
                if (line.StartsWith("CategoryInfo", StringComparison.Ordinal)) continue;
                if (line.StartsWith("FullyQualifiedErrorId", StringComparison.Ordinal)) continue;
                if (line.StartsWith("#< CLIXML", StringComparison.Ordinal)) continue;
                if (line.IndexOf("Get-AppxPackage", StringComparison.OrdinalIgnoreCase) >= 0
                    && line.IndexOf("拒绝访问", StringComparison.Ordinal) >= 0)
                {
                    return "商店应用读取被系统拒绝（Get-AppxPackage 拒绝访问），可能需要管理员权限或系统策略允许。";
                }
                if (line.Length > 180) line = line.Substring(0, 180) + "…";
                return line;
            }
            return "PowerShell 退出码: " + exitCode;
        }

        private static void ParseCommandLine(string commandLine, out string exe, out string arguments)
        {
            exe = string.Empty;
            arguments = string.Empty;
            string s = (commandLine ?? string.Empty).Trim();
            if (s.Length == 0) return;
            if (s[0] == '"')
            {
                int end = s.IndexOf('"', 1);
                if (end > 1)
                {
                    exe = s.Substring(1, end - 1).Trim();
                    arguments = s.Substring(end + 1).Trim();
                    return;
                }
            }
            int exeIndex = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIndex > 0)
            {
                exe = s.Substring(0, exeIndex + 4).Trim().Trim('"');
                arguments = s.Substring(exeIndex + 4).Trim();
                return;
            }
            int space = s.IndexOf(' ');
            if (space > 0)
            {
                exe = s.Substring(0, space).Trim().Trim('"');
                arguments = s.Substring(space + 1).Trim();
            }
            else
            {
                exe = s.Trim().Trim('"');
            }
        }

        private static string GetString(RegistryKey key, string name)
        {
            try
            {
                object value = key.GetValue(name);
                if (value == null) return string.Empty;
                string s = value as string;
                return s == null ? value.ToString() : s;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static int GetInt(RegistryKey key, string name)
        {
            try
            {
                object value = key.GetValue(name);
                if (value == null) return 0;
                int result;
                if (int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result)) return result;
                return 0;
            }
            catch
            {
                return 0;
            }
        }

        private static long ReadEstimatedSize(RegistryKey key)
        {
            try
            {
                object value = key.GetValue("EstimatedSize");
                if (value == null) return 0;
                long kb;
                if (!long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out kb)) return 0;
                if (kb <= 0) return 0;
                if (kb > long.MaxValue / 1024) return 0;
                return kb * 1024;
            }
            catch
            {
                return 0;
            }
        }

        private static string Expand(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            try { return Environment.ExpandEnvironmentVariables(value.Trim()); } catch { return value.Trim(); }
        }

        private static string ParseIconPath(string raw)
        {
            string value = Expand(raw).Trim();
            if (value.Length == 0) return string.Empty;
            if (value[0] == '"')
            {
                int end = value.IndexOf('"', 1);
                if (end > 1) return value.Substring(1, end - 1).Trim();
            }
            int comma = value.LastIndexOf(',');
            if (comma > 0)
            {
                string suffix = value.Substring(comma + 1).Trim();
                int index;
                if (int.TryParse(suffix, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) return value.Substring(0, comma).Trim();
            }
            return value;
        }

        private static string FormatInstallDate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            raw = raw.Trim();
            if (raw.Length == 8)
            {
                return raw.Substring(0, 4) + "-" + raw.Substring(4, 2) + "-" + raw.Substring(6, 2);
            }
            return raw;
        }

        private static bool IsSystemName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string[] prefixes = new string[]
            {
                "Update for ", "Security Update for ", "Hotfix for ", "Microsoft Visual C++", "Microsoft .NET",
                "Windows Software Development Kit", "Windows SDK", "Microsoft Windows Desktop Runtime",
                "Universal C Runtime", "Microsoft Edge Update", "Windows Driver Package", "Microsoft Update Health Tools"
            };
            for (int i = 0; i < prefixes.Length; i++) if (name.StartsWith(prefixes[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsStoreFrameworkName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string[] patterns = new string[] { "VCLibs", "Net.Native", "UI.Xaml", "WindowsAppRuntime", "Services.Store.Engagement" };
            for (int i = 0; i < patterns.Length; i++) if (name.IndexOf(patterns[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static string SimplifyDistinguishedName(string dn)
        {
            if (string.IsNullOrEmpty(dn)) return string.Empty;
            if (dn.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
            {
                int comma = dn.IndexOf(',');
                if (comma > 3) return dn.Substring(3, comma - 3).Trim();
                return dn.Substring(3).Trim();
            }
            return dn;
        }
    }
}

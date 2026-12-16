using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace DiskCleaner.Core
{
    public class UserAssistEntry
    {
        public string KeyPath { get; set; }
        public string DecodedName { get; set; }
        public string ExecutableName { get; set; }
        public int RunCount { get; set; }
        public DateTime? LastUsed { get; set; }
    }

    public class AppUsageSummary
    {
        public AppUsageSummary()
        {
            EntryCount = 0;
            RunCount = 0;
        }

        public int RunCount { get; set; }
        public DateTime? LastUsed { get; set; }
        public int EntryCount { get; set; }
        public bool HasRecord { get { return EntryCount > 0; } }

        public string SortDateText
        {
            get { return LastUsed.HasValue ? LastUsed.Value.ToString("yyyy-MM-dd HH:mm") : ""; }
        }

        public string DisplayText
        {
            get
            {
                if (!HasRecord) return "未检测到 UserAssist 使用记录";
                string text = "运行约 " + RunCount + " 次";
                if (LastUsed.HasValue) text += " · 最近使用 " + LastUsed.Value.ToString("yyyy-MM-dd HH:mm");
                else text += " · 最近使用时间未知";
                return text;
            }
        }
    }

    public class UsageIndex
    {
        private readonly Dictionary<string, AppUsageSummary> _byExe;

        public UsageIndex()
        {
            _byExe = new Dictionary<string, AppUsageSummary>(StringComparer.OrdinalIgnoreCase);
        }

        public void Add(UserAssistEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ExecutableName)) return;
            AppUsageSummary summary;
            if (!_byExe.TryGetValue(entry.ExecutableName, out summary))
            {
                summary = new AppUsageSummary();
                _byExe[entry.ExecutableName] = summary;
            }
            summary.EntryCount++;
            if (entry.RunCount > 0) summary.RunCount += entry.RunCount;
            if (entry.LastUsed.HasValue && (!summary.LastUsed.HasValue || entry.LastUsed.Value > summary.LastUsed.Value))
            {
                summary.LastUsed = entry.LastUsed;
            }
        }

        public AppUsageSummary Find(string executableName)
        {
            if (string.IsNullOrEmpty(executableName)) return new AppUsageSummary();
            AppUsageSummary summary;
            if (_byExe.TryGetValue(executableName, out summary)) return summary;
            return new AppUsageSummary();
        }
    }

    public static class UserAssistReader
    {
        private const string UserAssistRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist";

        public static List<UserAssistEntry> ReadAll()
        {
            List<UserAssistEntry> list = new List<UserAssistEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadView(RegistryView.Registry64, list, seen);
            ReadView(RegistryView.Registry32, list, seen);
            return list;
        }

        public static UsageIndex BuildIndex(List<UserAssistEntry> entries)
        {
            UsageIndex index = new UsageIndex();
            if (entries == null) return index;
            for (int i = 0; i < entries.Count; i++) index.Add(entries[i]);
            return index;
        }

        private static void ReadView(RegistryView view, List<UserAssistEntry> list, HashSet<string> seen)
        {
            RegistryKey baseKey = null;
            RegistryKey root = null;
            try
            {
                baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
                root = baseKey.OpenSubKey(UserAssistRoot);
                if (root == null) return;
                string[] guids = root.GetSubKeyNames();
                for (int gi = 0; gi < guids.Length; gi++)
                {
                    RegistryKey guidKey = null;
                    RegistryKey countKey = null;
                    try
                    {
                        guidKey = root.OpenSubKey(guids[gi]);
                        if (guidKey == null) continue;
                        countKey = guidKey.OpenSubKey("Count");
                        if (countKey == null) continue;
                        string[] names = countKey.GetValueNames();
                        for (int ni = 0; ni < names.Length; ni++)
                        {
                            string name = names[ni];
                            if (string.IsNullOrEmpty(name)) continue;
                            string decoded = Rot13(name);
                            string exe = ExtractExecutableName(decoded);
                            if (string.IsNullOrEmpty(exe)) continue;
                            string key = guids[gi] + "|" + decoded;
                            if (!seen.Add(key)) continue;
                            byte[] data = countKey.GetValue(name) as byte[];
                            int runCount;
                            DateTime? lastUsed;
                            if (data == null || !TryParse(data, out runCount, out lastUsed)) continue;
                            UserAssistEntry entry = new UserAssistEntry();
                            entry.KeyPath = guids[gi];
                            entry.DecodedName = decoded;
                            entry.ExecutableName = exe;
                            entry.RunCount = runCount;
                            entry.LastUsed = lastUsed;
                            list.Add(entry);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (countKey != null) countKey.Close();
                        if (guidKey != null) guidKey.Close();
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (root != null) root.Close();
                if (baseKey != null) baseKey.Close();
            }
        }

        public static bool TryParse(byte[] data, out int runCount, out DateTime? lastUsed)
        {
            runCount = 0;
            lastUsed = null;
            if (data == null || data.Length < 68) return false;
            runCount = BitConverter.ToInt32(data, 4);
            long fileTime = BitConverter.ToInt64(data, 60);
            if (fileTime > 0)
            {
                try
                {
                    DateTime date = DateTime.FromFileTimeUtc(fileTime);
                    if (date.Year >= 1980 && date.Year <= 2200) lastUsed = date.ToLocalTime();
                }
                catch
                {
                    lastUsed = null;
                }
            }
            return true;
        }

        public static string ExtractExecutableName(string decodedPath)
        {
            if (string.IsNullOrEmpty(decodedPath)) return string.Empty;
            string value = decodedPath.Trim();
            int slash = value.LastIndexOf('\\');
            if (slash >= 0) value = value.Substring(slash + 1);
            if (value.Length == 0) return string.Empty;
            if (value.StartsWith("UEME_", StringComparison.OrdinalIgnoreCase)) return string.Empty;
            return value;
        }

        public static string Rot13(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            StringBuilder builder = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= 'a' && c <= 'z') builder.Append((char)('a' + (c - 'a' + 13) % 26));
                else if (c >= 'A' && c <= 'Z') builder.Append((char)('A' + (c - 'A' + 13) % 26));
                else builder.Append(c);
            }
            return builder.ToString();
        }
    }
}

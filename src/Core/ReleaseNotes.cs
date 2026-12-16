using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DiskCleaner.Core
{
    public sealed class ReleaseNoteEntry
    {
        public Version Version { get; set; }
        public string VersionText { get; set; }
        public string Title { get; set; }
        public string Date { get; set; }
        public string Summary { get; set; }
        public List<string> Items { get; set; }

        public ReleaseNoteEntry()
        {
            VersionText = string.Empty;
            Title = string.Empty;
            Date = string.Empty;
            Summary = string.Empty;
            Items = new List<string>();
        }

        public string DisplayVersion
        {
            get { return "v" + (VersionText ?? string.Empty); }
        }

        public string DisplayHeading
        {
            get
            {
                string title = (Title ?? string.Empty).Trim();
                if (title.Length == 0) return DisplayVersion;
                return DisplayVersion + " · " + title;
            }
        }
    }

    public static class ReleaseNotesCatalog
    {
        public const string FileName = "release-notes.json";

        public static List<ReleaseNoteEntry> Load(string appDirectory, out string error)
        {
            error = null;
            string baseDir = string.IsNullOrEmpty(appDirectory) ? AppDomain.CurrentDomain.BaseDirectory : appDirectory;
            string path = Path.Combine(baseDir, FileName);
            if (!File.Exists(path))
            {
                error = "未找到版本更新记录：" + FileName;
                return new List<ReleaseNoteEntry>();
            }
            try
            {
                return Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                error = "读取 " + FileName + " 失败：" + ex.Message;
                return new List<ReleaseNoteEntry>();
            }
        }

        public static List<ReleaseNoteEntry> Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("版本更新记录为空。");
            IDictionary<string, object> root = UpdateJson.AsDictionary(UpdateJson.Deserialize(json));
            if (root == null) throw new InvalidDataException("版本更新记录格式不正确。");
            object rawVersions = UpdateJson.GetValue(root, "versions");
            IEnumerable list = rawVersions as IEnumerable;
            if (list == null || rawVersions is string) throw new InvalidDataException("版本更新记录缺少 versions 数组。");
            List<ReleaseNoteEntry> result = new List<ReleaseNoteEntry>();
            foreach (object item in list)
            {
                IDictionary<string, object> dict = item as IDictionary<string, object>;
                if (dict == null) continue;
                string versionText = UpdateJson.GetString(dict, "version").Trim();
                if (versionText.Length == 0) continue;
                ReleaseNoteEntry entry = new ReleaseNoteEntry();
                entry.Version = UpdateService.ParseVersion(versionText);
                entry.VersionText = UpdateService.VersionLabel(entry.Version);
                entry.Title = UpdateJson.GetString(dict, "title").Trim();
                entry.Date = UpdateJson.GetString(dict, "date").Trim();
                entry.Summary = UpdateJson.GetString(dict, "summary").Trim();
                object rawItems = UpdateJson.GetValue(dict, "items");
                IEnumerable itemList = rawItems as IEnumerable;
                if (itemList != null && !(rawItems is string))
                {
                    foreach (object rawItem in itemList)
                    {
                        string text = Convert.ToString(rawItem, CultureInfo.InvariantCulture);
                        text = (text ?? string.Empty).Trim();
                        if (text.Length > 0) entry.Items.Add(text);
                    }
                }
                result.Add(entry);
            }
            result.Sort(delegate(ReleaseNoteEntry a, ReleaseNoteEntry b)
            {
                return b.Version.CompareTo(a.Version);
            });
            return result;
        }

        public static ReleaseNoteEntry Find(List<ReleaseNoteEntry> entries, Version version)
        {
            if (entries == null || version == null) return null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].Version != null && entries[i].Version == version) return entries[i];
            }
            return null;
        }

        public static List<ReleaseNoteEntry> SelectRange(List<ReleaseNoteEntry> entries, Version previousExclusive, Version currentInclusive)
        {
            List<ReleaseNoteEntry> result = new List<ReleaseNoteEntry>();
            if (entries == null) return result;
            for (int i = 0; i < entries.Count; i++)
            {
                ReleaseNoteEntry entry = entries[i];
                if (entry == null || entry.Version == null) continue;
                if (currentInclusive != null && entry.Version > currentInclusive) continue;
                if (previousExclusive != null && entry.Version <= previousExclusive) continue;
                result.Add(entry);
            }
            result.Sort(delegate(ReleaseNoteEntry a, ReleaseNoteEntry b)
            {
                return b.Version.CompareTo(a.Version);
            });
            return result;
        }

        public static ReleaseNoteEntry CreateFallback(Version version, string notes)
        {
            ReleaseNoteEntry entry = new ReleaseNoteEntry();
            entry.Version = version;
            entry.VersionText = UpdateService.VersionLabel(version);
            entry.Summary = (notes ?? string.Empty).Trim();
            return entry;
        }

        public static string FormatItems(ReleaseNoteEntry entry)
        {
            if (entry == null) return string.Empty;
            StringBuilder builder = new StringBuilder();
            string summary = (entry.Summary ?? string.Empty).Trim();
            if (summary.Length > 0) builder.AppendLine(summary);
            if (entry.Items != null)
            {
                for (int i = 0; i < entry.Items.Count; i++)
                {
                    string item = (entry.Items[i] ?? string.Empty).Trim();
                    if (item.Length > 0) builder.AppendLine("• " + item);
                }
            }
            return builder.ToString().TrimEnd();
        }

        public static string FormatEntry(ReleaseNoteEntry entry, bool includeHeading)
        {
            if (entry == null) return string.Empty;
            StringBuilder builder = new StringBuilder();
            if (includeHeading)
            {
                builder.AppendLine(entry.DisplayHeading);
                string date = (entry.Date ?? string.Empty).Trim();
                if (date.Length > 0) builder.AppendLine(date);
            }
            string items = FormatItems(entry);
            if (items.Length > 0) builder.AppendLine(items);
            return builder.ToString().TrimEnd();
        }

        public static string FormatRange(List<ReleaseNoteEntry> entries, Version previousExclusive, Version currentInclusive)
        {
            List<ReleaseNoteEntry> selected = SelectRange(entries, previousExclusive, currentInclusive);
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < selected.Count; i++)
            {
                if (builder.Length > 0) builder.AppendLine().AppendLine();
                builder.Append(FormatEntry(selected[i], true));
            }
            return builder.ToString();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;

namespace DiskCleaner.Core
{
    public class PathService
    {
        public PathService()
        {
            UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            RoamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            MyDocuments = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            WindowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            TempPath = Path.GetTempPath();
            OneDriveRoot = Environment.GetEnvironmentVariable("OneDrive");
        }

        public string UserProfile { get; private set; }
        public string LocalAppData { get; private set; }
        public string RoamingAppData { get; private set; }
        public string MyDocuments { get; private set; }
        public string WindowsDirectory { get; private set; }
        public string ProgramData { get; private set; }
        public string TempPath { get; private set; }
        public string OneDriveRoot { get; private set; }

        public string AppDataDir
        {
            get { return Path.Combine(LocalAppData, "DiskCleaner"); }
        }

        public string LogDir
        {
            get { return Path.Combine(AppDataDir, "logs"); }
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            try
            {
                string trimmed = path.Trim().Trim('"');
                string full = Path.GetFullPath(trimmed);
                if (full.Length > 3)
                {
                    full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }
                return full;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static char GetDriveLetter(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return '\0';
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(root) && root.Length >= 2 && root[1] == ':')
                {
                    return char.ToUpperInvariant(root[0]);
                }
            }
            catch
            {
            }
            return '\0';
        }

        public static string GetDriveRoot(char letter)
        {
            return char.ToUpperInvariant(letter) + ":\\";
        }

        public static bool IsSameOrUnder(string path, string root)
        {
            string p = NormalizePath(path);
            string r = NormalizePath(root);
            if (p.Length == 0 || r.Length == 0) return false;
            if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase)) return true;
            string prefix = r.EndsWith("\\") ? r : r + "\\";
            return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public string Combine(params string[] parts)
        {
            if (parts == null || parts.Length == 0) return string.Empty;
            string result = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                result = Path.Combine(result, parts[i]);
            }
            return result;
        }

        public List<string> GetDocumentFolders()
        {
            List<string> list = new List<string>();
            AddIfNotEmpty(list, MyDocuments);
            if (!string.IsNullOrEmpty(UserProfile)) AddIfNotEmpty(list, Path.Combine(UserProfile, "Documents"));
            if (!string.IsNullOrEmpty(OneDriveRoot)) AddIfNotEmpty(list, Path.Combine(OneDriveRoot, "文档"));
            if (!string.IsNullOrEmpty(OneDriveRoot)) AddIfNotEmpty(list, Path.Combine(OneDriveRoot, "Documents"));
            for (char c = 'D'; c <= 'Z'; c++)
            {
                string root = GetDriveRoot(c);
                if (!Directory.Exists(root)) continue;
                AddIfNotEmpty(list, Path.Combine(root, "OneDrive", "文档"));
                AddIfNotEmpty(list, Path.Combine(root, "OneDrive", "Documents"));
            }
            return list;
        }

        private static void AddIfNotEmpty(List<string> list, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            string normalized = NormalizePath(value);
            if (normalized.Length == 0) return;
            foreach (string existing in list)
            {
                if (string.Equals(existing, normalized, StringComparison.OrdinalIgnoreCase)) return;
            }
            list.Add(normalized);
        }
    }
}

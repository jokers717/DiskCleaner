using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public static class IconService
    {
        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

        private static readonly Dictionary<string, ImageSource> FileCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ImageSource> AppCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Sync = new object();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes,
            ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static ImageSource GetFileIcon(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return GetDefaultFileIcon();
            lock (Sync)
            {
                ImageSource cached;
                if (FileCache.TryGetValue(path, out cached)) return cached;
            }
            ImageSource image = null;
            try
            {
                bool isDirectory = false;
                bool exists = false;
                try
                {
                    isDirectory = Directory.Exists(path);
                    exists = isDirectory || File.Exists(path);
                }
                catch
                {
                }
                if (exists)
                {
                    image = FromShell(path, isDirectory ? FILE_ATTRIBUTE_DIRECTORY : 0, false);
                }
                if (image == null)
                {
                    image = FromShell(path, isDirectory ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL, true);
                }
            }
            catch
            {
            }
            if (image == null) image = GetDefaultFileIcon();
            lock (Sync) FileCache[path] = image;
            return image;
        }

        public static ImageSource GetAppIcon(InstalledApp app)
        {
            if (app == null) return GetDefaultFileIcon();
            string key = string.IsNullOrEmpty(app.Id) ? app.Name : app.Id;
            if (string.IsNullOrEmpty(key)) key = app.DisplayIcon;
            if (string.IsNullOrEmpty(key)) return GetDefaultFileIcon();
            lock (Sync)
            {
                ImageSource cached;
                if (AppCache.TryGetValue(key, out cached)) return cached;
            }
            ImageSource image = null;
            string iconPath = NormalizeIconPath(app.DisplayIcon);
            if (!string.IsNullOrEmpty(iconPath))
            {
                try
                {
                    if (File.Exists(iconPath) || Directory.Exists(iconPath)) image = GetFileIcon(iconPath);
                }
                catch
                {
                }
            }
            if (image == null && !string.IsNullOrEmpty(app.InstallLocation))
            {
                try
                {
                    if (Directory.Exists(app.InstallLocation))
                    {
                        string[] files = Directory.GetFiles(app.InstallLocation, "*.exe", SearchOption.TopDirectoryOnly);
                        string chosen = null;
                        for (int i = 0; i < files.Length; i++)
                        {
                            string name = Path.GetFileName(files[i]);
                            if (name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)
                                || name.StartsWith("uninstall", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(name, "setup.exe", StringComparison.OrdinalIgnoreCase)) continue;
                            chosen = files[i];
                            break;
                        }
                        if (chosen == null && files.Length > 0) chosen = files[0];
                        if (chosen != null) image = GetFileIcon(chosen);
                    }
                }
                catch
                {
                }
            }
            if (image == null) image = FromShell("dummy.exe", FILE_ATTRIBUTE_NORMAL, true);
            if (image == null) image = GetDefaultFileIcon();
            lock (Sync) AppCache[key] = image;
            return image;
        }

        public static string NormalizeIconPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string s = value.Trim();
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                if (end > 1) s = s.Substring(1, end - 1);
            }
            else
            {
                int comma = s.LastIndexOf(',');
                if (comma > 0)
                {
                    int index;
                    if (int.TryParse(s.Substring(comma + 1).Trim(), out index)) s = s.Substring(0, comma);
                }
            }
            try
            {
                s = Environment.ExpandEnvironmentVariables(s.Trim());
                if (s.IndexOf('\\') < 0 && s.IndexOf(':') < 0) return null;
                return Path.GetFullPath(s);
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource GetDefaultFileIcon()
        {
            ImageSource image = FromShell("dummy.bin", FILE_ATTRIBUTE_NORMAL, true);
            return image ?? FromShell("dummy.exe", FILE_ATTRIBUTE_NORMAL, true);
        }

        private static ImageSource FromShell(string path, uint attributes, bool useAttributes)
        {
            SHFILEINFO info = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_LARGEICON;
            if (useAttributes) flags |= SHGFI_USEFILEATTRIBUTES;
            IntPtr result = SHGetFileInfo(path, attributes, ref info, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), flags);
            if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DestroyIcon(info.hIcon);
            }
        }
    }
}

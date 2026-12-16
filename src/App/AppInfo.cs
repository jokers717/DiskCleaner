using System;
using System.Diagnostics;
using System.Reflection;

namespace DiskCleaner.App
{
    public static class AppInfo
    {
        public const string ProductName = "磁盘清理器";
        public const string Description = "安全磁盘清理与软件管理";

        public static Version Version
        {
            get
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                return version ?? new Version(0, 5, 2, 0);
            }
        }

        public static string VersionLabel
        {
            get
            {
                Version version = Version;
                if (version.Revision > 0)
                {
                    return string.Format("v{0}.{1}.{2}.{3}", version.Major, version.Minor, version.Build, version.Revision);
                }
                return string.Format("v{0}.{1}.{2}", version.Major, version.Minor, version.Build < 0 ? 0 : version.Build);
            }
        }

        public static string ProductLine
        {
            get { return ProductName + " " + VersionLabel; }
        }

        public static string WindowTitle
        {
            get { return ProductLine + " · " + Description; }
        }

        public static string ProcessPath
        {
            get
            {
                try
                {
                    return Process.GetCurrentProcess().MainModule.FileName;
                }
                catch
                {
                    return Assembly.GetExecutingAssembly().Location;
                }
            }
        }

        public static string AppDirectory
        {
            get
            {
                try
                {
                    return System.IO.Path.GetDirectoryName(ProcessPath);
                }
                catch
                {
                    return AppDomain.CurrentDomain.BaseDirectory;
                }
            }
        }

        public static string ExeName
        {
            get
            {
                try
                {
                    return System.IO.Path.GetFileName(ProcessPath);
                }
                catch
                {
                    return ProductName + "-" + VersionLabel + ".exe";
                }
            }
        }
    }
}

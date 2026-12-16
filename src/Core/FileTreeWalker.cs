using System;
using System.IO;

namespace DiskCleaner.Core
{
    /// <summary>
    /// 共享的目录枚举辅助：一次 Win32 目录枚举同时取得文件、子目录及其属性，
    /// 避免对每个文件重复调用 File.GetAttributes / FileInfo / Directory 接口。
    /// </summary>
    internal static class FileTreeWalker
    {
        public static FileSystemInfo[] GetEntries(string directory)
        {
            return new DirectoryInfo(directory).GetFileSystemInfos();
        }

        public static bool TryGetAttributes(FileSystemInfo entry, out FileAttributes attributes)
        {
            attributes = 0;
            try
            {
                attributes = entry.Attributes;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryGetFileData(FileInfo info, out FileAttributes attributes, out long length, out DateTime lastWriteTimeUtc)
        {
            attributes = 0;
            length = 0;
            lastWriteTimeUtc = DateTime.MinValue;
            try
            {
                attributes = info.Attributes;
                length = info.Length;
                lastWriteTimeUtc = info.LastWriteTimeUtc;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}

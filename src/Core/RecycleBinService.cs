using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiskCleaner.Core
{
    public class RecycleBatchResult
    {
        public RecycleBatchResult()
        {
            FailedPaths = new List<string>();
        }

        public List<string> FailedPaths { get; set; }
        public int ErrorCode { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class RecycleBinService
    {
        public static bool GetInfo(string driveRoot, out long bytes, out long items)
        {
            bytes = 0;
            items = 0;
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                int hr = NativeMethods.SHQueryRecycleBin(driveRoot, ref info);
                if (hr != 0) return false;
                bytes = info.i64Size;
                items = info.i64NumItems;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool Empty(string driveRoot, out string error)
        {
            error = null;
            try
            {
                uint flags = NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI | NativeMethods.SHERB_NOSOUND;
                int hr = NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, driveRoot, flags);
                if (hr == 0 || hr == 1) return true;
                error = "清空回收站失败，错误码 0x" + hr.ToString("X8") + "。";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static RecycleBatchResult RecycleBatch(IList<string> paths)
        {
            RecycleBatchResult result = new RecycleBatchResult();
            if (paths == null || paths.Count == 0) return result;
            Exception threadError = null;
            Thread thread = new Thread(delegate()
            {
                try
                {
                    result = DoRecycleBatch(paths);
                }
                catch (Exception ex)
                {
                    threadError = ex;
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (threadError != null)
            {
                result.ErrorCode = -1;
                result.ErrorMessage = threadError.Message;
                result.FailedPaths = new List<string>(paths);
            }
            return result;
        }

        private static RecycleBatchResult DoRecycleBatch(IList<string> paths)
        {
            RecycleBatchResult result = new RecycleBatchResult();
            List<string> valid = new List<string>();
            for (int i = 0; i < paths.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(paths[i])) valid.Add(paths[i]);
            }
            if (valid.Count == 0) return result;

            string pathList = string.Join("\0", valid.ToArray()) + "\0\0";
            IntPtr pFrom = Marshal.StringToHGlobalUni(pathList);
            try
            {
                SHFILEOPSTRUCT operation = new SHFILEOPSTRUCT();
                operation.wFunc = NativeMethods.FO_DELETE;
                operation.pFrom = pFrom;
                operation.pTo = IntPtr.Zero;
                operation.fFlags = (ushort)(NativeMethods.FOF_ALLOWUNDO | NativeMethods.FOF_NOCONFIRMATION |
                                           NativeMethods.FOF_SILENT | NativeMethods.FOF_NOERRORUI);
                int rc = NativeMethods.SHFileOperation(ref operation);
                result.ErrorCode = rc;
                if (rc != 0)
                {
                    result.ErrorMessage = "Shell 移入回收站返回错误码 " + rc + "。";
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pFrom);
            }
            for (int i = 0; i < valid.Count; i++)
            {
                if (File.Exists(valid[i]) || Directory.Exists(valid[i]))
                {
                    result.FailedPaths.Add(valid[i]);
                }
            }
            return result;
        }
    }
}

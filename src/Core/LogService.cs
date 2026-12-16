using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DiskCleaner.Core
{
    public class LogService
    {
        private readonly object _sync = new object();
        private readonly string _directory;

        public LogService(string customDirectory)
        {
            _directory = customDirectory;
        }

        public string DirectoryPath
        {
            get { return _directory; }
        }

        public string LastError { get; private set; }

        public string GetLogFilePath(DateTime date)
        {
            return Path.Combine(_directory, "actions-" + date.ToString("yyyyMMdd") + ".log");
        }

        public void Write(string operation, string target, long bytes, string result, string detail)
        {
            try
            {
                lock (_sync)
                {
                    if (!System.IO.Directory.Exists(_directory)) System.IO.Directory.CreateDirectory(_directory);
                    string file = GetLogFilePath(DateTime.Now);
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" +
                                  Clean(operation) + "\t" + Clean(result) + "\t" + bytes + "\t" +
                                  Clean(target) + "\t" + Clean(detail) + Environment.NewLine;
                    if (!File.Exists(file))
                    {
                        string header = "# 时间\t操作\t结果\t字节\t路径\t说明" + Environment.NewLine;
                        File.AppendAllText(file, header, new UTF8Encoding(false));
                    }
                    File.AppendAllText(file, line, new UTF8Encoding(false));
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
        }

        public string ReadRecentLines(int maxLines)
        {
            try
            {
                if (!System.IO.Directory.Exists(_directory)) return string.Empty;
                string[] files = System.IO.Directory.GetFiles(_directory, "actions-*.log");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                Array.Reverse(files);
                List<string> lines = new List<string>();
                for (int f = 0; f < files.Length && lines.Count < maxLines; f++)
                {
                    string[] fileLines;
                    try { fileLines = File.ReadAllLines(files[f], new UTF8Encoding(false)); }
                    catch { continue; }
                    for (int i = fileLines.Length - 1; i >= 0 && lines.Count < maxLines; i--)
                    {
                        string line = fileLines[i];
                        if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
                        lines.Add(line);
                    }
                }
                return string.Join(Environment.NewLine, lines.ToArray());
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return string.Empty;
            }
        }

        private static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}

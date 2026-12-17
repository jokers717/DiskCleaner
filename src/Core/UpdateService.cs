using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DiskCleaner.Core
{
    public sealed class UpdatePackageInfo
    {
        public Version Version { get; set; }
        public string VersionText { get; set; }
        public string PackageUrl { get; set; }
        public string ResolvedPackageSource { get; set; }
        public string Sha256 { get; set; }
        public string ExeName { get; set; }
        public string Notes { get; set; }
        public string ManifestLocation { get; set; }
        public bool IsNewer { get; set; }
        public string SourceType { get; set; }
        public string SourceId { get; set; }
        public string SourceName { get; set; }
        public string SourceLink { get; set; }
        public bool DownloadAvailable { get; set; }
        public string DownloadUnavailableReason { get; set; }
        public bool AllowUnverifiedPackage { get; set; }
        public string DownloadUserAgent { get; set; }
        public string DownloadReferer { get; set; }
        public string DownloadCookie { get; set; }
    }

    public static class UpdateService
    {
        public const string DefaultManifestName = "update.json";

        public static string ResolveManifestSource(string source, string appDirectory)
        {
            if (string.IsNullOrEmpty(appDirectory)) throw new ArgumentException("没有程序目录。", "appDirectory");
            string value = (source ?? string.Empty).Trim().Trim('"');
            if (value.Length == 0) value = DefaultManifestName;
            if (IsHttpUrl(value) || IsFileUri(value)) return value;
            if (Path.IsPathRooted(value)) return Path.GetFullPath(value);
            return Path.GetFullPath(Path.Combine(appDirectory, value));
        }

        public static UpdatePackageInfo CheckForUpdate(string source, Version currentVersion, string appDirectory)
        {
            if (currentVersion == null) throw new ArgumentNullException("currentVersion");
            string location = ResolveManifestSource(source, appDirectory);
            string json = ReadManifest(location);
            UpdatePackageInfo info = ParseManifest(json, location);
            info.IsNewer = info.Version > NormalizeVersion(currentVersion);
            if (info.IsNewer)
            {
                if (string.IsNullOrEmpty(info.PackageUrl))
                {
                    throw new InvalidDataException("更新清单缺少 packageUrl 字段。");
                }
                if (!Regex.IsMatch(info.Sha256 ?? string.Empty, "^[0-9a-fA-F]{64}$"))
                {
                    throw new InvalidDataException("更新清单的 sha256 字段无效，必须是 64 位十六进制字符串。");
                }
                info.ResolvedPackageSource = ResolvePackageSource(info.PackageUrl, location);
            }
            info.DownloadAvailable = true;
            return info;
        }

        public static UpdatePackageInfo ParseManifest(string json, string manifestLocation)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("更新清单为空。");
            string versionText = ReadJsonString(json, "version");
            if (string.IsNullOrEmpty(versionText)) throw new InvalidDataException("更新清单缺少 version 字段。");
            UpdatePackageInfo info = new UpdatePackageInfo();
            info.Version = ParseVersion(versionText);
            info.VersionText = VersionLabel(info.Version);
            info.PackageUrl = ReadJsonString(json, "packageUrl");
            if (info.PackageUrl == null) info.PackageUrl = ReadJsonString(json, "url");
            if (info.PackageUrl == null) info.PackageUrl = string.Empty;
            info.Sha256 = (ReadJsonString(json, "sha256") ?? string.Empty).Trim();
            info.ExeName = ReadJsonString(json, "exeName");
            if (string.IsNullOrEmpty(info.ExeName))
            {
                info.ExeName = "磁盘清理器-v" + info.VersionText + ".exe";
            }
            if (!IsSafeExeName(info.ExeName))
            {
                throw new InvalidDataException("更新清单的 exeName 无效。");
            }
            info.Notes = ReadJsonString(json, "notes");
            if (info.Notes == null) info.Notes = string.Empty;
            info.ManifestLocation = manifestLocation;
            return info;
        }

        public static Version ParseVersion(string text)
        {
            string value = (text ?? string.Empty).Trim();
            if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase)) value = value.Substring(1);
            Version parsed;
            if (!Version.TryParse(value, out parsed))
            {
                throw new InvalidDataException("无效的版本号：" + text);
            }
            return NormalizeVersion(parsed);
        }

        public static string VersionLabel(Version version)
        {
            if (version == null) return string.Empty;
            int build = version.Build < 0 ? 0 : version.Build;
            if (version.Revision > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.{3}", version.Major, version.Minor, build, version.Revision);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", version.Major, version.Minor, build);
        }

        public static string ResolvePackageSource(string packageUrl, string manifestLocation)
        {
            string value = (packageUrl ?? string.Empty).Trim().Trim('"');
            if (value.Length == 0) return string.Empty;
            if (IsHttpUrl(value) || IsFileUri(value)) return value;
            if (Path.IsPathRooted(value)) return Path.GetFullPath(value);
            if (IsHttpUrl(manifestLocation))
            {
                return new Uri(new Uri(manifestLocation), value).ToString();
            }
            string baseDirectory;
            if (IsFileUri(manifestLocation))
            {
                baseDirectory = Path.GetDirectoryName(new Uri(manifestLocation).LocalPath);
            }
            else
            {
                baseDirectory = Path.GetDirectoryName(manifestLocation);
            }
            return Path.GetFullPath(Path.Combine(baseDirectory ?? string.Empty, value));
        }

        public static string PrepareUpdate(UpdatePackageInfo info, string appDirectory, Action<string> progress)
        {
            if (info == null) throw new ArgumentNullException("info");
            if (string.IsNullOrEmpty(info.ResolvedPackageSource)) throw new InvalidDataException("更新清单没有有效的更新包地址。");
            bool hasSha = Regex.IsMatch(info.Sha256 ?? string.Empty, "^[0-9a-fA-F]{64}$");
            if (!hasSha && (!info.AllowUnverifiedPackage || !string.IsNullOrEmpty(info.Sha256)))
            {
                throw new InvalidDataException("更新清单缺少有效的 sha256 字段。");
            }
            if (string.IsNullOrEmpty(appDirectory)) throw new ArgumentException("没有程序目录。", "appDirectory");
            string stagingDirectory = Path.Combine(appDirectory, "UpdateStaging", info.VersionText);
            if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, true);
            Directory.CreateDirectory(stagingDirectory);
            try
            {
                string packageFile = Path.Combine(stagingDirectory, "package.zip");
                Report(progress, "正在下载更新包…");
                DownloadToFile(info.ResolvedPackageSource, packageFile, info);
                if (hasSha)
                {
                    Report(progress, "正在校验更新包…");
                    string actualHash = ComputeSha256(packageFile);
                    if (!string.Equals(actualHash, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("更新包完整性校验失败。");
                    }
                }
                else
                {
                    Report(progress, "更新包未提供完整性校验信息，将检查压缩包结构。");
                }
                Report(progress, "正在解压更新包…");
                string payloadDirectory = Path.Combine(stagingDirectory, "payload");
                Directory.CreateDirectory(payloadDirectory);
                ExtractZipSafely(packageFile, payloadDirectory);
                info.ExeName = ResolvePayloadExeName(info, payloadDirectory);
                return stagingDirectory;
            }
            catch
            {
                try
                {
                    if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, true);
                }
                catch
                {
                }
                throw;
            }
        }

        public static bool LaunchApplyUpdate(UpdatePackageInfo info, string stagingDirectory, string appDirectory, int currentProcessId, out string error)
        {
            error = null;
            try
            {
                if (info == null) throw new ArgumentNullException("info");
                string payloadDirectory = Path.Combine(stagingDirectory, "payload");
                if (!File.Exists(Path.Combine(payloadDirectory, info.ExeName)))
                {
                    error = "更新包中缺少 " + info.ExeName + "。";
                    return false;
                }
                string scriptPath = Path.Combine(stagingDirectory, "apply-update.ps1");
                string logPath = Path.Combine(stagingDirectory, "apply-update.log");
                string script = BuildUpdateScript(appDirectory, payloadDirectory, info.ExeName, currentProcessId, logPath);
                File.WriteAllText(scriptPath, script, new UTF8Encoding(true));
                string powerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
                if (!File.Exists(powerShell)) powerShell = "powershell.exe";
                ProcessStartInfo start = new ProcessStartInfo();
                start.FileName = powerShell;
                start.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"";
                start.WorkingDirectory = appDirectory;
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(start);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static string ComputeSha256(string filePath)
        {
            using (FileStream stream = File.OpenRead(filePath))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        public static string DefaultExeNameForVersion(string versionText)
        {
            return "磁盘清理器-v" + (versionText ?? string.Empty) + ".exe";
        }

        /// <summary>
        /// 更新完成（或新版启动）后清理更新残留：整个 UpdateStaging 暂存目录，以及程序目录里
        /// 除当前版本之外的其他 磁盘清理器-v*.exe（连同同名 pdb）。失败只忽略，不影响程序运行。
        /// </summary>
        public static void CleanupUpdateResidue(string appDirectory, string currentExeName)
        {
            if (string.IsNullOrEmpty(appDirectory)) return;
            try
            {
                string stagingRoot = Path.Combine(appDirectory, "UpdateStaging");
                if (Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, true);
            }
            catch
            {
            }
            try
            {
                if (!Directory.Exists(appDirectory)) return;
                string[] exeFiles = Directory.GetFiles(appDirectory, "*.exe", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < exeFiles.Length; i++)
                {
                    string name = Path.GetFileName(exeFiles[i]);
                    if (string.Equals(name, currentExeName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!name.StartsWith("磁盘清理器-v", StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(exeFiles[i]); } catch { }
                    try
                    {
                        string pdb = Path.ChangeExtension(exeFiles[i], ".pdb");
                        if (File.Exists(pdb)) File.Delete(pdb);
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        public static bool TryParseVersionFromFileName(string fileName, out Version version)
        {
            version = null;
            string name = Path.GetFileName(fileName ?? string.Empty);
            if (name.Length == 0) return false;
            MatchCollection matches = Regex.Matches(name, @"(?i)(?<![0-9.])v?(\d+(?:\.\d+){1,3})(?![0-9.])");
            for (int i = 0; i < matches.Count; i++)
            {
                Version parsed;
                if (!Version.TryParse(matches[i].Groups[1].Value, out parsed)) continue;
                Version normalized = NormalizeVersion(parsed);
                if (version == null || normalized > version) version = normalized;
            }
            return version != null;
        }

        private static Version NormalizeVersion(Version version)
        {
            return new Version(
                version.Major,
                version.Minor,
                version.Build < 0 ? 0 : version.Build,
                version.Revision < 0 ? 0 : version.Revision);
        }

        private static string ReadManifest(string location)
        {
            if (IsHttpUrl(location))
            {
                EnsureTls12();
                using (WebClient client = CreateWebClient())
                {
                    return client.DownloadString(location);
                }
            }
            string path = IsFileUri(location) ? new Uri(location).LocalPath : location;
            if (!File.Exists(path)) throw new FileNotFoundException("未找到更新清单：" + path, path);
            return File.ReadAllText(path, Encoding.UTF8);
        }

        private static void DownloadToFile(string source, string destination, UpdatePackageInfo info)
        {
            if (IsHttpUrl(source))
            {
                EnsureTls12();
                if (!string.IsNullOrEmpty(info.DownloadUserAgent)
                    || !string.IsNullOrEmpty(info.DownloadReferer)
                    || !string.IsNullOrEmpty(info.DownloadCookie))
                {
                    DownloadHttpWithHeaders(source, destination, info);
                    return;
                }
                using (WebClient client = CreateWebClient())
                {
                    client.DownloadFile(source, destination);
                }
                return;
            }
            string path = IsFileUri(source) ? new Uri(source).LocalPath : source;
            if (!File.Exists(path)) throw new FileNotFoundException("未找到更新包：" + path, path);
            File.Copy(path, destination, true);
        }

        private static void DownloadHttpWithHeaders(string source, string destination, UpdatePackageInfo info)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(source);
            request.Method = "GET";
            request.Timeout = 60000;
            request.ReadWriteTimeout = 120000;
            request.AllowAutoRedirect = true;
            request.UserAgent = string.IsNullOrEmpty(info.DownloadUserAgent) ? "DiskCleaner-UpdateChecker" : info.DownloadUserAgent;
            if (!string.IsNullOrEmpty(info.DownloadReferer)) request.Referer = info.DownloadReferer;
            if (!string.IsNullOrEmpty(info.DownloadCookie)) request.Headers[HttpRequestHeader.Cookie] = info.DownloadCookie;
            using (WebResponse response = request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = File.Create(destination))
            {
                if (input == null) throw new IOException("下载响应没有内容。");
                input.CopyTo(output);
            }
        }

        private static string ResolvePayloadExeName(UpdatePackageInfo info, string payloadDirectory)
        {
            if (!string.IsNullOrEmpty(info.ExeName) && File.Exists(Path.Combine(payloadDirectory, info.ExeName)))
            {
                return info.ExeName;
            }
            string preferredSuffix = "-v" + (info.VersionText ?? string.Empty) + ".exe";
            string[] files = Directory.GetFiles(payloadDirectory, "*.exe", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                if (Path.GetFileName(files[i]).EndsWith(preferredSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    return Path.GetFileName(files[i]);
                }
            }
            if (files.Length == 1) return Path.GetFileName(files[0]);
            throw new InvalidDataException("更新包中没有找到 " + info.ExeName + "。");
        }

        private static WebClient CreateWebClient()
        {
            WebClient client = new WebClient();
            client.Encoding = Encoding.UTF8;
            client.Headers[HttpRequestHeader.UserAgent] = "DiskCleaner-UpdateChecker";
            return client;
        }

        internal static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }
        }

        private static void ExtractZipSafely(string zipPath, string destinationDirectory)
        {
            string root = Path.GetFullPath(destinationDirectory);
            if (!root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) root += Path.DirectorySeparatorChar;
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                    relative = relative.TrimStart(Path.DirectorySeparatorChar);
                    if (relative.Length == 0) continue;
                    string destination = Path.GetFullPath(Path.Combine(root, relative));
                    if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("更新包包含非法路径。");
                    }
                    bool isDirectory = entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal);
                    if (isDirectory)
                    {
                        Directory.CreateDirectory(destination);
                    }
                    else
                    {
                        string directory = Path.GetDirectoryName(destination);
                        if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                        entry.ExtractToFile(destination, true);
                    }
                }
            }
        }

        private static void Report(Action<string> progress, string message)
        {
            if (progress != null) progress(message);
        }

        private static string ReadJsonString(string json, string name)
        {
            Regex regex = new Regex("\"" + Regex.Escape(name) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline);
            Match match = regex.Match(json);
            if (!match.Success) return null;
            return UnescapeJson(match.Groups[1].Value);
        }

        private static string UnescapeJson(string value)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c != '\\' || i + 1 >= value.Length)
                {
                    builder.Append(c);
                    continue;
                }
                i++;
                char escaped = value[i];
                switch (escaped)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (i + 4 < value.Length)
                        {
                            int code;
                            if (int.TryParse(value.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            {
                                builder.Append((char)code);
                                i += 4;
                            }
                            else
                            {
                                builder.Append('u');
                            }
                        }
                        else
                        {
                            builder.Append('u');
                        }
                        break;
                    default: builder.Append(escaped); break;
                }
            }
            return builder.ToString();
        }

        private static bool IsSafeExeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (!string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal)) return false;
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsHttpUrl(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        private static bool IsFileUri(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.IsFile;
        }

        private static string QuotePowerShell(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }

        private static string BuildUpdateScript(string appDirectory, string payloadDirectory, string exeName, int processId, string logPath)
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("$ErrorActionPreference = 'Stop'");
            builder.AppendLine("$appDir = " + QuotePowerShell(appDirectory));
            builder.AppendLine("$payloadDir = " + QuotePowerShell(payloadDirectory));
            builder.AppendLine("$exeName = " + QuotePowerShell(exeName));
            builder.AppendLine("$processId = " + processId.ToString(CultureInfo.InvariantCulture));
            builder.AppendLine("$logPath = " + QuotePowerShell(logPath));
            builder.AppendLine("$stagingDir = Split-Path $payloadDir -Parent");
            builder.AppendLine("$stagingRoot = Split-Path $stagingDir -Parent");
            builder.AppendLine("try {");
            builder.AppendLine("    $deadline = (Get-Date).AddSeconds(90)");
            builder.AppendLine("    while ((Get-Process -Id $processId -ErrorAction SilentlyContinue) -and ((Get-Date) -lt $deadline)) { Start-Sleep -Milliseconds 300 }");
            builder.AppendLine("    Start-Sleep -Milliseconds 700");
            builder.AppendLine("    & robocopy $payloadDir $appDir /E /R:2 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null");
            builder.AppendLine("    if ($LASTEXITCODE -ge 8) { throw ('robocopy exit code ' + $LASTEXITCODE) }");
            builder.AppendLine("    Remove-Item -LiteralPath (Join-Path (Split-Path $payloadDir -Parent) 'package.zip') -Force -ErrorAction SilentlyContinue");
            builder.AppendLine("    Get-ChildItem -LiteralPath $appDir -Filter '磁盘清理器-v*.exe' -File | Where-Object { $_.Name -ne $exeName } | ForEach-Object { try { $oldPdb = [IO.Path]::ChangeExtension($_.FullName, '.pdb'); if (Test-Path -LiteralPath $oldPdb) { Remove-Item -LiteralPath $oldPdb -Force -ErrorAction SilentlyContinue }; Remove-Item -LiteralPath $_.FullName -Force -ErrorAction Stop } catch { } }");
            builder.AppendLine("    Start-Process -FilePath (Join-Path $appDir $exeName) -WorkingDirectory $appDir");
            builder.AppendLine("    Add-Content -LiteralPath $logPath -Value ('OK ' + (Get-Date).ToString('s'))");
            builder.AppendLine("} catch {");
            builder.AppendLine("    Add-Content -LiteralPath $logPath -Value ('FAILED ' + $_.Exception.Message)");
            builder.AppendLine("} finally {");
            builder.AppendLine("    try { if (Test-Path -LiteralPath $stagingRoot) { Remove-Item -LiteralPath $stagingRoot -Recurse -Force -ErrorAction SilentlyContinue } } catch { }");
            builder.AppendLine("}");
            return builder.ToString();
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DiskCleaner.Core
{
    public sealed class UpdateSourceDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public string Url { get; set; }
        public string AssetPattern { get; set; }
        public string Notes { get; set; }
        public bool Enabled { get; set; }
        public bool IsDefault { get; set; }

        public string TypeLabel
        {
            get
            {
                if (Type == "quark_share") return "夸克网盘";
                if (Type == "github_release") return "GitHub Releases";
                if (Type == "direct_zip") return "直链更新包";
                if (Type == "manifest") return "更新清单";
                return Type ?? "更新源";
            }
        }
    }

    public sealed class UpdateCheckResult
    {
        public UpdatePackageInfo Package { get; set; }
        public UpdateSourceDefinition Source { get; set; }
        public string Input { get; set; }
    }

    internal static class UpdateJson
    {
        public static object Deserialize(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer.DeserializeObject(json);
        }

        public static IDictionary<string, object> AsDictionary(object value)
        {
            return value as IDictionary<string, object>;
        }

        public static string GetString(IDictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return string.Empty;
            return Convert.ToString(dict[key], CultureInfo.InvariantCulture) ?? string.Empty;
        }

        public static bool GetBool(IDictionary<string, object> dict, string key, bool defaultValue)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return defaultValue;
            object value = dict[key];
            if (value is bool) return (bool)value;
            bool parsed;
            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) ? parsed : defaultValue;
        }

        public static int GetInt(IDictionary<string, object> dict, string key, int defaultValue)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return defaultValue;
            try { return Convert.ToInt32(dict[key], CultureInfo.InvariantCulture); }
            catch { return defaultValue; }
        }

        public static long GetLong(IDictionary<string, object> dict, string key, long defaultValue)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return defaultValue;
            try { return Convert.ToInt64(dict[key], CultureInfo.InvariantCulture); }
            catch { return defaultValue; }
        }

        public static object GetValue(IDictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key)) return null;
            return dict[key];
        }
    }

    public static class UpdateSourceCatalog
    {
        public const string FileName = "update-sources.json";
        public const string DefaultGitHubRepositoryUrl = "https://github.com/jokers717/DiskCleaner";

        public static List<UpdateSourceDefinition> Load(string appDirectory, out string error)
        {
            error = null;
            string baseDir = string.IsNullOrEmpty(appDirectory) ? AppDomain.CurrentDomain.BaseDirectory : appDirectory;
            string path = Path.Combine(baseDir, FileName);
            if (!File.Exists(path))
            {
                return CreateFallback();
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                List<UpdateSourceDefinition> sources = Parse(json);
                if (sources.Count == 0) throw new InvalidDataException("没有配置任何更新源。");
                return sources;
            }
            catch (Exception ex)
            {
                error = "读取 " + FileName + " 失败，已使用内置更新源：" + ex.Message;
                return CreateFallback();
            }
        }

        public static List<UpdateSourceDefinition> CreateFallback()
        {
            List<UpdateSourceDefinition> sources = new List<UpdateSourceDefinition>();
            sources.Add(new UpdateSourceDefinition
            {
                Id = "github-release",
                Name = "GitHub Releases",
                Type = "github_release",
                Url = DefaultGitHubRepositoryUrl,
                AssetPattern = "*.zip",
                Enabled = true,
                IsDefault = true,
                Notes = "从 GitHub 仓库的最新 Release 中获取更新包。"
            });
            sources.Add(new UpdateSourceDefinition
            {
                Id = "quark-main",
                Name = "夸克网盘",
                Type = "quark_share",
                Url = QuarkShareClient.DefaultShareUrl,
                AssetPattern = "*.zip",
                Enabled = true,
                IsDefault = false,
                Notes = "备用更新源：从夸克分享中读取最新版本的 zip 更新包。"
            });
            return sources;
        }

        public static List<UpdateSourceDefinition> Parse(string json)
        {
            IDictionary<string, object> root = UpdateJson.AsDictionary(UpdateJson.Deserialize(json));
            if (root == null) throw new InvalidDataException("更新源配置格式不正确。");
            object rawSources = UpdateJson.GetValue(root, "sources");
            IEnumerable list = rawSources as IEnumerable;
            if (list == null) throw new InvalidDataException("更新源配置缺少 sources 数组。");
            List<UpdateSourceDefinition> result = new List<UpdateSourceDefinition>();
            foreach (object item in list)
            {
                IDictionary<string, object> dict = item as IDictionary<string, object>;
                if (dict == null) continue;
                UpdateSourceDefinition source = new UpdateSourceDefinition();
                source.Id = UpdateJson.GetString(dict, "id").Trim();
                source.Name = UpdateJson.GetString(dict, "name").Trim();
                source.Type = NormalizeType(UpdateJson.GetString(dict, "type"));
                source.Url = UpdateJson.GetString(dict, "url").Trim();
                source.AssetPattern = UpdateJson.GetString(dict, "assetPattern").Trim();
                source.Notes = UpdateJson.GetString(dict, "notes").Trim();
                source.Enabled = UpdateJson.GetBool(dict, "enabled", true);
                source.IsDefault = UpdateJson.GetBool(dict, "isDefault", false);
                if (source.Id.Length == 0) source.Id = source.Type + "-" + (result.Count + 1).ToString(CultureInfo.InvariantCulture);
                if (source.Name.Length == 0) source.Name = source.Type;
                if (source.Url.Length == 0) continue;
                if (source.Type == "quark_share" && source.AssetPattern.Length == 0) source.AssetPattern = "*.zip";
                if (source.Type == "github_release" && source.AssetPattern.Length == 0) source.AssetPattern = "*.zip";
                result.Add(source);
            }
            return result;
        }

        public static UpdateSourceDefinition FindByInput(List<UpdateSourceDefinition> sources, string input)
        {
            if (sources == null || string.IsNullOrEmpty(input)) return null;
            string value = input.Trim();
            for (int i = 0; i < sources.Count; i++)
            {
                if (!sources[i].Enabled) continue;
                if (string.Equals(sources[i].Id, value, StringComparison.OrdinalIgnoreCase)) return sources[i];
                if (string.Equals((sources[i].Url ?? string.Empty).Trim(), value, StringComparison.OrdinalIgnoreCase)) return sources[i];
            }
            return null;
        }

        public static UpdateSourceDefinition FindDefault(List<UpdateSourceDefinition> sources)
        {
            if (sources == null) return null;
            UpdateSourceDefinition first = null;
            for (int i = 0; i < sources.Count; i++)
            {
                if (!sources[i].Enabled) continue;
                if (sources[i].IsDefault) return sources[i];
                if (first == null) first = sources[i];
            }
            return first;
        }

        public static UpdateSourceDefinition FindEnabledByType(List<UpdateSourceDefinition> sources, string type)
        {
            if (sources == null) return null;
            string normalized = NormalizeType(type);
            for (int i = 0; i < sources.Count; i++)
            {
                if (!sources[i].Enabled) continue;
                if (string.Equals(sources[i].Type, normalized, StringComparison.OrdinalIgnoreCase)) return sources[i];
            }
            return null;
        }

        public static string NormalizeType(string type)
        {
            string value = (type ?? string.Empty).Trim().ToLowerInvariant();
            if (value == "quark" || value == "quark_pan" || value == "quark_share") return "quark_share";
            if (value == "github" || value == "github_releases" || value == "github_release") return "github_release";
            if (value == "zip" || value == "direct" || value == "direct_zip") return "direct_zip";
            if (value == "manifest" || value == "json" || value == "update_json") return "manifest";
            return value.Length == 0 ? "manifest" : value;
        }
    }

    public static class UpdateSourceResolver
    {
        public static UpdateCheckResult Check(string input, Version currentVersion, string appDirectory)
        {
            string error;
            List<UpdateSourceDefinition> catalog = UpdateSourceCatalog.Load(appDirectory, out error);
            return Check(input, currentVersion, appDirectory, catalog);
        }

        public static UpdateCheckResult Check(string input, Version currentVersion, string appDirectory, List<UpdateSourceDefinition> catalog)
        {
            if (currentVersion == null) throw new ArgumentNullException("currentVersion");
            string value = (input ?? string.Empty).Trim().Trim('"');
            UpdateSourceDefinition source = null;
            if (value.Length == 0)
            {
                source = UpdateSourceCatalog.FindDefault(catalog);
                if (source == null) throw new InvalidOperationException("没有可用的更新地址。");
            }
            else
            {
                source = UpdateSourceCatalog.FindByInput(catalog, value);
                if (source == null) source = InferSource(value);
            }

            UpdateCheckResult result = new UpdateCheckResult();
            result.Source = source;
            result.Input = value;
            UpdatePackageInfo package;
            if (source.Type == "quark_share")
            {
                package = QuarkShareClient.ResolveLatest(source.Url, source.AssetPattern);
                package.SourceLink = source.Url;
            }
            else if (source.Type == "github_release")
            {
                package = GitHubReleaseClient.ResolveLatest(source.Url, source.AssetPattern);
                package.SourceLink = package.SourceLink ?? source.Url;
            }
            else if (source.Type == "direct_zip")
            {
                string resolved = ResolveLocalOrUrl(source.Url, appDirectory);
                Version version;
                if (!UpdateService.TryParseVersionFromFileName(source.Url, out version))
                {
                    throw new InvalidDataException("无法从更新包文件名识别版本号，请使用包含版本号的文件名（例如 磁盘清理器-v0.4.0-win.zip）。");
                }
                package = new UpdatePackageInfo();
                package.Version = version;
                package.VersionText = UpdateService.VersionLabel(version);
                package.PackageUrl = resolved;
                package.ResolvedPackageSource = resolved;
                package.Sha256 = string.Empty;
                package.AllowUnverifiedPackage = true;
                package.ExeName = UpdateService.DefaultExeNameForVersion(package.VersionText);
                package.Notes = "更新包：" + Path.GetFileName(source.Url);
                package.SourceLink = source.Url;
                package.DownloadAvailable = true;
                package.ManifestLocation = resolved;
            }
            else if (source.Type == "manifest")
            {
                package = UpdateService.CheckForUpdate(source.Url, currentVersion, appDirectory);
                package.SourceLink = package.ManifestLocation ?? source.Url;
                package.DownloadAvailable = true;
            }
            else
            {
                throw new InvalidDataException("更新地址格式不受支持。");
            }

            package.SourceType = source.Type;
            package.SourceId = source.Id;
            package.SourceName = source.Name;
            if (string.IsNullOrEmpty(package.SourceLink)) package.SourceLink = source.Url;
            if (package.Version == null)
            {
                throw new InvalidDataException("更新信息中没有有效版本号。");
            }
            if (package.VersionText == null) package.VersionText = UpdateService.VersionLabel(package.Version);
            package.IsNewer = NormalizeVersion(package.Version) > NormalizeVersion(currentVersion);
            result.Package = package;
            return result;
        }

        public static UpdateSourceDefinition InferSource(string input)
        {
            string value = (input ?? string.Empty).Trim();
            if (Regex.IsMatch(value, @"(?i)^https?://pan\.quark\.cn/s/[a-z0-9]+"))
            {
                return new UpdateSourceDefinition { Id = "pasted-quark", Name = "夸克网盘分享", Type = "quark_share", Url = value, AssetPattern = "*.zip", Enabled = true };
            }
            if (Regex.IsMatch(value, @"(?i)github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+") || Regex.IsMatch(value, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$"))
            {
                return new UpdateSourceDefinition { Id = "pasted-github", Name = "GitHub Releases", Type = "github_release", Url = value, AssetPattern = "*.zip", Enabled = true };
            }
            string path = value;
            int query = path.IndexOf('?');
            if (query >= 0) path = path.Substring(0, query);
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return new UpdateSourceDefinition { Id = "pasted-zip", Name = "直链更新包", Type = "direct_zip", Url = value, AssetPattern = "*.zip", Enabled = true };
            }
            return new UpdateSourceDefinition { Id = "pasted-manifest", Name = "更新清单", Type = "manifest", Url = value, AssetPattern = "*.zip", Enabled = true };
        }

        private static string ResolveLocalOrUrl(string value, string appDirectory)
        {
            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return value;
            if (value.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) return new Uri(value).LocalPath;
            if (Path.IsPathRooted(value)) return value;
            string baseDir = string.IsNullOrEmpty(appDirectory) ? AppDomain.CurrentDomain.BaseDirectory : appDirectory;
            return Path.GetFullPath(Path.Combine(baseDir, value));
        }

        public static Version NormalizeVersion(Version version)
        {
            int major = Math.Max(0, version.Major);
            int minor = Math.Max(0, version.Minor);
            int build = version.Build < 0 ? 0 : version.Build;
            int revision = version.Revision < 0 ? 0 : version.Revision;
            return new Version(major, minor, build, revision);
        }
    }

    public static class GitHubReleaseClient
    {
        private const string UserAgent = "DiskCleaner-UpdateChecker";

        public static UpdatePackageInfo ResolveLatest(string url, string assetPattern)
        {
            string owner;
            string repo;
            string tag = null;
            Match repoMatch = Regex.Match(url ?? string.Empty, @"(?i)github\.com/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+)");
            if (repoMatch.Success)
            {
                owner = repoMatch.Groups[1].Value;
                repo = repoMatch.Groups[2].Value;
                Match tagMatch = Regex.Match(url, @"(?i)/releases/tag/([^/?#]+)");
                if (tagMatch.Success) tag = Uri.UnescapeDataString(tagMatch.Groups[1].Value);
            }
            else
            {
                Match shortMatch = Regex.Match((url ?? string.Empty).Trim(), @"^([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+)$");
                if (!shortMatch.Success) throw new InvalidDataException("无法识别 GitHub 仓库地址：" + url);
                owner = shortMatch.Groups[1].Value;
                repo = shortMatch.Groups[2].Value;
            }
            string api = "https://api.github.com/repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(repo) + "/releases/latest";
            if (!string.IsNullOrEmpty(tag))
                api = "https://api.github.com/repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(repo) + "/releases/tags/" + Uri.EscapeDataString(tag);
            string json;
            try
            {
                UpdateService.EnsureTls12();
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(api);
                request.Method = "GET";
                request.UserAgent = UserAgent;
                request.Accept = "application/vnd.github+json";
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    json = reader.ReadToEnd();
            }
            catch (WebException ex)
            {
                string detail = ex.Message;
                if (ex.Response != null)
                {
                    try
                    {
                        using (StreamReader reader = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8))
                        {
                            IDictionary<string, object> errorRoot = UpdateJson.AsDictionary(UpdateJson.Deserialize(reader.ReadToEnd()));
                            string apiMessage = UpdateJson.GetString(errorRoot, "message");
                            if (apiMessage.Length > 0) detail = apiMessage;
                        }
                    }
                    catch { }
                }
                throw new InvalidOperationException("读取 GitHub Releases 失败：" + detail);
            }
            IDictionary<string, object> root = UpdateJson.AsDictionary(UpdateJson.Deserialize(json));
            if (root == null) throw new InvalidDataException("GitHub Releases 返回格式不正确。");
            string tagName = UpdateJson.GetString(root, "tag_name");
            string releaseUrl = UpdateJson.GetString(root, "html_url");
            string notes = UpdateJson.GetString(root, "body");
            string pattern = string.IsNullOrEmpty(assetPattern) ? "*.zip" : assetPattern;
            IEnumerable assets = UpdateJson.GetValue(root, "assets") as IEnumerable;
            string downloadUrl = null;
            string assetName = null;
            string sha256 = null;
            List<string> assetNames = new List<string>();
            if (assets != null)
            {
                foreach (object item in assets)
                {
                    IDictionary<string, object> asset = item as IDictionary<string, object>;
                    if (asset == null) continue;
                    string name = UpdateJson.GetString(asset, "name");
                    assetNames.Add(name);
                    if (downloadUrl != null) continue;
                    if (!Wildcard.IsMatch(name, pattern)) continue;
                    downloadUrl = UpdateJson.GetString(asset, "browser_download_url");
                    assetName = name;
                    string digest = UpdateJson.GetString(asset, "digest");
                    if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha256 = digest.Substring(7);
                }
            }
            if (string.IsNullOrEmpty(downloadUrl))
            {
                throw new InvalidDataException("GitHub Release 中没有匹配“" + pattern + "”的更新包。现有附件：" + (assetNames.Count == 0 ? "无" : string.Join("、", assetNames.ToArray())));
            }
            Version version;
            if (!UpdateService.TryParseVersionFromFileName(tagName, out version)
                && !UpdateService.TryParseVersionFromFileName(assetName, out version))
            {
                throw new InvalidDataException("无法从 GitHub Release 的 tag 或附件名识别版本号。");
            }
            UpdatePackageInfo package = new UpdatePackageInfo();
            package.Version = version;
            package.VersionText = UpdateService.VersionLabel(version);
            package.PackageUrl = downloadUrl;
            package.ResolvedPackageSource = downloadUrl;
            package.Sha256 = sha256 ?? string.Empty;
            package.AllowUnverifiedPackage = string.IsNullOrEmpty(sha256);
            package.ExeName = UpdateService.DefaultExeNameForVersion(package.VersionText);
            package.Notes = notes;
            package.SourceLink = string.IsNullOrEmpty(releaseUrl) ? repoMatchSuccess(url, owner, repo) : releaseUrl;
            package.ManifestLocation = api;
            package.DownloadAvailable = true;
            return package;
        }

        private static string repoMatchSuccess(string url, string owner, string repo)
        {
            return "https://github.com/" + owner + "/" + repo + "/releases";
        }
    }

    public static class UpdateCheckSelection
    {
        public static UpdateCheckResult SelectBest(IList<UpdateCheckResult> results, string preferredInput)
        {
            if (results == null) return null;
            string preferred = (preferredInput ?? string.Empty).Trim();
            UpdateCheckResult best = null;
            Version bestVersion = null;
            bool bestPreferred = false;
            for (int i = 0; i < results.Count; i++)
            {
                UpdateCheckResult candidate = results[i];
                if (candidate == null || candidate.Package == null || !candidate.Package.IsNewer) continue;
                Version version = UpdateSourceResolver.NormalizeVersion(candidate.Package.Version);
                bool isPreferred = IsPreferred(candidate, preferred);
                if (best == null
                    || version > bestVersion
                    || (version == bestVersion && isPreferred && !bestPreferred))
                {
                    best = candidate;
                    bestVersion = version;
                    bestPreferred = isPreferred;
                }
            }
            return best;
        }

        public static bool IsPreferred(UpdateCheckResult result, string preferredInput)
        {
            if (result == null) return false;
            string preferred = (preferredInput ?? string.Empty).Trim();
            if (preferred.Length == 0) return false;
            UpdateSourceDefinition source = result.Source;
            if (source != null)
            {
                if (string.Equals((source.Id ?? string.Empty).Trim(), preferred, StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals((source.Url ?? string.Empty).Trim(), preferred, StringComparison.OrdinalIgnoreCase)) return true;
            }
            if (string.Equals((result.Input ?? string.Empty).Trim(), preferred, StringComparison.OrdinalIgnoreCase)) return true;
            if (result.Package != null)
            {
                if (string.Equals((result.Package.SourceId ?? string.Empty).Trim(), preferred, StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals((result.Package.SourceLink ?? string.Empty).Trim(), preferred, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }

    internal static class Wildcard
    {
        public static bool IsMatch(string text, string pattern)
        {
            if (string.IsNullOrEmpty(pattern) || pattern == "*") return true;
            string regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return Regex.IsMatch(text ?? string.Empty, regex, RegexOptions.IgnoreCase);
        }
    }
}

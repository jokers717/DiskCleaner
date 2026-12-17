using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DiskCleaner.Core
{
    public static class QuarkShareClient
    {
        public const string DefaultShareUrl = "https://pan.quark.cn/s/f812c106b17f";
        private const string ApiUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) quark-cloud-drive/2.5.20 Chrome/100.0.4896.160 Electron/18.3.5.4-b478491100 Safari/537.36 Channel/ucpro";
        private const string BrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        private static readonly string[] ApiBases = new string[]
        {
            "https://drive-pc.quark.cn/1/clouddrive",
            "https://drive-h.quark.cn/1/clouddrive"
        };
        private static readonly string[] UserAgents = new string[] { ApiUserAgent, BrowserUserAgent };

        private sealed class QuarkFile
        {
            public string Name;
            public string Fid;
            public string ShareFidToken;
            public long Size;
            public Version Version;
        }

        private sealed class HttpResponse
        {
            public int Status;
            public string Body;
        }

        public static string ExtractShareId(string shareUrl)
        {
            Match match = Regex.Match(shareUrl ?? string.Empty, @"(?i)pan\.quark\.cn/s/([A-Za-z0-9]+)");
            if (match.Success) return match.Groups[1].Value;
            Match raw = Regex.Match((shareUrl ?? string.Empty).Trim(), @"^[A-Za-z0-9]{6,}$");
            if (raw.Success) return raw.Value;
            throw new InvalidDataException("更新链接格式不正确。");
        }

        public static UpdatePackageInfo ResolveLatest(string shareUrl, string assetPattern)
        {
            string pwdId = ExtractShareId(shareUrl);
            string canonicalUrl = "https://pan.quark.cn/s/" + pwdId;
            string pattern = string.IsNullOrEmpty(assetPattern) ? "*.zip" : assetPattern;
            CookieContainer cookies = new CookieContainer();
            string pageWarmError;
            WarmSharePage(canonicalUrl, cookies, out pageWarmError);

            string stoken = null;
            string apiBase = null;
            string userAgent = null;
            string lastError = null;
            string tokenBody = "{\"pwd_id\":\"" + EscapeJson(pwdId) + "\",\"passcode\":\"\",\"support_visit_limit_private_share\":true}";
            for (int b = 0; b < ApiBases.Length && stoken == null; b++)
            {
                for (int u = 0; u < UserAgents.Length && stoken == null; u++)
                {
                    string tokenUrl = ApiBases[b] + "/share/sharepage/token?pr=ucpro&fr=pc";
                    HttpResponse response = Send(tokenUrl, "POST", tokenBody, UserAgents[u], canonicalUrl, cookies);
                    string error;
                    string token = ParseToken(response.Body, out error);
                    if (token.Length > 0)
                    {
                        stoken = token;
                        apiBase = ApiBases[b];
                        userAgent = UserAgents[u];
                    }
                    else if (error.Length > 0)
                    {
                        lastError = error;
                    }
                }
            }
            if (stoken == null)
            {
                throw new InvalidOperationException("读取夸克分享失败，请检查网络连接后重试。");
            }

            List<QuarkFile> files = null;
            string listError = null;
            string preferredBase = apiBase;
            string preferredUa = userAgent;
            List<string> tryBases = OrderBases(preferredBase);
            for (int b = 0; b < tryBases.Count && files == null; b++)
            {
                for (int u = 0; u < UserAgents.Length && files == null; u++)
                {
                    try
                    {
                        List<QuarkFile> found = new List<QuarkFile>();
                        ListDirectory(tryBases[b], UserAgents[u], cookies, canonicalUrl, pwdId, stoken, "0", pattern, found, 0);
                        files = found;
                    }
                    catch (Exception ex)
                    {
                        listError = ex.Message;
                    }
                }
            }
            if (files == null)
            {
                throw new InvalidOperationException("读取夸克分享目录失败，请稍后重试。");
            }

            QuarkFile best = null;
            for (int i = 0; i < files.Count; i++)
            {
                if (files[i].Version == null) continue;
                if (best == null || files[i].Version > best.Version
                    || (files[i].Version == best.Version && files[i].Size > best.Size))
                {
                    best = files[i];
                }
            }
            if (best == null)
            {
                throw new InvalidDataException("夸克分享中没有找到可用的更新包。");
            }

            UpdatePackageInfo package = new UpdatePackageInfo();
            package.Version = best.Version;
            package.VersionText = UpdateService.VersionLabel(best.Version);
            package.ExeName = UpdateService.DefaultExeNameForVersion(package.VersionText);
            package.Sha256 = string.Empty;
            package.AllowUnverifiedPackage = true;
            package.ManifestLocation = canonicalUrl;
            package.SourceLink = canonicalUrl;
            package.Notes = "夸克网盘分享中的最新更新包：" + best.Name + "（" + FormatSize(best.Size) + "）";

            string downloadUrl = null;
            string downloadError = null;
            string downloadBody = "{\"fids\":[\"" + EscapeJson(best.Fid) + "\"],\"fids_token\":[\""
                + EscapeJson(best.ShareFidToken) + "\"],\"pwd_id\":\"" + EscapeJson(pwdId) + "\",\"stoken\":\""
                + EscapeJson(stoken) + "\",\"speedup_session\":false,\"token\":false}";
            for (int b = 0; b < tryBases.Count && downloadUrl == null; b++)
            {
                string downloadApi = tryBases[b] + "/share/sharepage/download?pr=ucpro&fr=pc&uc_param_str=";
                HttpResponse response = Send(downloadApi, "POST", downloadBody, preferredUa, canonicalUrl, cookies);
                string error;
                string url = ParseDownloadUrl(response.Body, out error);
                if (url.Length > 0) downloadUrl = url;
                else if (error.Length > 0) downloadError = error;
            }
            if (downloadUrl == null)
            {
                package.DownloadAvailable = false;
                package.DownloadUnavailableReason = string.IsNullOrEmpty(downloadError)
                    ? "夸克网盘没有返回可直接下载的地址，请打开分享页下载新版本。"
                    : "夸克网盘当前不允许直接下载，请打开分享页下载新版本。";
                package.PackageUrl = string.Empty;
                package.ResolvedPackageSource = string.Empty;
            }
            else
            {
                package.DownloadAvailable = true;
                package.PackageUrl = downloadUrl;
                package.ResolvedPackageSource = downloadUrl;
                package.DownloadUserAgent = preferredUa;
                package.DownloadReferer = canonicalUrl;
                package.DownloadCookie = CollectCookieHeader(cookies);
            }
            return package;
        }

        private static void WarmSharePage(string url, CookieContainer cookies, out string error)
        {
            error = null;
            try { Send(url, "GET", null, BrowserUserAgent, null, cookies); }
            catch (Exception ex) { error = ex.Message; }
        }

        private static List<string> OrderBases(string preferred)
        {
            List<string> list = new List<string>();
            if (!string.IsNullOrEmpty(preferred)) list.Add(preferred);
            for (int i = 0; i < ApiBases.Length; i++)
            {
                if (!list.Contains(ApiBases[i])) list.Add(ApiBases[i]);
            }
            return list;
        }

        private static void ListDirectory(string apiBase, string userAgent, CookieContainer cookies, string referer, string pwdId, string stoken, string pdirFid, string pattern, List<QuarkFile> output, int depth)
        {
            if (depth > 5) throw new InvalidDataException("夸克分享目录内容异常，无法完成检查。");
            if (output.Count > 2000) throw new InvalidDataException("夸克分享目录内容异常，无法完成检查。");
            string url = apiBase + "/share/sharepage/detail?pr=ucpro&fr=pc&pwd_id=" + Uri.EscapeDataString(pwdId)
                + "&stoken=" + Uri.EscapeDataString(stoken) + "&pdir_fid=" + Uri.EscapeDataString(pdirFid)
                + "&force=0&_page=1&_size=100&_fetch_banner=0&_fetch_share=0&_fetch_total=1"
                + "&_sort=file_type:asc,file_name:asc&ver=2&fetch_relate_conversation=0";
            HttpResponse response = Send(url, "GET", null, userAgent, referer, cookies);
            IDictionary<string, object> root = ParseJson(response.Body);
            if (root == null) throw new InvalidDataException("夸克接口返回了无法解析的内容（HTTP " + response.Status + "）。");
            if (!IsSuccess(root))
            {
                throw new InvalidOperationException(ErrorMessage(root, "读取夸克分享目录失败") + "（code=" + UpdateJson.GetInt(root, "code", 0).ToString(CultureInfo.InvariantCulture) + "）");
            }
            IDictionary<string, object> data = UpdateJson.AsDictionary(UpdateJson.GetValue(root, "data"));
            object rawList = UpdateJson.GetValue(data, "list");
            IEnumerable list = rawList as IEnumerable;
            if (list == null) return;
            foreach (object item in list)
            {
                IDictionary<string, object> dict = item as IDictionary<string, object>;
                if (dict == null) continue;
                string name = UpdateJson.GetString(dict, "file_name");
                if (name.Length == 0) name = UpdateJson.GetString(dict, "name");
                string fid = UpdateJson.GetString(dict, "fid");
                bool isDir = UpdateJson.GetBool(dict, "dir", false) || UpdateJson.GetString(dict, "file_type") == "2";
                if (isDir)
                {
                    if (fid.Length > 0) ListDirectory(apiBase, userAgent, cookies, referer, pwdId, stoken, fid, pattern, output, depth + 1);
                }
                else if (name.Length > 0 && Wildcard.IsMatch(name, pattern))
                {
                    Version version;
                    if (!UpdateService.TryParseVersionFromFileName(name, out version)) continue;
                    QuarkFile file = new QuarkFile();
                    file.Name = name;
                    file.Fid = fid;
                    file.ShareFidToken = UpdateJson.GetString(dict, "share_fid_token");
                    file.Size = UpdateJson.GetLong(dict, "size", 0);
                    file.Version = version;
                    if (file.Fid.Length > 0 && file.ShareFidToken.Length > 0) output.Add(file);
                }
            }
        }

        private static string ParseToken(string body, out string error)
        {
            error = null;
            IDictionary<string, object> root = ParseJson(body);
            if (root == null) { error = "夸克接口返回了无法解析的内容。"; return string.Empty; }
            if (!IsSuccess(root)) { error = ErrorMessage(root, "读取夸克分享失败"); return string.Empty; }
            IDictionary<string, object> data = UpdateJson.AsDictionary(UpdateJson.GetValue(root, "data"));
            string token = UpdateJson.GetString(data, "stoken");
            if (token.Length == 0) error = "夸克网盘接口没有返回 stoken。";
            return token;
        }

        private static string ParseDownloadUrl(string body, out string error)
        {
            error = null;
            IDictionary<string, object> root = ParseJson(body);
            if (root == null) { error = "夸克接口返回了无法解析的内容。"; return string.Empty; }
            if (!IsSuccess(root)) { error = ErrorMessage(root, "夸克网盘未允许下载"); return string.Empty; }
            IDictionary<string, object> data = UpdateJson.AsDictionary(UpdateJson.GetValue(root, "data"));
            string url = UpdateJson.GetString(data, "download_url");
            if (url.Length == 0)
            {
                IEnumerable items = UpdateJson.GetValue(data, "list") as IEnumerable;
                if (items != null)
                {
                    foreach (object item in items)
                    {
                        IDictionary<string, object> dict = item as IDictionary<string, object>;
                        if (dict == null) continue;
                        url = UpdateJson.GetString(dict, "download_url");
                        if (url.Length > 0) break;
                    }
                }
            }
            if (url.Length == 0) error = "夸克接口没有返回下载地址";
            return url;
        }

        private static bool IsSuccess(IDictionary<string, object> root)
        {
            int code = UpdateJson.GetInt(root, "code", 0);
            int status = UpdateJson.GetInt(root, "status", 0);
            if (code != 0) return false;
            return status == 0 || status == 200 || status == 201;
        }

        private static string ErrorMessage(IDictionary<string, object> root, string prefix)
        {
            string message = UpdateJson.GetString(root, "message");
            if (message.Length == 0) message = UpdateJson.GetString(root, "msg");
            if (message.Length == 0) message = "未知错误";
            return prefix + "：" + message;
        }

        private static IDictionary<string, object> ParseJson(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            try { return UpdateJson.AsDictionary(UpdateJson.Deserialize(body)); }
            catch { return null; }
        }

        private static HttpResponse Send(string url, string method, string body, string userAgent, string referer, CookieContainer cookies)
        {
            try
            {
                UpdateService.EnsureTls12();
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = method;
                request.UserAgent = userAgent;
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;
                request.AllowAutoRedirect = true;
                request.CookieContainer = cookies;
                if (!string.IsNullOrEmpty(referer)) request.Referer = referer;
                if (body != null)
                {
                    byte[] data = Encoding.UTF8.GetBytes(body);
                    request.ContentType = "application/json; charset=utf-8";
                    request.ContentLength = data.Length;
                    using (Stream stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
                }
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    HttpResponse result = new HttpResponse();
                    result.Status = (int)((HttpWebResponse)response).StatusCode;
                    result.Body = reader.ReadToEnd();
                    return result;
                }
            }
            catch (WebException ex)
            {
                if (ex.Response != null)
                {
                    try
                    {
                        using (Stream stream = ex.Response.GetResponseStream())
                        using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            HttpResponse result = new HttpResponse();
                            result.Status = (int)((HttpWebResponse)ex.Response).StatusCode;
                            result.Body = reader.ReadToEnd();
                            return result;
                        }
                    }
                    catch { }
                }
                throw new InvalidOperationException("网络连接失败，请检查网络后重试。");
            }
        }

        private static string CollectCookieHeader(CookieContainer cookies)
        {
            List<string> parts = new List<string>();
            string[] urls = new string[] { "https://drive-pc.quark.cn/", "https://drive-h.quark.cn/", "https://pan.quark.cn/" };
            for (int u = 0; u < urls.Length; u++)
            {
                try
                {
                    CookieCollection found = cookies.GetCookies(new Uri(urls[u]));
                    foreach (Cookie cookie in found)
                    {
                        bool exists = false;
                        for (int i = 0; i < parts.Count; i++)
                        {
                            if (parts[i].StartsWith(cookie.Name + "=", StringComparison.Ordinal)) { exists = true; break; }
                        }
                        if (!exists) parts.Add(cookie.Name + "=" + cookie.Value);
                    }
                }
                catch { }
            }
            return string.Join("; ", parts.ToArray());
        }

        private static string EscapeJson(string value)
        {
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024L) return (bytes / 1024.0 / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }
    }
}

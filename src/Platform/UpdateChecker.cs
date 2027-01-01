// 文件用途 检查 LumenGuard 自身 GitHub 发布版本 下载更新包并校验 SHA-256

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    [DataContract]
    internal sealed class UpdateConfigData
    {
        [DataMember(Name = "github_repo")] public string GitHubRepo { get; set; }
        [DataMember(Name = "asset_name")] public string AssetName { get; set; }
        [DataMember(Name = "checksum_asset_name")] public string ChecksumAssetName { get; set; }
    }

    [DataContract]
    internal sealed class GitHubAssetData
    {
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "browser_download_url")] public string DownloadUrl { get; set; }
        [DataMember(Name = "size")] public long Size { get; set; }
        [DataMember(Name = "digest")] public string Digest { get; set; }
    }

    [DataContract]
    internal sealed class GitHubReleaseData
    {
        [DataMember(Name = "tag_name")] public string TagName { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "body")] public string Body { get; set; }
        [DataMember(Name = "html_url")] public string HtmlUrl { get; set; }
        [DataMember(Name = "published_at")] public string PublishedAt { get; set; }
        [DataMember(Name = "draft")] public bool Draft { get; set; }
        [DataMember(Name = "prerelease")] public bool Prerelease { get; set; }
        [DataMember(Name = "assets")] public GitHubAssetData[] Assets { get; set; }
    }

    internal sealed class UpdateInfo
    {
        public bool Ok;
        public bool Newer;
        public string Latest;
        public string Notes;
        public string DownloadUrl;
        public string Sha256;
        public long Size;
        public string Error;
        public string Source;
        public string ReleasePageUrl;
        public string PublishedAt;

        public bool CanInstall
        {
            get
            {
                return Ok && Newer
                    && !string.IsNullOrEmpty(DownloadUrl)
                    && UpdateService.IsSha256(Sha256);
            }
        }
    }

    internal sealed class UpdateConfig
    {
        public string GitHubRepo;
        public string AssetName = "LumenGuard-win64.zip";
        public string ChecksumAssetName = "LumenGuard-win64.zip.sha256";
        public string Error;

        public bool IsReady
        {
            get { return string.IsNullOrEmpty(Error) && !string.IsNullOrEmpty(GitHubRepo); }
        }

        public string RepoUrl { get { return "https://github.com/" + GitHubRepo; } }
        public string ReleasesUrl { get { return RepoUrl + "/releases"; } }
        public string ApiUrl { get { return "https://api.github.com/repos/" + GitHubRepo + "/releases/latest"; } }

        public static string ConfigPath
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "update-source.json"); }
        }

        public static UpdateConfig Load()
        {
            return LoadFrom(Path.GetDirectoryName(Application.ExecutablePath));
        }

        internal static UpdateConfig LoadFrom(string dir)
        {
            var cfg = new UpdateConfig();
            try
            {
                string path = Path.Combine(dir ?? "", "update-source.json");
                if (!File.Exists(path))
                {
                    cfg.Error = "找不到更新源配置 update-source.json";
                    return cfg;
                }
                UpdateConfigData data = UpdateService.ParseJson<UpdateConfigData>(File.ReadAllText(path, Encoding.UTF8));
                if (data == null)
                {
                    cfg.Error = "更新源配置 update-source.json 内容为空";
                    return cfg;
                }
                cfg.AssetName = string.IsNullOrWhiteSpace(data.AssetName) ? "LumenGuard-win64.zip" : data.AssetName.Trim();
                cfg.ChecksumAssetName = string.IsNullOrWhiteSpace(data.ChecksumAssetName)
                    ? cfg.AssetName + ".sha256" : data.ChecksumAssetName.Trim();
                if (!IsSafeAssetName(cfg.AssetName))
                {
                    cfg.Error = "update-source.json 中的 asset_name 无效";
                    return cfg;
                }
                if (!IsSafeAssetName(cfg.ChecksumAssetName))
                {
                    cfg.Error = "update-source.json 中的 checksum_asset_name 无效";
                    return cfg;
                }
                string repoError;
                cfg.GitHubRepo = NormalizeRepo(data.GitHubRepo, out repoError);
                if (!string.IsNullOrEmpty(repoError)) cfg.Error = repoError;
            }
            catch (Exception ex)
            {
                cfg.Error = "读取更新源配置失败：" + ex.Message;
            }
            return cfg;
        }

        private static bool IsSafeAssetName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0) return false;
            if (name.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            return name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static string NormalizeRepo(string raw, out string error)
        {
            error = null;
            string value = (raw ?? "").Trim().TrimEnd('/');
            if (value.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("https://github.com/".Length);
            else if (value.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("http://github.com/".Length);
            else if (value.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("github.com/".Length);
            value = value.Trim('/');
            string[] parts = value.Split(new[] { '/' }, StringSplitOptions.None);
            if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            {
                error = "update-source.json 中的 github_repo 应为 用户名/仓库名";
                return null;
            }
            if (parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                parts[1] = parts[1].Substring(0, parts[1].Length - 4);
            if (!IsRepoSegment(parts[0]) || !IsRepoSegment(parts[1]))
            {
                error = "update-source.json 中的 github_repo 含有无效字符";
                return null;
            }
            if (string.Equals(parts[0], "OWNER", StringComparison.OrdinalIgnoreCase))
            {
                error = "更新源尚未配置，请把 update-source.json 中的 github_repo 改成你的 GitHub 仓库";
                return null;
            }
            return parts[0] + "/" + parts[1];
        }

        private static bool IsRepoSegment(string value)
        {
            if (string.IsNullOrEmpty(value) || value == "." || value == "..") return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.') continue;
                return false;
            }
            return true;
        }
    }

    internal static class UpdateState
    {
        private static readonly object Sync = new object();
        private static UpdateInfo latest;
        private static Action requestExitApp;

        public static UpdateInfo Latest
        {
            get { lock (Sync) return latest; }
        }

        public static Action RequestExitApp
        {
            get { lock (Sync) return requestExitApp; }
            set { lock (Sync) requestExitApp = value; }
        }

        public static void Remember(UpdateInfo info)
        {
            if (info == null || !info.Ok || !info.Newer) return;
            lock (Sync) latest = info;
        }

        public static bool RequestExit()
        {
            Action action;
            lock (Sync) action = requestExitApp;
            if (action == null) return false;
            try { action(); return true; } catch { return false; }
        }
    }

    internal static class UpdateService
    {
        private const int RequestTimeoutMs = 8000;
        private const int MaxBodyBytes = 1024 * 1024;
        private const int DownloadBufferSize = 65536;

        private static readonly string[] TrustedHosts =
        {
            "github.com", "githubusercontent.com", "githubassets.com",
            "ghproxy.net", "gh-proxy.com", "ghfast.top"
        };

        private static readonly string[] DownloadMirrors =
        {
            "https://ghproxy.net/", "https://gh-proxy.com/", "https://ghfast.top/"
        };

        public static void CheckAsync(Action<UpdateInfo> done)
        {
            UpdateConfig cfg = UpdateConfig.Load();
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo result;
                try { result = Check(cfg); }
                catch (Exception ex) { result = Fail("检查更新失败：" + ex.Message); }
                try { if (done != null) done(result); } catch { }
            });
        }

        internal static UpdateInfo Check(UpdateConfig cfg)
        {
            if (cfg == null || !cfg.IsReady)
                return Fail(cfg == null ? "更新源未配置" : cfg.Error);
            EnableTls();

            string apiError = null;
            try
            {
                string json = FetchText(cfg.ApiUrl, true);
                UpdateInfo fromApi = EvaluateRelease(json, cfg, App.Version,
                    delegate(string url) { return FetchText(url, false); });
                if (fromApi != null && fromApi.Ok)
                {
                    fromApi.Source = "GitHub API";
                    return fromApi;
                }
                apiError = fromApi != null && !string.IsNullOrEmpty(fromApi.Error)
                    ? fromApi.Error : "GitHub API 返回了无法识别的版本信息";
            }
            catch (Exception ex) { apiError = "GitHub API 不可用：" + ex.Message; }

            UpdateInfo fromPage = null;
            string pageError = null;
            try
            {
                fromPage = CheckViaPage(cfg);
                if (fromPage != null && fromPage.Ok) return fromPage;
                pageError = fromPage == null ? null : fromPage.Error;
            }
            catch (Exception ex) { pageError = "GitHub Releases 页面不可用：" + ex.Message; }
            return Fail(!string.IsNullOrEmpty(apiError) ? apiError : (pageError ?? "检查更新失败"));
        }

        internal static UpdateInfo EvaluateRelease(string json, UpdateConfig cfg, string localVersion,
            Func<string, string> fetchChecksum)
        {
            try
            {
                GitHubReleaseData release = ParseJson<GitHubReleaseData>(json);
                if (release == null || string.IsNullOrWhiteSpace(release.TagName))
                    return Fail("GitHub 返回的版本信息不完整");

                var info = new UpdateInfo();
                info.Ok = true;
                info.Latest = release.TagName.Trim();
                info.Notes = release.Body ?? "";
                info.PublishedAt = release.PublishedAt ?? "";
                info.Source = "GitHub Releases";
                string page = string.IsNullOrWhiteSpace(release.HtmlUrl) ? cfg.ReleasesUrl : release.HtmlUrl.Trim();
                info.ReleasePageUrl = IsTrustedDownloadUrl(page) ? page : cfg.ReleasesUrl;
                info.Newer = IsNewer(info.Latest, localVersion);
                if (!info.Newer) return info;

                GitHubAssetData asset = FindAsset(release.Assets, cfg.AssetName);
                if (asset == null)
                {
                    info.Ok = false;
                    info.Error = "发布页缺少更新附件 " + cfg.AssetName;
                    return info;
                }
                if (!IsTrustedDownloadUrl(asset.DownloadUrl))
                {
                    info.Ok = false;
                    info.Error = "更新附件地址不受信任";
                    return info;
                }
                info.DownloadUrl = asset.DownloadUrl;
                info.Size = asset.Size;

                string sha = ParseDigest(asset.Digest);
                if (string.IsNullOrEmpty(sha))
                {
                    GitHubAssetData checksum = FindAsset(release.Assets, cfg.ChecksumAssetName);
                    if (checksum != null && IsTrustedDownloadUrl(checksum.DownloadUrl) && fetchChecksum != null)
                    {
                        string text = null;
                        try { text = fetchChecksum(checksum.DownloadUrl); } catch { }
                        sha = ParseSha256Text(text);
                    }
                }
                if (string.IsNullOrEmpty(sha))
                {
                    info.Ok = false;
                    info.Error = "无法获取更新包 SHA-256，请在发布中上传 " + cfg.ChecksumAssetName;
                    return info;
                }
                info.Sha256 = sha;
                return info;
            }
            catch (Exception ex) { return Fail("解析 GitHub 版本信息失败：" + ex.Message); }
        }

        /// <summary>读取 GitHub 仓库已发布 Release 列表，供“版本说明”弹窗异步刷新。</summary>
        internal static GitHubReleaseData[] FetchReleases(UpdateConfig cfg, out string error)
        {
            error = null;
            if (cfg == null || !cfg.IsReady)
            {
                error = cfg == null ? "更新源未配置" : cfg.Error;
                return null;
            }
            EnableTls();
            try
            {
                string url = "https://api.github.com/repos/" + cfg.GitHubRepo + "/releases?per_page=30";
                GitHubReleaseData[] list = ParseJson<GitHubReleaseData[]>(FetchText(url, true));
                return list ?? new GitHubReleaseData[0];
            }
            catch (Exception ex)
            {
                error = "读取 GitHub Releases 失败：" + ex.Message;
                return null;
            }
        }

        private static UpdateInfo CheckViaPage(UpdateConfig cfg)
        {
            string location = FetchLocation(cfg.ReleasesUrl + "/latest");
            string tag = TagFromReleaseUrl(location);
            if (string.IsNullOrEmpty(tag))
                return Fail("仓库暂无发布版本，或网络无法访问 GitHub");

            var info = new UpdateInfo();
            info.Ok = true;
            info.Latest = tag;
            info.Source = "GitHub Releases";
            info.ReleasePageUrl = cfg.ReleasesUrl + "/tag/" + Uri.EscapeDataString(tag);
            info.Newer = IsNewer(tag, App.Version);
            if (!info.Newer) return info;

            string tagPart = Uri.EscapeDataString(tag);
            info.DownloadUrl = cfg.RepoUrl + "/releases/download/" + tagPart + "/" + Uri.EscapeDataString(cfg.AssetName);
            if (!IsTrustedDownloadUrl(info.DownloadUrl))
            {
                info.Ok = false;
                info.Error = "更新附件地址不受信任";
                return info;
            }
            string checksumUrl = cfg.RepoUrl + "/releases/download/" + tagPart + "/" + Uri.EscapeDataString(cfg.ChecksumAssetName);
            string sha = ParseSha256Text(FetchText(checksumUrl, false));
            if (string.IsNullOrEmpty(sha))
            {
                info.Ok = false;
                info.Error = "无法读取更新校验文件 " + cfg.ChecksumAssetName;
                return info;
            }
            info.Sha256 = sha;
            return info;
        }

        public static void DownloadAsync(UpdateInfo info, string destPath,
            Action<long, long> progress, Action<bool, string> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                bool ok = false;
                try { ok = Download(info, destPath, progress, out error); }
                catch (Exception ex) { error = "下载更新失败：" + ex.Message; }
                try { if (done != null) done(ok, error); } catch { }
            });
        }

        internal static bool Download(UpdateInfo info, string destPath, Action<long, long> progress, out string error)
        {
            error = null;
            if (info == null || !info.CanInstall)
            {
                error = "更新信息不完整，无法自动下载";
                return false;
            }
            if (string.IsNullOrEmpty(destPath))
            {
                error = "下载路径为空";
                return false;
            }
            EnableTls();
            string lastError = "没有可用的下载线路";
            string partPath = destPath + ".part";
            string[] urls = BuildDownloadUrls(info);
            for (int i = 0; i < urls.Length; i++)
            {
                string url = urls[i];
                try
                {
                    string directory = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                    TryDelete(partPath);
                    long total = 0;
                    long downloaded = 0;
                    long lastReport = -1;
                    HttpWebRequest request = NewRequest(url, 15000);
                    request.AllowAutoRedirect = true;
                    request.ReadWriteTimeout = 20000;
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (Stream raw = response.GetResponseStream())
                    {
                        if (raw == null) throw new IOException("响应内容为空");
                        total = response.ContentLength;
                        using (var fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            var buffer = new byte[DownloadBufferSize];
                            int read;
                            while ((read = raw.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                fs.Write(buffer, 0, read);
                                downloaded += read;
                                if (progress != null && (downloaded == total || downloaded - lastReport >= DownloadBufferSize))
                                {
                                    lastReport = downloaded;
                                    try { progress(downloaded, total); } catch { }
                                }
                            }
                        }
                    }
                    if (total > 0 && downloaded != total) throw new IOException("下载内容不完整");
                    string actual = Sha256File(partPath);
                    if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("SHA-256 校验不匹配");
                    if (File.Exists(destPath)) File.Delete(destPath);
                    File.Move(partPath, destPath);
                    if (progress != null)
                    {
                        try { progress(downloaded, total > 0 ? total : downloaded); } catch { }
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    lastError = HostOf(url) + "：" + ex.Message;
                    TryDelete(partPath);
                }
            }
            error = "所有下载线路都失败（" + lastError + "）";
            return false;
        }

        private static string[] BuildDownloadUrls(UpdateInfo info)
        {
            var urls = new List<string>();
            if (string.IsNullOrEmpty(info.DownloadUrl)) return urls.ToArray();
            urls.Add(info.DownloadUrl);
            Uri uri;
            if (Uri.TryCreate(info.DownloadUrl, UriKind.Absolute, out uri)
                && string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
                && uri.AbsolutePath.IndexOf("/releases/download/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                foreach (string prefix in DownloadMirrors)
                    urls.Add(prefix + info.DownloadUrl);
            }
            return urls.ToArray();
        }

        public static bool OpenReleasePage()
        {
            UpdateConfig cfg = UpdateConfig.Load();
            if (!cfg.IsReady) return false;
            try { using (Process.Start(cfg.ReleasesUrl)) { } return true; }
            catch { return false; }
        }

        public static string Sha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] hash = sha.ComputeHash(stream);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static bool IsSha256(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64) return false;
            for (int i = 0; i < value.Length; i++)
                if (!IsHex(value[i])) return false;
            return true;
        }

        public static string ParseSha256Text(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int run = 0;
            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (IsHex(text[i]))
                {
                    if (run == 0) start = i;
                    run++;
                    if (run == 64) return text.Substring(start, 64).ToLowerInvariant();
                }
                else run = 0;
            }
            return null;
        }

        private static string ParseDigest(string digest)
        {
            if (string.IsNullOrEmpty(digest)) return null;
            string value = digest.Trim();
            if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("sha256:".Length).Trim();
            return IsSha256(value) ? value.ToLowerInvariant() : null;
        }

        private static bool IsHex(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        private static GitHubAssetData FindAsset(GitHubAssetData[] assets, string name)
        {
            if (assets == null) return null;
            for (int i = 0; i < assets.Length; i++)
            {
                GitHubAssetData asset = assets[i];
                if (asset != null && string.Equals(asset.Name, name, StringComparison.OrdinalIgnoreCase))
                    return asset;
            }
            return null;
        }

        internal static T ParseJson<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            json = json.TrimStart('\uFEFF');
            var settings = new DataContractJsonSerializerSettings();
            settings.EmitTypeInformation = EmitTypeInformation.Never;
            var serializer = new DataContractJsonSerializer(typeof(T), settings);
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return serializer.ReadObject(ms) as T;
        }

        private static UpdateInfo Fail(string error)
        {
            var info = new UpdateInfo();
            info.Ok = false;
            info.Error = error ?? "检查更新失败";
            return info;
        }

        private static void EnableTls()
        {
            try
            {
                SecurityProtocolType current = ServicePointManager.SecurityProtocol;
                if (current != 0)
                    ServicePointManager.SecurityProtocol = current | (SecurityProtocolType)3072;
            }
            catch { }
        }

        private static HttpWebRequest NewRequest(string url, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "LumenGuard-Updater";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.KeepAlive = false;
            return req;
        }

        private static string FetchLocation(string url)
        {
            try
            {
                HttpWebRequest request = NewRequest(url, RequestTimeoutMs);
                request.AllowAutoRedirect = false;
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    int code = (int)response.StatusCode;
                    if (code < 300 || code >= 400) return null;
                    string loc = response.Headers["Location"];
                    if (!string.IsNullOrEmpty(loc) && loc.StartsWith("/", StringComparison.Ordinal))
                        loc = "https://github.com" + loc;
                    return loc;
                }
            }
            catch { return null; }
        }

        private static string FetchText(string url, bool githubApi)
        {
            HttpWebRequest request = NewRequest(url, RequestTimeoutMs);
            request.AllowAutoRedirect = true;
            if (githubApi)
            {
                request.Accept = "application/vnd.github+json";
                request.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            }
            using (var response = (HttpWebResponse)request.GetResponse())
            using (Stream raw = response.GetResponseStream())
            {
                if (raw == null) throw new IOException("响应内容为空");
                var buffer = new byte[8192];
                var mem = new MemoryStream();
                int read;
                while ((read = raw.Read(buffer, 0, buffer.Length)) > 0)
                {
                    mem.Write(buffer, 0, read);
                    if (mem.Length > MaxBodyBytes) throw new IOException("响应内容过大");
                }
                return Encoding.UTF8.GetString(mem.ToArray());
            }
        }

        private static string TagFromReleaseUrl(string url)
        {
            if (url == null) return null;
            int p = url.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
            if (p < 0) return null;
            string tag = url.Substring(p + "/releases/tag/".Length).TrimEnd('/');
            int q = tag.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) tag = tag.Substring(0, q);
            return string.IsNullOrEmpty(tag) ? null : Uri.UnescapeDataString(tag);
        }

        public static bool IsTrustedDownloadUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            if (u.Scheme != Uri.UriSchemeHttps) return false;
            string host = u.Host.ToLowerInvariant();
            foreach (string ok in TrustedHosts)
                if (host == ok || host.EndsWith("." + ok, StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool IsNewer(string remote, string local)
        {
            int[] a = ParseVersion(remote);
            if (a.Length == 0) return false;
            int[] b = ParseVersion(local);
            int n = Math.Max(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < a.Length ? a[i] : 0;
                int y = i < b.Length ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        public static bool SameVersion(string left, string right)
        {
            int[] a = ParseVersion(left);
            int[] b = ParseVersion(right);
            if (a.Length == 0 || b.Length == 0) return false;
            int n = Math.Max(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < a.Length ? a[i] : 0;
                int y = i < b.Length ? b[i] : 0;
                if (x != y) return false;
            }
            return true;
        }

        private static int[] ParseVersion(string v)
        {
            if (v == null) return new int[0];
            v = v.Trim();
            int start = 0;
            while (start < v.Length && !char.IsDigit(v[start])) start++;
            v = v.Substring(start);
            int cut = 0;
            while (cut < v.Length && (char.IsDigit(v[cut]) || v[cut] == '.')) cut++;
            var list = new List<int>();
            foreach (string part in v.Substring(0, cut).Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int number;
                if (int.TryParse(part, out number)) list.Add(number);
            }
            return list.ToArray();
        }

        private static string HostOf(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) ? uri.Host : "下载";
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}

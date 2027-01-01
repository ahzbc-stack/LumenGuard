// 把 GitHub 上的版本说明缓存到本地，联网成功后覆盖内置说明，离线时优先使用缓存
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace PaviseApp
{
    [DataContract]
    internal sealed class ReleaseNoteCacheItem
    {
        [DataMember(Name = "tag")] public string Tag { get; set; }
        [DataMember(Name = "published_at")] public string PublishedAt { get; set; }
        [DataMember(Name = "body")] public string Body { get; set; }
    }

    internal static class ReleaseNotesCache
    {
        private const int MaxItems = 30;
        private static readonly object Sync = new object();

        public static string CachePath
        {
            get
            {
                if (string.IsNullOrEmpty(Paths.Data)) return null;
                return Path.Combine(Paths.Data, "release-notes.json");
            }
        }

        public static ReleaseNote[] Load()
        {
            return Load(CachePath);
        }

        public static ReleaseNote[] Load(string path)
        {
            if (string.IsNullOrEmpty(path)) return new ReleaseNote[0];
            ReleaseNoteCacheItem[] items = ReadItems(path);
            if (items == null || items.Length == 0) return new ReleaseNote[0];
            var releases = new List<GitHubReleaseData>();
            for (int i = 0; i < items.Length; i++)
            {
                ReleaseNoteCacheItem item = items[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Tag) || string.IsNullOrWhiteSpace(item.Body)) continue;
                var release = new GitHubReleaseData();
                release.TagName = item.Tag; release.PublishedAt = item.PublishedAt; release.Body = item.Body;
                releases.Add(release);
            }
            return ReleaseNotesFeed.BuildNotes(releases.ToArray());
        }

        public static void SaveReleases(GitHubReleaseData[] releases)
        {
            SaveReleases(CachePath, releases);
        }

        public static void SaveReleases(string path, GitHubReleaseData[] releases)
        {
            if (string.IsNullOrEmpty(path) || releases == null) return;
            lock (Sync)
            {
                var items = new List<ReleaseNoteCacheItem>();
                for (int i = 0; i < releases.Length && items.Count < MaxItems; i++)
                {
                    GitHubReleaseData release = releases[i];
                    if (release == null || release.Draft || string.IsNullOrWhiteSpace(release.TagName) || string.IsNullOrWhiteSpace(release.Body)) continue;
                    var item = new ReleaseNoteCacheItem();
                    item.Tag = release.TagName.Trim(); item.PublishedAt = release.PublishedAt ?? ""; item.Body = release.Body;
                    items.Add(item);
                }
                if (items.Count == 0) return;
                WriteItems(path, items);
            }
        }

        public static void MergeLatest(UpdateInfo info)
        {
            MergeLatest(CachePath, info);
        }

        public static void MergeLatest(string path, UpdateInfo info)
        {
            if (string.IsNullOrEmpty(path) || info == null || !info.Ok || string.IsNullOrWhiteSpace(info.Latest) || string.IsNullOrWhiteSpace(info.Notes)) return;
            lock (Sync)
            {
                ReleaseNoteCacheItem[] existing = ReadItems(path);
                var items = new List<ReleaseNoteCacheItem>();
                if (existing != null) for (int i = 0; i < existing.Length; i++) if (existing[i] != null && !string.IsNullOrWhiteSpace(existing[i].Tag) && !string.IsNullOrWhiteSpace(existing[i].Body)) items.Add(existing[i]);
                string tag = info.Latest.Trim();
                int found = -1;
                for (int i = 0; i < items.Count; i++)
                    if (string.Equals(items[i].Tag, tag, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
                ReleaseNoteCacheItem item = found >= 0 ? items[found] : new ReleaseNoteCacheItem();
                item.Tag = tag;
                item.Body = info.Notes;
                if (!string.IsNullOrWhiteSpace(info.PublishedAt)) item.PublishedAt = info.PublishedAt;
                else if (string.IsNullOrWhiteSpace(item.PublishedAt)) item.PublishedAt = DateTime.UtcNow.ToString("o");
                if (found >= 0) items.RemoveAt(found);
                items.Insert(0, item);
                if (items.Count > MaxItems) items.RemoveRange(MaxItems, items.Count - MaxItems);
                WriteItems(path, items);
            }
        }

        private static ReleaseNoteCacheItem[] ReadItems(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                return UpdateService.ParseJson<ReleaseNoteCacheItem[]>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                Logger.LogFailure("版本说明缓存读取失败", ex);
                return null;
            }
        }

        private static void WriteItems(string path, List<ReleaseNoteCacheItem> items)
        {
            string tmp = path + ".tmp";
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                byte[] bytes;
                using (var ms = new MemoryStream())
                {
                    var settings = new DataContractJsonSerializerSettings();
                    settings.EmitTypeInformation = EmitTypeInformation.Never;
                    var serializer = new DataContractJsonSerializer(typeof(ReleaseNoteCacheItem[]), settings);
                    serializer.WriteObject(ms, items.ToArray());
                    bytes = ms.ToArray();
                }
                File.WriteAllBytes(tmp, bytes);
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                Logger.LogFailure("版本说明缓存写入失败", ex);
            }
        }
    }
}

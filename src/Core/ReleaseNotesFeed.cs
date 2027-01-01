// 从 GitHub Releases 动态读取软件版本说明，离线时回退内置说明
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;

namespace PaviseApp
{
    internal sealed class ReleaseNotesResult
    {
        public ReleaseNote[] Notes;
        public GitHubReleaseData[] Releases;
        public string Error;
    }

    internal static class ReleaseNotesFeed
    {
        public static void LoadAsync(Action<ReleaseNotesResult> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                var result = new ReleaseNotesResult();
                try
                {
                    UpdateConfig cfg = UpdateConfig.Load();
                    string error;
                    GitHubReleaseData[] raw = UpdateService.FetchReleases(cfg, out error);
                    result.Releases = raw;
                    result.Notes = BuildNotes(raw);
                    if (result.Notes.Length == 0 && string.IsNullOrEmpty(error)) error = "GitHub 暂无可用的版本说明";
                    result.Error = error;
                }
                catch (Exception ex)
                {
                    result.Notes = new ReleaseNote[0];
                    result.Error = "读取版本说明失败：" + ex.Message;
                }
                try { if (done != null) done(result); } catch { }
            });
        }

        internal static ReleaseNote[] BuildNotes(GitHubReleaseData[] releases)
        {
            var list = new List<ReleaseNote>();
            if (releases == null) return list.ToArray();
            for (int i = 0; i < releases.Length && list.Count < 30; i++)
            {
                GitHubReleaseData release = releases[i];
                if (release == null || release.Draft || string.IsNullOrWhiteSpace(release.TagName) || string.IsNullOrWhiteSpace(release.Body)) continue;
                string[] lines = ToPlainItems(release.Body);
                if (lines.Length == 0) continue;
                string tag = release.TagName.Trim();
                string version = tag.TrimStart('v', 'V');
                if (version.Length == 0) version = tag;
                var items = new string[lines.Length][];
                for (int n = 0; n < lines.Length; n++) items[n] = new[] { lines[n] };
                list.Add(new ReleaseNote(version, FormatDate(release.PublishedAt), items, tag));
            }
            return list.ToArray();
        }

        /// <summary>把 GitHub Release 正文整理成版本说明卡片使用的纯文本行，并去掉自动生成的安装包 / 校验文件链接。</summary>
        internal static string[] ToPlainItems(string markdown)
        {
            var items = new List<string>();
            if (string.IsNullOrEmpty(markdown)) return items.ToArray();
            string text = markdown.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length && items.Count < 200; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith(">", StringComparison.Ordinal))
                {
                    string quote = line.TrimStart('>').Trim();
                    if (quote.Length == 0) continue;
                    if (quote.IndexOf("下载安装包", StringComparison.Ordinal) >= 0
                        || quote.IndexOf("校验文件", StringComparison.Ordinal) >= 0
                        || quote.IndexOf("LumenGuard-win64.zip", StringComparison.OrdinalIgnoreCase) >= 0
                        || quote.IndexOf("Source code zip", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    line = quote;
                }
                if (line.StartsWith("```", StringComparison.Ordinal)) continue;
                if (Regex.IsMatch(line, @"^([-*_])\1{2,}$")) continue;
                line = Regex.Replace(line, @"^#{1,6}\s*", "");
                Match listMatch = Regex.Match(line, @"^([-*+]|\d+\.)\s+");
                bool listItem = listMatch.Success;
                if (listItem) line = line.Substring(listMatch.Length);
                line = Regex.Replace(line, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
                line = line.Replace("**", "").Replace("__", "").Replace("`", "");
                line = Regex.Replace(line, @"<[^>]+>", "");
                line = Regex.Replace(line, @"\s+", " ").Trim();
                if (line.Length == 0) continue;
                if (listItem) line = "• " + line;
                if (line.Length > 1000) line = line.Substring(0, 999) + "…";
                items.Add(line);
            }
            return items.ToArray();
        }

        private static string FormatDate(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "";
            DateTimeOffset time;
            if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                return time.ToLocalTime().ToString("yyyy-MM-dd");
            return iso.Length >= 10 ? iso.Substring(0, 10) : "";
        }
    }
}

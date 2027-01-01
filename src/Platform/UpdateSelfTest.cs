// 文件用途 自动更新模块自测 覆盖版本解析 下载校验 解压安全和替换回滚

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    internal static class UpdateSelfTest
    {
        private static Action<string, bool, string> checkFn;
        private static Action<string> sectionFn;

        private static void Check(string name, bool ok, string detail = "")
        {
            if (checkFn != null) checkFn(name, ok, detail ?? "");
        }

        private static void Section(string name)
        {
            if (sectionFn != null) sectionFn(name);
        }

        public static int RunStandalone(string reportPath)
        {
            var lines = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = delegate(string name, bool ok, string detail)
            {
                if (ok) passed++; else failed++;
                lines.Add((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : "  [" + detail + "]"));
            };
            Action<string> section = delegate(string name) { lines.Add("-- " + name + " --"); };
            string dir = Path.Combine(Path.GetTempPath(), "LumenGuardUpdateTest_" + Process.GetCurrentProcess().Id);
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Dpi.Init(); Lang.Init();
                Directory.CreateDirectory(dir);
                RunAll(check, section, dir);
            }
            catch (Exception ex)
            {
                failed++;
                lines.Add("FAIL unhandled  [" + ex.GetType().Name + ": " + ex.Message + "]");
                lines.Add(ex.StackTrace ?? "");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
                UpdateInstaller.OverrideWorkspaceForTests(null);
            }
            lines.Add("TOTAL passed=" + passed + " failed=" + failed);
            string text = string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine;
            if (!string.IsNullOrEmpty(reportPath))
            {
                try
                {
                    string parent = Path.GetDirectoryName(reportPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    File.WriteAllText(reportPath, text, new UTF8Encoding(false));
                }
                catch { }
            }
            try { Console.WriteLine(text); } catch { }
            return failed == 0 ? 0 : 1;
        }

        internal static void RunAll(Action<string, bool, string> check, Action<string> section, string dir)
        {
            checkFn = check;
            sectionFn = section;
            string workspace = Path.Combine(dir, "update-ws");
            try
            {
                try { if (Directory.Exists(workspace)) Directory.Delete(workspace, true); } catch { }
                Directory.CreateDirectory(workspace);
                UpdateInstaller.OverrideWorkspaceForTests(workspace);
                TestConfigAndVersions(dir);
                TestReleaseParsing();
                TestReleaseNotesFeed();
                TestReleaseNotesCache(workspace);
                TestPackageAndDownload(workspace);
                TestApplyAndRollback(workspace);
                TestHelperProcess(workspace);
            }
            finally
            {
                UpdateInstaller.OverrideWorkspaceForTests(null);
                checkFn = null;
                sectionFn = null;
            }
        }

        private static void TestConfigAndVersions(string dir)
        {
            Section("自动更新 配置与版本");
            Check("update.newer", UpdateService.IsNewer("v1.11.0", "1.10.1"));
            Check("update.notNewerEqual", !UpdateService.IsNewer("1.11.0.0", "1.11.0"));
            Check("update.notNewerOlder", !UpdateService.IsNewer("1.9.9", "1.10.1"));
            Check("update.notNewerNumeric", !UpdateService.IsNewer("1.10.9", "1.10.10"));
            Check("update.invalidVersion", !UpdateService.IsNewer("nightly", "1.0.0"));
            Check("update.sameVersion", UpdateService.SameVersion("1.11.0.0", "v1.11"));

            string validDir = Path.Combine(dir, "upd-cfg-valid");
            Directory.CreateDirectory(validDir);
            File.WriteAllText(Path.Combine(validDir, "update-source.json"),
                "{ \"_comment\": \"ignored\", \"github_repo\": \"https://github.com/Someone/LumenGuard.git\", \"asset_name\": \"LumenGuard-win64.zip\", \"checksum_asset_name\": \"LumenGuard-win64.zip.sha256\" }",
                new UTF8Encoding(false));
            UpdateConfig cfg = UpdateConfig.LoadFrom(validDir);
            Check("update.configValid", cfg.IsReady && cfg.GitHubRepo == "Someone/LumenGuard", cfg.Error ?? "");
            Check("update.configApiUrl", cfg.ApiUrl == "https://api.github.com/repos/Someone/LumenGuard/releases/latest", cfg.ApiUrl);

            string defaultDir = Path.Combine(dir, "upd-cfg-defaults");
            Directory.CreateDirectory(defaultDir);
            File.WriteAllText(Path.Combine(defaultDir, "update-source.json"),
                "{ \"github_repo\": \"Someone/LumenGuard\", \"asset_name\": \"LumenGuard-next.zip\" }",
                new UTF8Encoding(false));
            cfg = UpdateConfig.LoadFrom(defaultDir);
            Check("update.configChecksumDefault", cfg.IsReady && cfg.ChecksumAssetName == "LumenGuard-next.zip.sha256", cfg.Error ?? cfg.ChecksumAssetName);

            string placeholderDir = Path.Combine(dir, "upd-cfg-placeholder");
            Directory.CreateDirectory(placeholderDir);
            File.WriteAllText(Path.Combine(placeholderDir, "update-source.json"),
                "{ \"github_repo\": \"OWNER/LumenGuard\" }", new UTF8Encoding(false));
            cfg = UpdateConfig.LoadFrom(placeholderDir);
            Check("update.configPlaceholder", !cfg.IsReady && !string.IsNullOrEmpty(cfg.Error) && cfg.Error.IndexOf("update-source.json") >= 0, cfg.Error ?? "");

            cfg = UpdateConfig.LoadFrom(Path.Combine(dir, "upd-cfg-missing"));
            Check("update.configMissing", !cfg.IsReady && cfg.Error.IndexOf("update-source.json") >= 0, cfg.Error ?? "");

            string badDir = Path.Combine(dir, "upd-cfg-bad");
            Directory.CreateDirectory(badDir);
            File.WriteAllText(Path.Combine(badDir, "update-source.json"),
                "{ \"github_repo\": \"only-one-part\" }", new UTF8Encoding(false));
            cfg = UpdateConfig.LoadFrom(badDir);
            Check("update.configBadRepo", !cfg.IsReady, cfg.Error ?? "");

            string badAssetDir = Path.Combine(dir, "upd-cfg-badasset");
            Directory.CreateDirectory(badAssetDir);
            File.WriteAllText(Path.Combine(badAssetDir, "update-source.json"),
                "{ \"github_repo\": \"Someone/LumenGuard\", \"asset_name\": \"../evil.zip\" }", new UTF8Encoding(false));
            cfg = UpdateConfig.LoadFrom(badAssetDir);
            Check("update.configBadAsset", !cfg.IsReady, cfg.Error ?? "");

            Check("update.shaText", UpdateService.ParseSha256Text("SHA256 " + new string('a', 64) + "  LumenGuard-win64.zip") == new string('a', 64));
            Check("update.shaValidation", UpdateService.IsSha256(new string('A', 64)) && !UpdateService.IsSha256("abc") && !UpdateService.IsSha256(null));
            Check("update.urlTrust", UpdateService.IsTrustedDownloadUrl("https://github.com/a/b/releases/download/v1/a.zip")
                && !UpdateService.IsTrustedDownloadUrl("http://github.com/a/b/a.zip")
                && !UpdateService.IsTrustedDownloadUrl("https://evil.example/a.zip")
                && UpdateService.IsTrustedDownloadUrl("https://ghproxy.net/https://github.com/a/b/releases/download/v1/a.zip"));
        }

        private static void TestReleaseParsing()
        {
            Section("自动更新 发布信息解析");
            var cfg = new UpdateConfig();
            cfg.GitHubRepo = "test/LumenGuard";
            cfg.AssetName = "LumenGuard-win64.zip";
            cfg.ChecksumAssetName = "LumenGuard-win64.zip.sha256";
            string digestSha = new string('b', 64);

            string json = @"{
  ""tag_name"": ""v99.2.1"",
  ""name"": ""LumenGuard 99.2.1"",
  ""body"": ""更新说明\n第二行"",
  ""html_url"": ""https://github.com/test/LumenGuard/releases/tag/v99.2.1"",
  ""assets"": [
    {
      ""name"": ""notes.txt"",
      ""browser_download_url"": ""https://github.com/test/LumenGuard/releases/download/v99.2.1/notes.txt"",
      ""size"": 10,
      ""digest"": null
    },
    {
      ""name"": ""LumenGuard-win64.zip"",
      ""browser_download_url"": ""https://github.com/test/LumenGuard/releases/download/v99.2.1/LumenGuard-win64.zip"",
      ""size"": 12345,
      ""digest"": ""__SHA__""
    }
  ]
}";
            json = json.Replace("__SHA__", "sha256:" + digestSha);
            UpdateInfo info = UpdateService.EvaluateRelease(json, cfg, "1.11.0", delegate(string url) { return null; });
            Check("update.releaseParse", info.Ok && info.Newer && info.Latest == "v99.2.1" && info.CanInstall, info.Error ?? "");
            Check("update.releaseDigest", info.Sha256 == digestSha, info.Sha256 ?? "");
            Check("update.releaseAsset", info.DownloadUrl == "https://github.com/test/LumenGuard/releases/download/v99.2.1/LumenGuard-win64.zip" && info.Size == 12345, info.DownloadUrl ?? "");
            Check("update.releaseNotes", (info.Notes ?? "").IndexOf("第二行") >= 0, info.Notes ?? "");
            Check("update.releasePage", info.ReleasePageUrl == "https://github.com/test/LumenGuard/releases/tag/v99.2.1", info.ReleasePageUrl ?? "");

            UpdateInfo equal = UpdateService.EvaluateRelease(json, cfg, "99.2.1", delegate(string url) { return null; });
            Check("update.releaseUpToDate", equal.Ok && !equal.Newer && !equal.CanInstall, equal.Error ?? "");

            string sidecarJson = @"{
  ""tag_name"": ""v99.2.1"",
  ""body"": """",
  ""html_url"": ""https://github.com/test/LumenGuard/releases/tag/v99.2.1"",
  ""assets"": [
    {
      ""name"": ""LumenGuard-win64.zip"",
      ""browser_download_url"": ""https://github.com/test/LumenGuard/releases/download/v99.2.1/LumenGuard-win64.zip"",
      ""size"": 12345,
      ""digest"": null
    },
    {
      ""name"": ""LumenGuard-win64.zip.sha256"",
      ""browser_download_url"": ""https://github.com/test/LumenGuard/releases/download/v99.2.1/LumenGuard-win64.zip.sha256"",
      ""size"": 80,
      ""digest"": null
    }
  ]
}";
            string requested = null;
            UpdateInfo viaSidecar = UpdateService.EvaluateRelease(sidecarJson, cfg, "1.11.0", delegate(string url)
            {
                requested = url;
                return digestSha + "  LumenGuard-win64.zip\n";
            });
            Check("update.releaseSidecar", viaSidecar.Ok && viaSidecar.Sha256 == digestSha && viaSidecar.CanInstall, viaSidecar.Error ?? "");
            Check("update.releaseSidecarUrl", requested != null && requested.EndsWith("LumenGuard-win64.zip.sha256", StringComparison.Ordinal), requested ?? "");

            string missingJson = @"{
  ""tag_name"": ""v99.2.1"",
  ""html_url"": ""https://github.com/test/LumenGuard/releases/tag/v99.2.1"",
  ""assets"": [ { ""name"": ""notes.txt"", ""browser_download_url"": ""https://github.com/test/LumenGuard/releases/download/v99.2.1/notes.txt"", ""size"": 10, ""digest"": null } ]
}";
            UpdateInfo missing = UpdateService.EvaluateRelease(missingJson, cfg, "1.11.0", delegate(string url) { return null; });
            Check("update.releaseMissingAsset", !missing.Ok && !string.IsNullOrEmpty(missing.Error) && missing.Error.IndexOf("LumenGuard-win64.zip") >= 0, missing.Error ?? "");

            UpdateInfo broken = UpdateService.EvaluateRelease("not-json", cfg, "1.11.0", delegate(string url) { return null; });
            Check("update.releaseBroken", !broken.Ok && !string.IsNullOrEmpty(broken.Error), broken.Error ?? "");
        }

        private static void TestReleaseNotesFeed()
        {
            Section("自动更新 GitHub 版本说明");
            var r1 = new GitHubReleaseData();
            r1.TagName = "v9.9.9"; r1.PublishedAt = "2027-01-02T12:00:00+08:00";
            r1.Body = "> **下载安装包**：[LumenGuard-win64.zip](https://example/download)\n>\n> **校验文件**：[sha](https://example/sha)\n\n### 本次更新\n- 修复 **问题** 与 [链接](https://x)\n- 第二项\n\n`code`\n";
            var r2 = new GitHubReleaseData(); r2.TagName = "v9.9.8"; r2.Draft = true; r2.Body = "- 草稿";
            var r3 = new GitHubReleaseData(); r3.TagName = "v9.9.7"; r3.Body = "";
            ReleaseNote[] notes = ReleaseNotesFeed.BuildNotes(new[] { r1, r2, r3 });
            Check("notesFeed.count", notes.Length == 1, "count=" + notes.Length);
            Check("notesFeed.tag", notes.Length == 1 && notes[0].Tag == "v9.9.9" && notes[0].Version == "9.9.9" && notes[0].Date.Length == 10, notes.Length > 0 ? (notes[0].Tag + " / " + notes[0].Date) : "none");
            Check("notesFeed.plain", notes.Length == 1 && notes[0].Count == 4 && notes[0].Item(0) == "本次更新" && notes[0].Item(1) == "• 修复 问题 与 链接" && notes[0].Item(2) == "• 第二项" && notes[0].Item(3) == "code", notes.Length > 0 ? ("count=" + notes[0].Count + " first=" + notes[0].Item(1)) : "none");
            string[] plain = ReleaseNotesFeed.ToPlainItems("> 下载安装包 [LumenGuard-win64.zip](x)\n> 校验文件 [sha](x)\n- **粗体** [文字](https://x)\n1. 编号\n---\n```\n");
            Check("notesFeed.cleanup", plain.Length == 2 && plain[0] == "• 粗体 文字" && plain[1] == "• 编号", string.Join(" | ", plain));
            Check("notesFeed.empty", ReleaseNotesFeed.BuildNotes(null).Length == 0 && ReleaseNotesFeed.ToPlainItems(null).Length == 0);
        }

        private static void TestReleaseNotesCache(string dir)
        {
            Section("自动更新 版本说明本地缓存");
            string path = Path.Combine(dir, "release-notes.json");
            try { if (File.Exists(path)) File.Delete(path); } catch { }

            var r1 = new GitHubReleaseData();
            r1.TagName = "v9.9.9"; r1.PublishedAt = "2027-01-02T12:00:00+08:00";
            r1.Body = "### 本次更新\n- 缓存 **成功**";
            var draft = new GitHubReleaseData(); draft.TagName = "v9.9.8"; draft.Draft = true; draft.Body = "- 草稿";
            var empty = new GitHubReleaseData(); empty.TagName = "v9.9.7"; empty.Body = "";

            ReleaseNotesCache.SaveReleases(path, new[] { r1, draft, empty });
            ReleaseNote[] loaded = ReleaseNotesCache.Load(path);
            Check("notesCache.roundTrip", loaded.Length == 1 && loaded[0].Tag == "v9.9.9" && loaded[0].Item(0) == "本次更新" && loaded[0].Item(1) == "• 缓存 成功" && File.Exists(path), "count=" + loaded.Length);

            ReleaseNote[] initial = ReleaseNotesDialog.InitialNotes(path);
            Check("notesCache.overridesBuiltIn", initial.Length == 1 && initial[0].Tag == "v9.9.9", "count=" + initial.Length);
            ReleaseNote[] builtIn = ReleaseNotesDialog.InitialNotes(Path.Combine(dir, "missing-release-notes.json"));
            Check("notesCache.fallbackBuiltIn", ReferenceEquals(builtIn, ReleaseNotes.All), "count=" + builtIn.Length);

            var newer = new GitHubReleaseData(); newer.TagName = "v9.9.10"; newer.PublishedAt = "2027-01-03T12:00:00+08:00"; newer.Body = "- 联网获取的新说明";
            ReleaseNotesCache.SaveReleases(path, new[] { newer });
            loaded = ReleaseNotesCache.Load(path);
            Check("notesCache.overwrite", loaded.Length == 1 && loaded[0].Tag == "v9.9.10" && loaded[0].Item(0) == "• 联网获取的新说明", "count=" + loaded.Length + " tag=" + (loaded.Length > 0 ? loaded[0].Tag : ""));

            // 空列表或只有草稿时，不能把之前成功的缓存清空。
            ReleaseNotesCache.SaveReleases(path, new[] { draft, empty });
            loaded = ReleaseNotesCache.Load(path);
            Check("notesCache.emptySaveKeeps", loaded.Length == 1 && loaded[0].Tag == "v9.9.10", "count=" + loaded.Length);

            var info = new UpdateInfo();
            info.Ok = true; info.Latest = "v9.9.11"; info.PublishedAt = "2027-02-03T12:00:00+08:00";
            info.Notes = "## 更新检查拿到的新版本说明\n- 第一条";
            ReleaseNotesCache.MergeLatest(path, info);
            loaded = ReleaseNotesCache.Load(path);
            Check("notesCache.mergeLatest", loaded.Length == 2 && loaded[0].Tag == "v9.9.11" && loaded[0].Item(0) == "更新检查拿到的新版本说明" && loaded[1].Tag == "v9.9.10", string.Join(" | ", new[] { loaded.Length > 0 ? loaded[0].Tag : "", loaded.Length > 1 ? loaded[1].Tag : "" }));

            // 同一个版本再次检查到更新后的 GitHub 说明时，应替换旧内容而不是重复追加。
            info.PublishedAt = "2027-02-04T12:00:00+08:00";
            info.Notes = "- 重新编辑后的说明";
            ReleaseNotesCache.MergeLatest(path, info);
            loaded = ReleaseNotesCache.Load(path);
            Check("notesCache.mergeEdited", loaded.Length == 2 && loaded[0].Tag == "v9.9.11" && loaded[0].Item(0) == "• 重新编辑后的说明" && loaded[1].Tag == "v9.9.10", "count=" + loaded.Length + " first=" + (loaded.Length > 0 ? loaded[0].Item(0) : ""));

            var failed = new UpdateInfo(); failed.Ok = false; failed.Latest = "v0.0.1"; failed.Notes = "- 失败结果";
            ReleaseNotesCache.MergeLatest(path, failed);
            loaded = ReleaseNotesCache.Load(path);
            Check("notesCache.failedUpdateIgnored", loaded.Length == 2 && loaded[0].Tag == "v9.9.11" && loaded[0].Item(0) == "• 重新编辑后的说明", "count=" + loaded.Length);

            File.WriteAllText(path, "not-json", Encoding.UTF8);
            loaded = ReleaseNotesCache.Load(path);
            Check("notesCache.invalidJson", loaded.Length == 0, "count=" + loaded.Length);
        }

        private static void TestPackageAndDownload(string workspace)
        {
            Section("自动更新 更新包与下载");
            byte[] exeBytes = File.ReadAllBytes(Application.ExecutablePath);
            string exeSha = Sha256Hex(exeBytes);
            string zipDir = Path.Combine(workspace, "test-zips");
            Directory.CreateDirectory(zipDir);
            string zipPath = Path.Combine(zipDir, "valid.zip");
            MakeZip(zipPath,
                new[] { "LumenGuard.exe", "tools/PresentMon.exe", "docs/new.txt" },
                new[] { exeBytes, Encoding.UTF8.GetBytes("presentmon"), Encoding.UTF8.GetBytes("docs-new") });

            string stageDir = UpdateInstaller.StagingDir("stage-ok");
            string error;
            bool staged = UpdatePackage.Stage(zipPath, App.Version, stageDir, out error);
            Check("update.stageValid", staged, error ?? "");
            Check("update.stageFiles", File.Exists(Path.Combine(stageDir, "LumenGuard.exe"))
                && File.Exists(Path.Combine(stageDir, "tools", "PresentMon.exe"))
                && File.Exists(Path.Combine(stageDir, "docs", "new.txt"))
                && UpdateService.Sha256File(Path.Combine(stageDir, "LumenGuard.exe")) == exeSha);

            string slipZip = Path.Combine(zipDir, "slip.zip");
            MakeZip(slipZip,
                new[] { "../evil.txt", "LumenGuard.exe" },
                new[] { Encoding.UTF8.GetBytes("evil"), exeBytes });
            string slipDir = UpdateInstaller.StagingDir("stage-slip");
            staged = UpdatePackage.Stage(slipZip, App.Version, slipDir, out error);
            Check("update.stageRejectsTraversal", !staged && !string.IsNullOrEmpty(error)
                && !File.Exists(Path.Combine(UpdateInstaller.StagingRoot, "evil.txt"))
                && !File.Exists(Path.Combine(workspace, "evil.txt")), error ?? "");

            string missingZip = Path.Combine(zipDir, "missing.zip");
            MakeZip(missingZip, new[] { "readme.txt" }, new[] { Encoding.UTF8.GetBytes("readme") });
            staged = UpdatePackage.Stage(missingZip, App.Version, UpdateInstaller.StagingDir("stage-missing"), out error);
            Check("update.stageRejectsMissingExe", !staged && !string.IsNullOrEmpty(error) && error.IndexOf("LumenGuard.exe") >= 0, error ?? "");

            string wrongZip = Path.Combine(zipDir, "wrong.zip");
            MakeZip(wrongZip, new[] { "LumenGuard.exe" }, new[] { Encoding.UTF8.GetBytes("not a PE file") });
            staged = UpdatePackage.Stage(wrongZip, App.Version, UpdateInstaller.StagingDir("stage-wrong"), out error);
            Check("update.stageRejectsWrongExe", !staged && !string.IsNullOrEmpty(error), error ?? "");

            byte[] zipBytes = File.ReadAllBytes(zipPath);
            string zipSha = Sha256Hex(zipBytes);
            using (var server = new TinyHttpServer(zipBytes))
            {
                var info = new UpdateInfo();
                info.Ok = true; info.Newer = true; info.Latest = "99.2.1";
                info.DownloadUrl = "http://127.0.0.1:" + server.Port + "/LumenGuard-win64.zip";
                info.Sha256 = zipSha; info.Size = zipBytes.Length;
                string dest = Path.Combine(workspace, "downloads", "test-download.zip");
                try { if (File.Exists(dest)) File.Delete(dest); } catch { }
                bool downloadOk = false;
                string downloadErr = null;
                long[] seen = new long[2];
                var signal = new ManualResetEvent(false);
                UpdateService.DownloadAsync(info, dest, delegate(long read, long total)
                {
                    seen[0] = read;
                    seen[1] = total;
                }, delegate(bool ok, string err)
                {
                    downloadOk = ok;
                    downloadErr = err;
                    signal.Set();
                });
                bool finished = signal.WaitOne(15000);
                Check("update.downloadSuccess", finished && downloadOk && File.Exists(dest), downloadErr ?? (finished ? "" : "timeout"));
                Check("update.downloadHash", File.Exists(dest) && UpdateService.Sha256File(dest) == zipSha);
                Check("update.downloadProgress", seen[0] > 0 && seen[1] == zipBytes.Length, "seen=" + seen[0] + "/" + seen[1] + " size=" + zipBytes.Length);

                var bad = new UpdateInfo();
                bad.Ok = true; bad.Newer = true; bad.Latest = "99.2.1";
                bad.DownloadUrl = info.DownloadUrl;
                bad.Sha256 = new string('0', 64);
                string badDest = Path.Combine(workspace, "downloads", "test-bad.zip");
                try { if (File.Exists(badDest)) File.Delete(badDest); } catch { }
                bool badOk = true;
                string badErr = null;
                var badSignal = new ManualResetEvent(false);
                UpdateService.DownloadAsync(bad, badDest, null, delegate(bool ok, string err)
                {
                    badOk = ok;
                    badErr = err;
                    badSignal.Set();
                });
                finished = badSignal.WaitOne(15000);
                Check("update.downloadRejectsHash", finished && !badOk && !File.Exists(badDest)
                    && badErr != null && badErr.IndexOf("SHA-256") >= 0, badErr ?? (finished ? "" : "timeout"));
            }
        }

        private static void TestApplyAndRollback(string workspace)
        {
            Section("自动更新 替换与回滚");
            byte[] exeBytes = File.ReadAllBytes(Application.ExecutablePath);
            string exeSha = Sha256Hex(exeBytes);

            string install = Path.Combine(workspace, "test-install-ok");
            string stage = Path.Combine(UpdateInstaller.StagingRoot, "apply-ok");
            string backup = Path.Combine(UpdateInstaller.BackupsRoot, "apply-ok");
            Directory.CreateDirectory(Path.Combine(install, "tools"));
            Directory.CreateDirectory(stage);
            Directory.CreateDirectory(Path.Combine(stage, "tools"));
            CopyFile(Application.ExecutablePath, Path.Combine(install, "LumenGuard.exe"));
            CopyFile(Application.ExecutablePath, Path.Combine(stage, "LumenGuard.exe"));
            WriteText(Path.Combine(install, "old.txt"), "old");
            WriteText(Path.Combine(install, "tools", "old.txt"), "tool-old");
            WriteText(Path.Combine(stage, "new.txt"), "new");
            WriteText(Path.Combine(stage, "tools", "old.txt"), "tool-new");
            WriteText(Path.Combine(stage, "tools", "new.txt"), "tool-new");
            var plan = new UpdatePlan();
            plan.InstallDir = install; plan.ExeName = "LumenGuard.exe";
            plan.StagingDir = stage; plan.BackupDir = backup;
            plan.Version = App.Version; plan.WaitPid = 0; plan.Restart = false;
            string error;
            bool applied = UpdateInstaller.ApplyPlan(plan, out error);
            Check("update.applyOk", applied, error ?? "");
            Check("update.applyFiles", File.ReadAllText(Path.Combine(install, "new.txt")) == "new"
                && File.ReadAllText(Path.Combine(install, "old.txt")) == "old"
                && File.ReadAllText(Path.Combine(install, "tools", "old.txt")) == "tool-new"
                && File.ReadAllText(Path.Combine(install, "tools", "new.txt")) == "tool-new"
                && UpdateService.Sha256File(Path.Combine(install, "LumenGuard.exe")) == exeSha);
            Check("update.applyBackup", File.Exists(Path.Combine(backup, "LumenGuard.exe"))
                && File.ReadAllText(Path.Combine(backup, "tools", "old.txt")) == "tool-old");

            string installF = Path.Combine(workspace, "test-install-fail");
            string stageF = Path.Combine(UpdateInstaller.StagingRoot, "apply-fail");
            string backupF = Path.Combine(UpdateInstaller.BackupsRoot, "apply-fail");
            Directory.CreateDirectory(Path.Combine(installF, "tools"));
            Directory.CreateDirectory(stageF);
            Directory.CreateDirectory(Path.Combine(stageF, "tools"));
            CopyFile(Application.ExecutablePath, Path.Combine(installF, "LumenGuard.exe"));
            CopyFile(Application.ExecutablePath, Path.Combine(stageF, "LumenGuard.exe"));
            WriteText(Path.Combine(installF, "keep.txt"), "old");
            WriteText(Path.Combine(installF, "zz-locked.txt"), "locked");
            WriteText(Path.Combine(installF, "tools", "keep.txt"), "tool-old");
            WriteText(Path.Combine(stageF, "a-new.txt"), "new");
            WriteText(Path.Combine(stageF, "keep.txt"), "new");
            WriteText(Path.Combine(stageF, "zz-locked.txt"), "new");
            WriteText(Path.Combine(stageF, "tools", "keep.txt"), "tool-new");
            var planF = new UpdatePlan();
            planF.InstallDir = installF; planF.ExeName = "LumenGuard.exe";
            planF.StagingDir = stageF; planF.BackupDir = backupF;
            planF.Version = App.Version; planF.WaitPid = 0; planF.Restart = false;
            string failError = null;
            bool appliedF;
            using (var hold = new FileStream(Path.Combine(installF, "zz-locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                appliedF = UpdateInstaller.ApplyPlan(planF, out failError);
            }
            Check("update.rollbackDetectsFailure", !appliedF && failError != null && failError.IndexOf("已还原旧版本") >= 0, failError ?? "");
            Check("update.rollbackRestores", appliedF == false
                && File.Exists(Path.Combine(installF, "LumenGuard.exe"))
                && UpdateService.Sha256File(Path.Combine(installF, "LumenGuard.exe")) == exeSha
                && File.ReadAllText(Path.Combine(installF, "keep.txt")) == "old"
                && File.ReadAllText(Path.Combine(installF, "tools", "keep.txt")) == "tool-old"
                && File.ReadAllText(Path.Combine(installF, "zz-locked.txt")) == "locked"
                && !File.Exists(Path.Combine(installF, "a-new.txt"))
                && !File.Exists(Path.Combine(installF, "LumenGuard.exe.lgupdate.tmp")));

            string outsidePlan = Path.Combine(workspace, "outside-plan.json");
            File.WriteAllText(outsidePlan, "{}", new UTF8Encoding(false));
            UpdateInstaller.LoadPlan(outsidePlan, out error);
            Check("update.planRejectsOutside", !string.IsNullOrEmpty(error));
        }

        private static void TestHelperProcess(string workspace)
        {
            Section("自动更新 独立更新器进程");
            Process dummy = null;
            try
            {
                string install = Path.Combine(workspace, "test-install-helper");
                string stage = Path.Combine(UpdateInstaller.StagingRoot, "helper-test");
                string backup = Path.Combine(UpdateInstaller.BackupsRoot, "helper-test");
                string planPath = Path.Combine(UpdateInstaller.PlansDir, "helper-test.json");
                Directory.CreateDirectory(install);
                Directory.CreateDirectory(stage);
                Directory.CreateDirectory(UpdateInstaller.PlansDir);
                CopyFile(Application.ExecutablePath, Path.Combine(install, "LumenGuard.exe"));
                CopyFile(Application.ExecutablePath, Path.Combine(stage, "LumenGuard.exe"));
                WriteText(Path.Combine(install, "old.txt"), "old");
                WriteText(Path.Combine(stage, "new.txt"), "helper-new");
                string dummyZip = UpdateInstaller.DownloadZipPath(App.Version);
                Directory.CreateDirectory(Path.GetDirectoryName(dummyZip));
                WriteText(dummyZip, "dummy-zip");

                string comspec = Environment.GetEnvironmentVariable("ComSpec");
                if (string.IsNullOrEmpty(comspec)) comspec = "cmd.exe";
                var dpsi = new ProcessStartInfo(comspec, "/c ping -n 2 127.0.0.1 >nul");
                dpsi.UseShellExecute = false; dpsi.CreateNoWindow = true;
                dummy = Process.Start(dpsi);
                int waitPid = dummy == null ? 0 : dummy.Id;

                var plan = new UpdatePlan();
                plan.InstallDir = install; plan.ExeName = "LumenGuard.exe";
                plan.StagingDir = stage; plan.BackupDir = backup;
                plan.ZipPath = dummyZip; plan.Version = App.Version;
                plan.WaitPid = waitPid; plan.Restart = false;
                WritePlanJson(planPath, plan);

                var hpsi = new ProcessStartInfo(Application.ExecutablePath,
                    "--apply-update \"" + planPath + "\" \"" + workspace + "\"");
                hpsi.UseShellExecute = false; hpsi.CreateNoWindow = true; hpsi.WorkingDirectory = workspace;
                Process helper = Process.Start(hpsi);
                bool exited = helper != null && helper.WaitForExit(70000);
                if (helper != null && !exited) { try { helper.Kill(); } catch { } }
                int code = exited ? helper.ExitCode : -1;
                UpdateApplyStatus status = UpdateInstaller.ConsumeResult();
                Check("update.helperExit", helper != null && exited && code == 0, "code=" + code + " exited=" + exited);
                Check("update.helperInstalled", File.Exists(Path.Combine(install, "new.txt"))
                    && File.ReadAllText(Path.Combine(install, "new.txt")) == "helper-new"
                    && File.ReadAllText(Path.Combine(install, "old.txt")) == "old"
                    && UpdateService.Sha256File(Path.Combine(install, "LumenGuard.exe")) == Sha256Hex(File.ReadAllBytes(Application.ExecutablePath)));
                Check("update.helperResult", status != null && status.Ok && UpdateService.SameVersion(status.Version, App.Version),
                    status == null ? "null" : status.Message);
                Check("update.helperCleanup", !File.Exists(planPath) && !Directory.Exists(stage) && !File.Exists(dummyZip));
                Check("update.helperBackup", File.Exists(Path.Combine(backup, "LumenGuard.exe"))
                    && UpdateService.Sha256File(Path.Combine(backup, "LumenGuard.exe")) == Sha256Hex(File.ReadAllBytes(Application.ExecutablePath)));
                if (helper != null) helper.Dispose();
            }
            catch (Exception ex)
            {
                Check("update.helperException", false, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (dummy != null)
                {
                    try { if (!dummy.HasExited) dummy.WaitForExit(3000); } catch { }
                    try { dummy.Dispose(); } catch { }
                }
            }
        }

        private static void MakeZip(string path, string[] names, byte[][] bodies)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(path)) File.Delete(path);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                for (int i = 0; i < names.Length; i++)
                {
                    ZipArchiveEntry entry = zip.CreateEntry(names[i], CompressionLevel.Optimal);
                    using (Stream stream = entry.Open())
                        stream.Write(bodies[i], 0, bodies[i].Length);
                }
            }
        }

        private static void WritePlanJson(string path, UpdatePlan plan)
        {
            var settings = new DataContractJsonSerializerSettings();
            settings.EmitTypeInformation = EmitTypeInformation.Never;
            var serializer = new DataContractJsonSerializer(typeof(UpdatePlan), settings);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                serializer.WriteObject(fs, plan);
        }

        private static void CopyFile(string source, string destination)
        {
            string dir = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(source, destination, true);
        }

        private static void WriteText(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        private static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private sealed class TinyHttpServer : IDisposable
        {
            private readonly TcpListener listener;
            private readonly Thread thread;
            private readonly byte[] body;
            private volatile bool stopping;
            public readonly int Port;

            public TinyHttpServer(byte[] body)
            {
                this.body = body;
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(Loop);
                thread.IsBackground = true;
                thread.Start();
            }

            private void Loop()
            {
                while (!stopping)
                {
                    try
                    {
                        using (TcpClient client = listener.AcceptTcpClient())
                        using (NetworkStream stream = client.GetStream())
                        {
                            client.ReceiveTimeout = 5000;
                            client.SendTimeout = 5000;
                            var buffer = new byte[4096];
                            var seen = new MemoryStream();
                            int read;
                            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                seen.Write(buffer, 0, read);
                                if (EndsWithHeader(seen) || seen.Length > 65536) break;
                            }
                            byte[] header = Encoding.ASCII.GetBytes(
                                "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: "
                                + body.Length + "\r\nConnection: close\r\n\r\n");
                            stream.Write(header, 0, header.Length);
                            stream.Write(body, 0, body.Length);
                            stream.Flush();
                        }
                    }
                    catch (SocketException) { if (stopping) break; }
                    catch (IOException) { if (stopping) break; }
                    catch { if (stopping) break; }
                }
            }

            private static bool EndsWithHeader(MemoryStream stream)
            {
                int length = (int)stream.Length;
                if (length < 4) return false;
                byte[] data = stream.GetBuffer();
                return data[length - 4] == 13 && data[length - 3] == 10
                    && data[length - 2] == 13 && data[length - 1] == 10;
            }

            public void Dispose()
            {
                stopping = true;
                try { listener.Stop(); } catch { }
                try { thread.Join(1500); } catch { }
            }
        }
    }
}

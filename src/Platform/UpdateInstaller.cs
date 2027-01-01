// 文件用途 解压更新包并执行自动替换 备份 回滚和重启

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    [DataContract]
    internal sealed class UpdatePlan
    {
        [DataMember(Name = "install_dir")] public string InstallDir;
        [DataMember(Name = "exe_name")] public string ExeName;
        [DataMember(Name = "staging_dir")] public string StagingDir;
        [DataMember(Name = "backup_dir")] public string BackupDir;
        [DataMember(Name = "zip_path")] public string ZipPath;
        [DataMember(Name = "version")] public string Version;
        [DataMember(Name = "wait_pid")] public int WaitPid;
        [DataMember(Name = "restart")] public bool Restart;
    }

    [DataContract]
    internal sealed class UpdateApplyStatus
    {
        [DataMember(Name = "ok")] public bool Ok;
        [DataMember(Name = "version")] public string Version;
        [DataMember(Name = "message")] public string Message;
        [DataMember(Name = "time_utc")] public string TimeUtc;
    }

    internal static class UpdatePackage
    {
        private const int MaxEntries = 2000;
        private const long MaxTotalBytes = 256L * 1024 * 1024;
        private const long MaxEntryBytes = 128L * 1024 * 1024;
        private const string MainExeName = "LumenGuard.exe";

        public static bool Stage(string zipPath, string version, string stagingDir, out string error)
        {
            error = null;
            string root = Path.GetFullPath(stagingDir);
            try
            {
                if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                {
                    error = "更新包不存在";
                    return false;
                }
                if (!UpdateInstaller.IsUnder(root, UpdateInstaller.StagingRoot))
                {
                    error = "更新临时目录不受信任";
                    return false;
                }
                UpdateInstaller.TryDeleteDirectory(root);
                Directory.CreateDirectory(root);

                using (var stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    if (archive.Entries.Count > MaxEntries)
                        throw new InvalidDataException("更新包文件数量异常");
                    long total = 0;
                    for (int i = 0; i < archive.Entries.Count; i++)
                    {
                        ZipArchiveEntry entry = archive.Entries[i];
                        string relative;
                        string destination;
                        if (!TryZipPath(root, entry.FullName, out relative, out destination))
                            throw new InvalidDataException("更新包包含无效路径 " + entry.FullName);
                        bool directoryEntry = entry.FullName.EndsWith("/", StringComparison.Ordinal)
                            || entry.FullName.EndsWith("\\", StringComparison.Ordinal);
                        if (directoryEntry)
                        {
                            Directory.CreateDirectory(destination);
                            continue;
                        }
                        total += entry.Length;
                        if (entry.Length > MaxEntryBytes || total > MaxTotalBytes)
                            throw new InvalidDataException("更新包解压后体积异常");
                        string parent = Path.GetDirectoryName(destination);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        using (Stream input = entry.Open())
                        using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            var buffer = new byte[81920];
                            int read;
                            long written = 0;
                            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                written += read;
                                if (written > MaxEntryBytes) throw new InvalidDataException("更新包文件体积异常");
                                output.Write(buffer, 0, read);
                            }
                        }
                    }
                }

                string exePath = Path.Combine(root, MainExeName);
                if (!File.Exists(exePath))
                {
                    error = "更新包根目录缺少 " + MainExeName + "，请直接把程序文件放在压缩包根目录";
                    UpdateInstaller.TryDeleteDirectory(root);
                    return false;
                }
                string actualVersion = FileVersionInfo.GetVersionInfo(exePath).FileVersion;
                if (!UpdateService.SameVersion(actualVersion, version))
                {
                    error = "更新包版本与发布版本不一致（程序 " + (actualVersion ?? "未知") + "，发布 " + version + "）";
                    UpdateInstaller.TryDeleteDirectory(root);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "解压更新包失败：" + ex.Message;
                UpdateInstaller.TryDeleteDirectory(root);
                return false;
            }
        }

        private static bool TryZipPath(string root, string entryName, out string relative, out string destination)
        {
            relative = null;
            destination = null;
            if (string.IsNullOrEmpty(entryName)) return false;
            string name = entryName.Replace('/', '\\');
            if (Path.IsPathRooted(name) || name.StartsWith("\\", StringComparison.Ordinal)) return false;
            string[] parts = name.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part == "." || part == "..") return false;
                if (part.IndexOf(':') >= 0) return false;
                if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            }
            relative = string.Join("\\", parts);
            destination = Path.GetFullPath(Path.Combine(root, relative));
            return destination.Length > root.Length && destination.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class UpdateInstaller
    {
        private static string workspaceOverride;

        public static string WorkspaceRoot
        {
            get
            {
                if (!string.IsNullOrEmpty(workspaceOverride)) return workspaceOverride;
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
                return Path.Combine(local, "LumenGuard", "Updates");
            }
        }

        internal static void OverrideWorkspaceForTests(string path) { workspaceOverride = path; }

        public static string DownloadsDir { get { return Path.Combine(WorkspaceRoot, "downloads"); } }
        public static string StagingRoot { get { return Path.Combine(WorkspaceRoot, "staging"); } }
        public static string PlansDir { get { return Path.Combine(WorkspaceRoot, "plans"); } }
        public static string BackupsRoot { get { return Path.Combine(WorkspaceRoot, "backups"); } }
        public static string RunnerDir { get { return Path.Combine(WorkspaceRoot, "runner"); } }
        public static string ResultPath { get { return Path.Combine(WorkspaceRoot, "result.json"); } }
        public static string LogPath { get { return Path.Combine(WorkspaceRoot, "update.log"); } }

        public static string DownloadZipPath(string version)
        {
            return Path.Combine(DownloadsDir, "LumenGuard-" + SafeVersion(version) + "-win64.zip");
        }

        public static string StagingDir(string version)
        {
            return Path.Combine(StagingRoot, SafeVersion(version));
        }

        public static bool StartInstall(UpdateInfo info, string zipPath, string stagingDir, out string error)
        {
            error = null;
            if (info == null || !info.CanInstall)
            {
                error = "更新信息不完整，无法启动自动安装";
                return false;
            }
            try
            {
                if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                {
                    error = "更新包不存在";
                    return false;
                }
                if (!IsUnder(zipPath, DownloadsDir))
                {
                    error = "更新包不在下载目录中";
                    return false;
                }
                if (string.IsNullOrEmpty(stagingDir) || !IsUnder(stagingDir, StagingRoot))
                {
                    error = "更新临时目录不受信任";
                    return false;
                }
                string installDir = Path.GetFullPath(Path.GetDirectoryName(Application.ExecutablePath));
                string exeName = Path.GetFileName(Application.ExecutablePath);
                string stagedExe = Path.Combine(Path.GetFullPath(stagingDir), "LumenGuard.exe");
                if (!File.Exists(Path.Combine(installDir, exeName)) || !File.Exists(stagedExe))
                {
                    error = "待安装程序或已安装程序不存在";
                    return false;
                }
                string stagedVersion = FileVersionInfo.GetVersionInfo(stagedExe).FileVersion;
                if (!UpdateService.SameVersion(stagedVersion, info.Latest))
                {
                    error = "更新包版本与发布版本不一致";
                    return false;
                }

                Directory.CreateDirectory(DownloadsDir);
                Directory.CreateDirectory(StagingRoot);
                Directory.CreateDirectory(PlansDir);
                Directory.CreateDirectory(BackupsRoot);
                Directory.CreateDirectory(RunnerDir);

                string stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                string planPath = Path.Combine(PlansDir, "update-" + stamp + ".json");
                string backupDir = Path.Combine(BackupsRoot, SafeVersion(info.Latest) + "-" + stamp);
                string runnerPath = Path.Combine(RunnerDir, "LumenGuard-Updater-" + Process.GetCurrentProcess().Id + "-" + stamp + ".exe");
                var plan = new UpdatePlan();
                plan.InstallDir = installDir;
                plan.ExeName = exeName;
                plan.StagingDir = Path.GetFullPath(stagingDir);
                plan.BackupDir = backupDir;
                plan.ZipPath = Path.GetFullPath(zipPath);
                plan.Version = info.Latest;
                plan.WaitPid = Process.GetCurrentProcess().Id;
                plan.Restart = true;

                try { File.Copy(Application.ExecutablePath, runnerPath, true); }
                catch (Exception ex)
                {
                    error = "无法创建更新器：" + ex.Message;
                    TryDeleteFile(runnerPath);
                    return false;
                }
                try { WriteJson(planPath, plan); }
                catch (Exception ex)
                {
                    error = "无法写入更新计划：" + ex.Message;
                    TryDeleteFile(runnerPath);
                    TryDeleteFile(planPath);
                    return false;
                }

                try
                {
                    string updaterArgs = "--apply-update \"" + planPath + "\"";
                    if (!string.IsNullOrEmpty(workspaceOverride))
                        updaterArgs += " \"" + workspaceOverride + "\"";
                    var psi = new ProcessStartInfo(runnerPath, updaterArgs);
                    psi.UseShellExecute = false;
                    psi.WorkingDirectory = WorkspaceRoot;
                    psi.CreateNoWindow = true;
                    using (Process.Start(psi)) { }
                }
                catch (Exception ex)
                {
                    error = "无法启动更新器：" + ex.Message;
                    TryDeleteFile(runnerPath);
                    TryDeleteFile(planPath);
                    return false;
                }
                AppendLog("更新器已启动 目标版本 " + info.Latest + " 计划 " + planPath);
                return true;
            }
            catch (Exception ex)
            {
                error = "启动自动安装失败：" + ex.Message;
                return false;
            }
        }

        public static int RunApply(string planPath)
        {
            UpdatePlan plan = null;
            try
            {
                string planError;
                plan = LoadPlan(planPath, out planError);
                if (plan == null)
                {
                    AppendLog("更新计划无效：" + planError);
                    return 1;
                }

                if (plan.WaitPid > 0)
                {
                    try
                    {
                        Process old = Process.GetProcessById(plan.WaitPid);
                        if (!old.WaitForExit(60000))
                        {
                            AppendLog("等待旧版本退出超时，已取消更新");
                            return 2;
                        }
                    }
                    catch (ArgumentException) { }
                }

                string applyError;
                bool ok = ApplyPlan(plan, out applyError);
                if (ok)
                {
                    TryDeleteFile(planPath);
                    TryDeleteFile(plan.ZipPath);
                    TryDeleteDirectory(plan.StagingDir);
                    WriteResult(true, plan.Version, "更新完成");
                    AppendLog("自动更新完成 " + plan.Version + " 安装目录 " + plan.InstallDir);
                    if (plan.Restart) StartApp(plan);
                    return 0;
                }

                AppendLog("自动更新失败：" + applyError);
                WriteResult(false, plan.Version, applyError);
                bool restarted = false;
                if (plan.Restart) restarted = StartApp(plan);
                AppendLog(restarted ? "已重新启动旧版本" : "旧版本未能自动重新启动");
                return 1;
            }
            catch (Exception ex)
            {
                AppendLog("更新器异常：" + ex.Message);
                try { WriteResult(false, plan == null ? "" : plan.Version, ex.Message); } catch { }
                if (plan != null && plan.Restart) StartApp(plan);
                return 1;
            }
        }

        internal static bool ApplyPlan(UpdatePlan plan, out string error)
        {
            error = null;
            string stage = Path.GetFullPath(plan.StagingDir);
            string install = Path.GetFullPath(plan.InstallDir);
            string backup = Path.GetFullPath(plan.BackupDir);
            string stagingExe = Path.Combine(stage, plan.ExeName);
            string installExe = Path.Combine(install, plan.ExeName);
            if (!File.Exists(stagingExe) || !File.Exists(installExe))
            {
                error = "待安装程序或已安装程序不存在";
                return false;
            }

            string[] files = Directory.GetFiles(stage, "*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            var backedUp = new List<string>();
            var created = new List<string>();
            try
            {
                Directory.CreateDirectory(backup);
                for (int i = 0; i < files.Length; i++)
                {
                    string source = files[i];
                    string relative = source.Substring(stage.Length).TrimStart('\\');
                    string destination = Path.GetFullPath(Path.Combine(install, relative));
                    if (!IsUnder(destination, install))
                        throw new InvalidDataException("更新文件路径超出安装目录 " + relative);
                    string parent = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    if (File.Exists(destination))
                    {
                        string backupPath = Path.GetFullPath(Path.Combine(backup, relative));
                        string backupParent = Path.GetDirectoryName(backupPath);
                        if (!string.IsNullOrEmpty(backupParent)) Directory.CreateDirectory(backupParent);
                        File.Copy(destination, backupPath, true);
                        backedUp.Add(relative);
                    }
                    else
                    {
                        created.Add(relative);
                    }
                    CopyReplace(source, destination);
                }

                if (!string.Equals(UpdateService.Sha256File(installExe), UpdateService.Sha256File(stagingExe), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("安装后的主程序校验失败");
                return true;
            }
            catch (Exception ex)
            {
                bool rollbackOk = true;
                for (int i = 0; i < backedUp.Count; i++)
                {
                    try
                    {
                        string relative = backedUp[i];
                        string backupPath = Path.Combine(backup, relative);
                        string destination = Path.Combine(install, relative);
                        string parent = Path.GetDirectoryName(destination);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        CopyReplace(backupPath, destination);
                    }
                    catch { rollbackOk = false; }
                }
                for (int i = 0; i < created.Count; i++)
                {
                    try
                    {
                        string destination = Path.Combine(install, created[i]);
                        if (File.Exists(destination)) File.Delete(destination);
                    }
                    catch { rollbackOk = false; }
                }
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        string relative = files[i].Substring(stage.Length).TrimStart('\\');
                        string temp = Path.Combine(install, relative) + ".lgupdate.tmp";
                        if (File.Exists(temp)) File.Delete(temp);
                    }
                    catch { }
                }
                error = "替换更新文件失败：" + ex.Message
                    + (rollbackOk ? "；已还原旧版本" : "；自动回滚未完成，备份位于 " + backup);
                return false;
            }
        }

        private static void CopyReplace(string source, string destination)
        {
            string temp = destination + ".lgupdate.tmp";
            try
            {
                File.Copy(source, temp, true);
                if (File.Exists(destination))
                {
                    try { File.Replace(temp, destination, null); }
                    catch
                    {
                        File.Copy(temp, destination, true);
                        File.Delete(temp);
                    }
                }
                else
                {
                    File.Move(temp, destination);
                }
                TryDeleteFile(temp);
            }
            catch
            {
                TryDeleteFile(temp);
                throw;
            }
        }

        internal static UpdatePlan LoadPlan(string planPath, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(planPath) || !File.Exists(planPath))
                {
                    error = "更新计划不存在";
                    return null;
                }
                string fullPath = Path.GetFullPath(planPath);
                if (!IsUnder(fullPath, PlansDir))
                {
                    error = "更新计划位置不受信任";
                    return null;
                }
                UpdatePlan plan = UpdateService.ParseJson<UpdatePlan>(File.ReadAllText(fullPath, Encoding.UTF8));
                if (plan == null)
                {
                    error = "更新计划内容为空";
                    return null;
                }
                if (string.IsNullOrEmpty(plan.InstallDir) || !Directory.Exists(plan.InstallDir))
                {
                    error = "安装目录不存在";
                    return null;
                }
                if (string.IsNullOrEmpty(plan.ExeName) || !IsSafeFileName(plan.ExeName))
                {
                    error = "主程序名称无效";
                    return null;
                }
                string install = Path.GetFullPath(plan.InstallDir);
                string installExe = Path.Combine(install, plan.ExeName);
                if (!File.Exists(installExe))
                {
                    error = "安装目录中找不到 " + plan.ExeName;
                    return null;
                }
                if (string.IsNullOrEmpty(plan.StagingDir) || !IsUnder(plan.StagingDir, StagingRoot) || !Directory.Exists(plan.StagingDir))
                {
                    error = "更新临时目录无效";
                    return null;
                }
                if (string.IsNullOrEmpty(plan.BackupDir) || !IsUnder(plan.BackupDir, BackupsRoot))
                {
                    error = "备份目录无效";
                    return null;
                }
                if (string.IsNullOrEmpty(plan.Version))
                {
                    error = "更新版本为空";
                    return null;
                }
                string stagedExe = Path.Combine(Path.GetFullPath(plan.StagingDir), "LumenGuard.exe");
                if (!File.Exists(stagedExe))
                {
                    error = "更新临时目录缺少 LumenGuard.exe";
                    return null;
                }
                string stagedVersion = FileVersionInfo.GetVersionInfo(stagedExe).FileVersion;
                if (!UpdateService.SameVersion(stagedVersion, plan.Version))
                {
                    error = "更新包版本与发布版本不一致";
                    return null;
                }
                plan.InstallDir = install;
                plan.StagingDir = Path.GetFullPath(plan.StagingDir);
                plan.BackupDir = Path.GetFullPath(plan.BackupDir);
                if (!string.IsNullOrEmpty(plan.ZipPath) && !IsUnder(plan.ZipPath, DownloadsDir))
                    plan.ZipPath = null;
                return plan;
            }
            catch (Exception ex)
            {
                error = "读取更新计划失败：" + ex.Message;
                return null;
            }
        }

        private static bool StartApp(UpdatePlan plan)
        {
            try
            {
                string exe = Path.Combine(Path.GetFullPath(plan.InstallDir), plan.ExeName);
                if (!File.Exists(exe)) return false;
                var psi = new ProcessStartInfo(exe);
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = false;
                using (Process.Start(psi)) { }
                return true;
            }
            catch { return false; }
        }

        public static UpdateApplyStatus ConsumeResult()
        {
            string path = ResultPath;
            if (!File.Exists(path)) return null;
            try
            {
                DateTime written = File.GetLastWriteTimeUtc(path);
                string text = File.ReadAllText(path, Encoding.UTF8);
                File.Delete(path);
                if (DateTime.UtcNow - written > TimeSpan.FromMinutes(30)) return null;
                return UpdateService.ParseJson<UpdateApplyStatus>(text);
            }
            catch { return null; }
        }

        public static void CleanupWorkspace()
        {
            try
            {
                DateTime cutoff = DateTime.UtcNow.AddDays(-1);
                if (Directory.Exists(StagingRoot))
                    foreach (string dir in Directory.GetDirectories(StagingRoot))
                        try { if (Directory.GetLastWriteTimeUtc(dir) < cutoff) TryDeleteDirectory(dir); } catch { }
                if (Directory.Exists(PlansDir))
                    foreach (string file in Directory.GetFiles(PlansDir, "*.json"))
                        try { if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file); } catch { }
                if (Directory.Exists(RunnerDir))
                    foreach (string file in Directory.GetFiles(RunnerDir, "*.exe"))
                        try { if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file); } catch { }
                if (Directory.Exists(BackupsRoot))
                {
                    string[] backups = Directory.GetDirectories(BackupsRoot);
                    Array.Sort(backups, delegate(string a, string b) {
                        return Directory.GetLastWriteTimeUtc(b).CompareTo(Directory.GetLastWriteTimeUtc(a));
                    });
                    for (int i = 3; i < backups.Length; i++) TryDeleteDirectory(backups[i]);
                }
            }
            catch { }
        }

        private static void WriteResult(bool ok, string version, string message)
        {
            var status = new UpdateApplyStatus();
            status.Ok = ok;
            status.Version = version ?? "";
            status.Message = message ?? "";
            status.TimeUtc = DateTime.UtcNow.ToString("o");
            try { WriteJson(ResultPath, status); } catch { }
        }

        private static void WriteJson<T>(string path, T value)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var settings = new DataContractJsonSerializerSettings();
            settings.EmitTypeInformation = EmitTypeInformation.Never;
            var serializer = new DataContractJsonSerializer(typeof(T), settings);
            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                serializer.WriteObject(ms, value);
                bytes = ms.ToArray();
            }
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        private static void AppendLog(string message)
        {
            try
            {
                Directory.CreateDirectory(WorkspaceRoot);
                File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private static string SafeVersion(string version)
        {
            string value = (version ?? "").Trim().TrimStart('v', 'V');
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return string.IsNullOrEmpty(value) ? "unknown" : value;
        }

        private static bool IsSafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0) return false;
            if (name == "." || name == "..") return false;
            return name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        internal static bool IsUnder(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullPath = Path.GetFullPath(path);
            return fullPath.Length > fullRoot.Length
                && fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        internal static void TryDeleteDirectory(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}

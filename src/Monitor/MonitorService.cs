// 性能监视服务：只对已添加软件（及游戏库游戏）采样 CPU / GPU / 帧率；其它进程不展示、不保存
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class MonitorService : IDisposable
    {
        private sealed class Target
        {
            public string Id, Name;
            public List<string> Paths = new List<string>();
            public List<string> ExeNames = new List<string>();
            public bool IncludeChildren;
        }

        private sealed class CpuMark { public long Creation; public long Cpu; }

        private readonly string filePath;
        private readonly GameMode gameMode;
        private readonly bool previewOnly;
        private readonly object sync = new object();
        private readonly object tickSync = new object();
        private readonly object framesSync = new object();
        private readonly PdhGpuSampler gpu = new PdhGpuSampler();
        private readonly PresentMonSource frames;
        private readonly Dictionary<string, FrameAccumulator> accumulators = new Dictionary<string, FrameAccumulator>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> runningTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private MonitorSettings settings;
        private volatile Dictionary<string, MonitorFrameSnapshot> snapshots = new Dictionary<string, MonitorFrameSnapshot>(StringComparer.OrdinalIgnoreCase);
        private volatile Dictionary<int, string[]> pidTargets = new Dictionary<int, string[]>();
        private Dictionary<int, CpuMark> cpuPrev = new Dictionary<int, CpuMark>();
        private System.Threading.Timer sampleTimer;
        private volatile bool started;
        private volatile bool disposed;
        private bool gpuOpen;
        private long lastCpuTicks;
        private int logicalProcessors = 1;
        private int sessionId = -1;
        private string helperPath;
        private volatile string frameSourceStatus = "";
        private double lastHelperAttemptSec = -100.0;
        private bool lastHelperStartFailed;
        private bool helperExpected;
        private string lastLoggedDiagnostic = "";

        public event EventHandler Changed;

        public MonitorService(string filePath, GameMode gameMode, bool previewOnly)
        {
            this.filePath = filePath;
            this.gameMode = gameMode;
            this.previewOnly = previewOnly;
            settings = previewOnly ? new MonitorSettings() : MonitorStore.Load(filePath);
            if (!previewOnly)
            {
                helperPath = PresentMonLocator.Find();
                frames = new PresentMonSource(OnFrame, OnFrameDiagnostic);
                try { logicalProcessors = Math.Max(1, Environment.ProcessorCount); } catch { logicalProcessors = 1; }
                try { using (Process self = Process.GetCurrentProcess()) sessionId = self.SessionId; } catch { sessionId = -1; }
            }
        }

        public bool IsPreview { get { return previewOnly; } }
        public bool FrameHelperFound { get { return !string.IsNullOrEmpty(helperPath); } }
        internal bool FrameHelperRunning { get { return frames != null && frames.IsRunning; } }
        internal string FrameDebug { get { return frames == null ? "preview" : ("header=" + frames.HasHeader + " frames=" + frames.FrameCount + " err=" + frames.LastError); } }
        public string FrameHelperPath { get { return helperPath; } }
        public string FrameSourceStatus { get { return frameSourceStatus; } }

        public StringComparer EntryComparer { get { return StringComparer.OrdinalIgnoreCase; } }

        public void Start()
        {
            if (previewOnly || disposed || started) return;
            started = true;
            gpuOpen = gpu.Open();
            frameSourceStatus = helperPath == null ? "未找到 PresentMon 组件，仅显示 CPU / GPU" : "等待已添加的软件运行";
            sampleTimer = new System.Threading.Timer(SampleTick, null, 0, 1000);
            Logger.Log("性能监视启动 已添加=" + GetEntries().Count + " PresentMon=" + (helperPath ?? "未找到"));
        }

        /// <summary>预览/截图模式：使用演示条目与固定快照，不启动采样，不读写真实文件。</summary>
        public void PreparePreview()
        {
            if (!previewOnly) return;
            var e1 = new MonitorEntry(); e1.Id = "preview-escape"; e1.Name = "EscapeFromTarkov"; e1.Path = "E:\\TKF\\EscapeFromTarkov.exe";
            var e2 = new MonitorEntry(); e2.Id = "preview-obs"; e2.Name = "OBS Studio"; e2.Path = "C:\\Program Files\\obs-studio\\bin\\64bit\\obs64.exe";
            lock (sync)
            {
                settings.Entries = new List<MonitorEntry> { e1, e2 };
                settings.ShowOnlyRunning = true;
                settings.SetFields(MonitorFieldCatalog.DefaultFields());
                var map = new Dictionary<string, MonitorFrameSnapshot>(StringComparer.OrdinalIgnoreCase);
                var s = new MonitorFrameSnapshot();
                s.TargetId = e1.Id; s.DisplayName = e1.Name; s.Running = true; s.ProcessCount = 3; s.CpuPercent = 18.2; s.GpuPercent = 87.4; s.MemoryMb = 5120;
                s.FpsAvailable = true; s.CurrentFps = 142.0; s.AvgFps = 138.6; s.OnePercentLow = 96.3; s.PointOnePercentLow = 81.5; s.FrameTimeMs = 7.21; s.Frames = 25600;
                s.FrameSource = "预览"; map[e1.Id] = s;
                var s2 = new MonitorFrameSnapshot(); s2.TargetId = e2.Id; s2.DisplayName = e2.Name; s2.Running = false; map[e2.Id] = s2;
                snapshots = map;
                frameSourceStatus = "预览";
            }
            RaiseChanged();
        }

        // ------------------------------------------------------------ 设置与已添加软件

        public List<MonitorEntry> GetEntries()
        {
            lock (sync)
            {
                var list = new List<MonitorEntry>();
                for (int i = 0; i < settings.Entries.Count; i++)
                {
                    MonitorEntry e = settings.Entries[i];
                    var c = new MonitorEntry(); c.Id = e.Id; c.Name = e.Name; c.Path = e.Path; c.ExcludeChildren = e.ExcludeChildren;
                    list.Add(c);
                }
                return list;
            }
        }

        public List<MetricField> GetFields()
        {
            lock (sync) return settings.GetFields();
        }

        public bool ShowOnlyRunning
        {
            get { lock (sync) return settings.ShowOnlyRunning; }
        }

        public MonitorHudOptions GetHudOptions()
        {
            lock (sync)
            {
                var o = new MonitorHudOptions();
                o.Enabled = !settings.DisableHud;
                o.Corner = settings.HudCorner; o.Columns = settings.HudColumns; o.FontSize = settings.HudFontSize;
                o.OpacityPercent = settings.HudOpacityPercent; o.OffsetX = settings.HudOffsetX; o.OffsetY = settings.HudOffsetY;
                o.TextColor = settings.HudTextColor;
                return o;
            }
        }

        public void SetHudOptions(bool enabled, int corner, int columns, int fontSize, int opacityPercent, int offsetX, int offsetY, int textColor)
        {
            lock (sync)
            {
                settings.DisableHud = !enabled;
                settings.HudCorner = corner < 0 || corner > 3 ? 1 : corner;
                settings.HudColumns = columns == 1 ? 1 : 2;
                settings.HudFontSize = fontSize < 0 || fontSize > 2 ? 1 : fontSize;
                settings.HudOpacityPercent = opacityPercent < 35 ? 35 : (opacityPercent > 100 ? 100 : opacityPercent);
                settings.HudOffsetX = offsetX < 0 ? 0 : (offsetX > 200 ? 200 : offsetX);
                settings.HudOffsetY = offsetY < 0 ? 0 : (offsetY > 200 ? 200 : offsetY);
                settings.HudTextColor = MonitorSettings.NormalizeHudTextColor(textColor);
                settings.Version = 2;
            }
            SaveSettings(); RaiseChanged();
        }

        public int AddPaths(IList<string> paths)
        {
            if (previewOnly || paths == null) return 0;
            int added = 0;
            lock (sync)
            {
                var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < settings.Entries.Count; i++) existing.Add(settings.Entries[i].Path);
                for (int i = 0; i < paths.Count && settings.Entries.Count < 48; i++)
                {
                    string raw = paths[i];
                    if (string.IsNullOrEmpty(raw)) continue;
                    string full;
                    try { full = Path.GetFullPath(raw.Trim()); } catch { continue; }
                    if (!File.Exists(full) || !full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!existing.Add(full)) continue;
                    var e = new MonitorEntry();
                    e.Id = Guid.NewGuid().ToString("N"); e.Path = full; e.Name = Path.GetFileNameWithoutExtension(full); e.ExcludeChildren = false;
                    settings.Entries.Add(e); added++;
                }
                settings.Normalize();
            }
            if (added > 0)
            {
                SaveSettings();
                Logger.Log("性能监视已添加 " + added + " 个软件");
                RaiseChanged();
                RequestImmediateSample();
            }
            return added;
        }

        public bool RemoveEntry(string id)
        {
            if (previewOnly || string.IsNullOrEmpty(id)) return false;
            bool removed = false;
            lock (sync)
            {
                for (int i = settings.Entries.Count - 1; i >= 0; i--)
                {
                    if (!string.Equals(settings.Entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) continue;
                    settings.Entries.RemoveAt(i); removed = true;
                }
            }
            if (removed)
            {
                SaveSettings();
                RaiseChanged();
                RequestImmediateSample();
            }
            return removed;
        }

        public void SetShowOnlyRunning(bool value)
        {
            lock (sync) settings.ShowOnlyRunning = value;
            SaveSettings(); RaiseChanged();
        }

        public void SetVisibleFields(IList<MetricField> fields)
        {
            var list = new List<MetricField>();
            var seen = new HashSet<int>();
            if (fields != null)
            {
                for (int i = 0; i < fields.Count; i++)
                {
                    if (MonitorFieldCatalog.IsValid((int)fields[i]) && seen.Add((int)fields[i])) list.Add(fields[i]);
                }
            }
            if (list.Count == 0) return;
            lock (sync) settings.SetFields(list);
            SaveSettings(); RaiseChanged();
        }

        public void ResetFields()
        {
            lock (sync) settings.SetFields(MonitorFieldCatalog.DefaultFields());
            SaveSettings(); RaiseChanged();
        }

        private void SaveSettings()
        {
            if (previewOnly) return;
            MonitorSettings copy;
            lock (sync)
            {
                settings.Normalize();
                copy = new MonitorSettings();
                copy.ShowOnlyRunning = settings.ShowOnlyRunning;
                copy.DisableHud = settings.DisableHud;
                copy.HudCorner = settings.HudCorner; copy.HudColumns = settings.HudColumns; copy.HudFontSize = settings.HudFontSize;
                copy.HudOpacityPercent = settings.HudOpacityPercent; copy.HudOffsetX = settings.HudOffsetX; copy.HudOffsetY = settings.HudOffsetY;
                copy.HudTextColor = settings.HudTextColor;
                copy.SetFields(settings.GetFields());
                for (int i = 0; i < settings.Entries.Count; i++)
                {
                    MonitorEntry e = settings.Entries[i];
                    var c = new MonitorEntry(); c.Id = e.Id; c.Name = e.Name; c.Path = e.Path; c.ExcludeChildren = e.ExcludeChildren;
                    copy.Entries.Add(c);
                }
            }
            MonitorStore.Save(filePath, copy);
        }

        private void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h == null) return;
            try { h(this, EventArgs.Empty); } catch (Exception ex) { Logger.LogFailure("性能监视界面刷新失败", ex); }
        }

        /// <summary>自测钩子：把一帧直接送入已添加软件的聚合器（仍按 PID 归属过滤）。</summary>
        internal void InjectFrameForTest(int pid, double frameMs) { if (!previewOnly && !disposed) OnFrame(pid, frameMs, double.NaN); }

        public MonitorFrameSnapshot GetSnapshot(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;
            Dictionary<string, MonitorFrameSnapshot> map = snapshots;
            MonitorFrameSnapshot s;
            return map != null && map.TryGetValue(targetId, out s) ? s : null;
        }

        public MonitorFrameSnapshot GetGameSnapshot(GameProfile profile)
        {
            return profile == null ? null : GetSnapshot("game:" + profile.Id);
        }

        /// <summary>返回指定 PID 当前所属的已添加软件快照；未添加的 PID 返回 null，悬浮窗据此隐藏。</summary>
        public MonitorFrameSnapshot GetSnapshotForPid(int pid)
        {
            if (pid <= 0) return null;
            Dictionary<int, string[]> map = pidTargets;
            string[] ids;
            if (map == null || !map.TryGetValue(pid, out ids) || ids == null) return null;
            Dictionary<string, MonitorFrameSnapshot> snaps = snapshots;
            if (snaps == null) return null;
            for (int i = 0; i < ids.Length; i++)
            {
                MonitorFrameSnapshot s;
                if (snaps.TryGetValue(ids[i], out s) && s != null && s.Running) return s;
            }
            return null;
        }

        public void RequestImmediateSample()
        {
            if (!started || disposed) return;
            try { System.Threading.Timer t = sampleTimer; if (t != null) t.Change(0, 1000); } catch { }
        }

        // ------------------------------------------------------------ 采样主体

        private void SampleTick(object state)
        {
            if (!started || disposed) return;
            if (!Monitor.TryEnter(tickSync)) return;
            try { SampleOnce(); }
            catch (Exception ex) { LogSampleError(ex.Message); }
            finally { Monitor.Exit(tickSync); }
        }

        private string lastSampleError = "";
        private void LogSampleError(string message)
        {
            if (message == null) return;
            lock (sync) { if (message == lastSampleError) return; lastSampleError = message; }
            Logger.Log("性能监视采样失败 " + message);
        }

        private void SampleOnce()
        {
            if (disposed) return;
            List<Target> targets = BuildTargets();
            ProcessSnapshot snap = ProcessSnapshotSource.Capture(sessionId);
            if (snap == null) return;
            var active = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < targets.Count; i++) active[targets[i].Id] = new List<int>();
            var pidToTargets = new Dictionary<int, List<string>>();
            var roots = new Dictionary<int, List<Target>>();
            var pathMap = new Dictionary<string, List<Target>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < targets.Count; i++)
            {
                Target t = targets[i];
                for (int p = 0; p < t.Paths.Count; p++)
                {
                    List<Target> list;
                    if (!pathMap.TryGetValue(t.Paths[p], out list)) { list = new List<Target>(); pathMap[t.Paths[p]] = list; }
                    list.Add(t);
                }
            }

            for (int i = 0; i < snap.Entries.Length; i++)
            {
                ProcEntry e = snap.Entries[i];
                if (e.Pid <= 4 || string.IsNullOrEmpty(e.Path)) continue;
                List<Target> matched;
                if (!pathMap.TryGetValue(e.Path, out matched)) continue;
                roots[e.Pid] = matched;
                for (int m = 0; m < matched.Count; m++) AddActive(matched[m], e.Pid, active, pidToTargets);
            }
            // 已添加软件的子进程归到同一软件；其它程序永不进入监控表。
            for (int i = 0; i < snap.Entries.Length; i++)
            {
                ProcEntry e = snap.Entries[i];
                if (e.Pid <= 4) continue;
                ProcEntry cur = e;
                int depth = 0;
                while (depth++ < 64)
                {
                    if (cur == null || cur.ParentPid <= 0) break;
                    ProcEntry parent = snap.Find(cur.ParentPid);
                    if (parent == null) break;
                    if (cur.Creation != 0 && parent.Creation != 0 && cur.Creation < parent.Creation) break;
                    List<Target> matched;
                    if (roots.TryGetValue(parent.Pid, out matched))
                    {
                        for (int m = 0; m < matched.Count; m++)
                            if (matched[m].IncludeChildren) AddActive(matched[m], e.Pid, active, pidToTargets);
                    }
                    cur = parent;
                }
            }

            // 帧时间只接收当前活跃且属于已添加软件的 PID。
            var newPidMap = new Dictionary<int, string[]>();
            foreach (KeyValuePair<int, List<string>> kv in pidToTargets) newPidMap[kv.Key] = kv.Value.ToArray();
            long nowTicks = Stopwatch.GetTimestamp();
            double nowSec = nowTicks / (double)Stopwatch.Frequency;
            double dt = lastCpuTicks > 0 ? (nowTicks - lastCpuTicks) / (double)Stopwatch.Frequency : 0.0;
            bool canCpu = dt > 0.05 && dt < 10.0;
            var nextCpu = new Dictionary<int, CpuMark>(snap.Entries.Length);
            for (int i = 0; i < snap.Entries.Length; i++)
            {
                ProcEntry e = snap.Entries[i];
                var mark = new CpuMark(); mark.Creation = e.Creation; mark.Cpu = e.Cpu;
                nextCpu[e.Pid] = mark;
            }
            Dictionary<int, GpuPidSample> gpuNow = null;
            if (gpuOpen) gpuNow = gpu.Read();

            bool anyActive = false;
            for (int i = 0; i < targets.Count; i++) if (active[targets[i].Id].Count > 0) { anyActive = true; break; }
            lock (framesSync)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    Target t = targets[i];
                    bool running = active[t.Id].Count > 0;
                    if (running)
                    {
                        if (runningTargets.Add(t.Id))
                        {
                            FrameAccumulator a; if (!accumulators.TryGetValue(t.Id, out a)) { a = new FrameAccumulator(); accumulators[t.Id] = a; }
                            a.Reset();
                        }
                    }
                    else
                    {
                        runningTargets.Remove(t.Id);
                        FrameAccumulator a; if (accumulators.TryGetValue(t.Id, out a)) a.Reset();
                    }
                }
            }
            pidTargets = newPidMap;
            lastCpuTicks = nowTicks;

            ManageFrameHelper(targets, anyActive, nowSec);
            string helperState = frameSourceStatus;

            var newSnapshots = new Dictionary<string, MonitorFrameSnapshot>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < targets.Count; i++)
            {
                Target t = targets[i];
                var s = new MonitorFrameSnapshot();
                s.TargetId = t.Id; s.DisplayName = t.Name; s.FrameSource = helperState;
                newSnapshots[t.Id] = s;
            }
            for (int ti = 0; ti < targets.Count; ti++)
            {
                Target t = targets[ti];
                List<int> pids = active[t.Id];
                MonitorFrameSnapshot s = newSnapshots[t.Id];
                s.Running = pids.Count > 0;
                s.ProcessCount = pids.Count;
                s.FrameSource = frameSourceStatus;
                if (!s.Running) continue;
                if (canCpu)
                {
                    double cpu = 0.0;
                    for (int p = 0; p < pids.Count; p++) cpu += CpuOfPid(snap, pids[p], dt);
                    s.CpuPercent = cpu;
                }
                if (gpuNow != null)
                {
                    double gpuTotal = 0.0;
                    for (int p = 0; p < pids.Count; p++)
                    {
                        GpuPidSample g; if (gpuNow.TryGetValue(pids[p], out g)) gpuTotal += g.Total;
                    }
                    s.GpuPercent = Math.Min(100.0, gpuTotal);
                }
                double mem = 0.0; bool memOk = false;
                for (int p = 0; p < pids.Count; p++)
                {
                    double m = WorkingSetMb(pids[p]);
                    if (m >= 0.0) { mem += m; memOk = true; }
                }
                if (memOk) s.MemoryMb = mem;
                FrameStats fs;
                lock (framesSync)
                {
                    FrameAccumulator a; accumulators.TryGetValue(t.Id, out a);
                    fs = a != null ? a.Compute(nowSec) : new FrameStats();
                }
                s.FpsAvailable = helperPath != null;
                if (fs.HasData)
                {
                    s.CurrentFps = fs.CurrentFps; s.AvgFps = fs.AvgFps; s.OnePercentLow = fs.OnePercentLow;
                    s.PointOnePercentLow = fs.PointOnePercentLow; s.FrameTimeMs = fs.FrameTimeMs; s.Frames = fs.Frames;
                }
            }
            snapshots = newSnapshots;
            cpuPrev = nextCpu;
        }

        private static void AddActive(Target t, int pid, Dictionary<string, List<int>> active, Dictionary<int, List<string>> pidToTargets)
        {
            List<int> list = active[t.Id];
            if (list.Contains(pid)) return;
            list.Add(pid);
            List<string> ids;
            if (!pidToTargets.TryGetValue(pid, out ids)) { ids = new List<string>(); pidToTargets[pid] = ids; }
            if (!ids.Contains(t.Id)) ids.Add(t.Id);
        }

        private List<Target> BuildTargets()
        {
            var list = new List<Target>();
            List<MonitorEntry> entries = GetEntries();
            for (int i = 0; i < entries.Count; i++)
            {
                MonitorEntry e = entries[i];
                var t = new Target(); t.Id = e.Id; t.Name = e.Name; t.IncludeChildren = e.IncludeChildren;
                AddTargetPath(t, e.Path);
                if (t.Paths.Count > 0) list.Add(t);
            }
            if (gameMode != null)
            {
                List<GameProfile> profiles = null;
                try { profiles = gameMode.GetProfiles(); } catch { }
                if (profiles != null)
                {
                    for (int i = 0; i < profiles.Count; i++)
                    {
                        GameProfile p = profiles[i];
                        if (p == null || string.IsNullOrEmpty(p.Id)) continue;
                        var t = new Target(); t.Id = "game:" + p.Id; t.Name = p.Name; t.IncludeChildren = true;
                        AddTargetPath(t, p.ExecutablePath);
                        AddTargetPath(t, p.LearnedExecutablePath);
                        if (t.Paths.Count > 0) list.Add(t);
                    }
                }
            }
            return list;
        }

        private static void AddTargetPath(Target t, string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            string path;
            try { path = Path.GetFullPath(raw.Trim()); } catch { path = raw.Trim(); }
            for (int i = 0; i < t.Paths.Count; i++) if (string.Equals(t.Paths[i], path, StringComparison.OrdinalIgnoreCase)) return;
            string name;
            try { name = Path.GetFileName(path); } catch { name = ""; }
            if (string.IsNullOrEmpty(name)) return;
            t.Paths.Add(path);
            for (int i = 0; i < t.ExeNames.Count; i++) if (string.Equals(t.ExeNames[i], name, StringComparison.OrdinalIgnoreCase)) return;
            t.ExeNames.Add(name);
        }

        private double CpuOfPid(ProcessSnapshot snap, int pid, double dt)
        {
            CpuMark old;
            if (!cpuPrev.TryGetValue(pid, out old)) return 0.0;
            ProcEntry e = snap.Find(pid);
            if (e == null || e.Creation != old.Creation) return 0.0;
            long delta = e.Cpu - old.Cpu;
            if (delta <= 0) return 0.0;
            double pct = (delta / 10000000.0) / dt / logicalProcessors * 100.0;
            if (pct < 0.0) return 0.0; if (pct > 100.0) pct = 100.0;
            return pct;
        }

        private static double WorkingSetMb(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid)) return p.WorkingSet64 / 1048576.0;
            }
            catch { return -1.0; }
        }

        // ------------------------------------------------------------ PresentMon 生命周期

        private void ManageFrameHelper(List<Target> targets, bool anyActive, double nowSec)
        {
            if (helperPath == null)
            {
                frameSourceStatus = "未找到 PresentMon 组件，仅显示 CPU / GPU";
                return;
            }
            if (!anyActive)
            {
                if (frames.IsRunning) frames.Stop(false);
                helperExpected = false; lastHelperAttemptSec = -100.0; lastHelperStartFailed = false;
                frameSourceStatus = "等待已添加的软件运行";
                return;
            }
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < targets.Count; i++)
                for (int n = 0; n < targets[i].ExeNames.Count; n++)
                    if (seen.Add(targets[i].ExeNames[n])) names.Add(targets[i].ExeNames[n]);
            string sig = PresentMonSourceSig(names);
            bool changed = frames.IsRunning && frames.Signature != sig;
            if (changed) { frames.Stop(false); lastHelperAttemptSec = -100.0; lastHelperStartFailed = false; helperExpected = false; }
            if (frames.IsRunning)
            {
                string err = frames.LastError;
                frameSourceStatus = err.Length > 0 ? "PresentMon 异常：" + err : "正在采集已添加软件的帧（PresentMon）";
                return;
            }
            if (lastHelperAttemptSec > 0.0 && nowSec - lastHelperAttemptSec < 5.0 && (lastHelperStartFailed || helperExpected))
            {
                frameSourceStatus = "PresentMon 启动失败或已退出，稍后重试" + (frames.LastError.Length > 0 ? "：" + frames.LastError : "");
                return;
            }
            lastHelperAttemptSec = nowSec;
            bool ok = frames.Start(helperPath, names);
            lastHelperStartFailed = !ok;
            helperExpected = ok;
            if (ok) frameSourceStatus = "正在采集已添加软件的帧（PresentMon）";
            else frameSourceStatus = "PresentMon 启动失败" + (frames.LastError.Length > 0 ? "：" + frames.LastError : "");
            Logger.Log("PresentMon " + (ok ? "已启动 仅订阅已添加软件 " + names.Count + " 个可执行名" : frameSourceStatus));
        }

        private static string PresentMonSourceSig(IList<string> names)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < names.Count; i++)
            {
                string n = (names[i] ?? "").Trim();
                if (n.Length > 0 && seen.Add(n)) list.Add(n.ToLowerInvariant());
            }
            list.Sort(StringComparer.Ordinal);
            return string.Join("|", list.ToArray());
        }

        private void OnFrame(int pid, double ms, double presentSeconds)
        {
            if (disposed) return;
            Dictionary<int, string[]> map = pidTargets;
            string[] ids;
            if (map == null || !map.TryGetValue(pid, out ids) || ids == null) return;
            double arrivalSec = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            double stamp = double.IsNaN(presentSeconds) || double.IsInfinity(presentSeconds) || presentSeconds < 0.0
                ? arrivalSec : presentSeconds;
            lock (framesSync)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    if (!runningTargets.Contains(ids[i])) continue;
                    FrameAccumulator a;
                    if (!accumulators.TryGetValue(ids[i], out a)) { a = new FrameAccumulator(); accumulators[ids[i]] = a; }
                    a.Add(stamp, arrivalSec, ms);
                }
            }
        }

        private void OnFrameDiagnostic(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            bool log = false;
            lock (sync)
            {
                if (!string.Equals(lastLoggedDiagnostic, message, StringComparison.Ordinal))
                { lastLoggedDiagnostic = message; log = true; }
            }
            if (log) Logger.Log("PresentMon " + message);
        }

        // ------------------------------------------------------------ 关闭与清除配置

        public void Shutdown()
        {
            if (disposed) return;
            disposed = true; started = false;
            System.Threading.Timer t = sampleTimer; sampleTimer = null;
            if (t != null) { try { t.Dispose(); } catch { } }
            lock (tickSync) { }
            if (!previewOnly)
            {
                try { SaveSettings(); } catch { }
                try { if (frames != null) { frames.Stop(true); frames.Dispose(); } } catch { }
                Logger.Log("性能监视已停止");
            }
            try { gpu.Dispose(); } catch { }
        }

        /// <summary>清除全部配置前调用：停止采样、热键与子进程，且不再写回 monitor.json。</summary>
        public void WipeAllForReset()
        {
            if (disposed) return;
            disposed = true; started = false;
            System.Threading.Timer t = sampleTimer; sampleTimer = null;
            if (t != null) { try { t.Dispose(); } catch { } }
            lock (tickSync) { }
            if (!previewOnly && frames != null) { try { frames.Stop(true); frames.Dispose(); } catch { } }
            try { gpu.Dispose(); } catch { }
            Logger.Log("性能监视已停止并释放资源，准备清除配置");
        }

        public void Dispose() { Shutdown(); }
    }
}

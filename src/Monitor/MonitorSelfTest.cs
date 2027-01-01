// 性能监视自测：帧统计、字段目录、CSV 解析、已添加软件过滤、真实 PresentMon 采集
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    internal static class MonitorSelfTest
    {
        public static void RunAll(string dir)
        {
            TestFrames();
            TestFieldCatalogAndStore(dir);
            TestPresentMonParser();
            TestPreviewService(dir);
            TestFieldDialog();
            TestHudMath();
            TestHudDialog();
            TestMonitorUi(dir);
            TestRealService(dir);
        }

        private static void TestFrames()
        {
            ScreenSelfTest.Section("帧率与 Low 帧统计");
            var a = new FrameAccumulator();
            FrameStats empty = a.Compute(5.0);
            ScreenSelfTest.Check("frames.empty", !empty.HasData && a.SampleCount == 0);
            for (int i = 0; i < 100; i++) a.Add(10.0 + i * 0.01, 10.0);
            FrameStats s = a.Compute(11.0);
            ScreenSelfTest.Check("frames.steadyAverage", Math.Abs((s.AvgFps ?? 0) - 100.0) < 0.01 && Math.Abs((s.FrameTimeMs ?? 0) - 10.0) < 0.001, "avg=" + s.AvgFps);
            ScreenSelfTest.Check("frames.steadyCurrent", Math.Abs((s.CurrentFps ?? 0) - 100.0) < 0.5, "current=" + s.CurrentFps);
            ScreenSelfTest.Check("frames.steadyLows", Math.Abs((s.OnePercentLow ?? 0) - 100.0) < 0.01 && Math.Abs((s.PointOnePercentLow ?? 0) -100.0) < 0.01);

            var b = new FrameAccumulator();
            for (int i = 0; i < 198; i++) b.Add(i * 0.01, 10.0);
            b.Add(1.98, 90.0); b.Add(2.00, 90.0);
            FrameStats slow = b.Compute(2.01);
            ScreenSelfTest.Check("frames.outlierCount", slow.Frames == 200);
            ScreenSelfTest.Check("frames.onePercentLow", Math.Abs((slow.OnePercentLow ?? 0) - (1000.0 / 90.0)) < 0.001, "1%Low=" + slow.OnePercentLow);
            ScreenSelfTest.Check("frames.pointOnePercentLow", Math.Abs((slow.PointOnePercentLow ?? 0) - (1000.0 / 90.0)) < 0.001, "0.1%Low=" + slow.PointOnePercentLow);
            ScreenSelfTest.Check("frames.slowAverage", Math.Abs((slow.FrameTimeMs ?? 0) - 10.8) < 0.001, "frameMs=" + slow.FrameTimeMs);

            FrameStats stale = b.Compute(20.0);
            ScreenSelfTest.Check("frames.noNewFramesNotZero", !stale.CurrentFps.HasValue && stale.AvgFps.HasValue, "current=" + stale.CurrentFps);

            // 回归：PresentMon 的 stdout 会攒批输出。当前帧率必须按呈现时间戳计算，不能按程序读到行的时间计算。
            var d = new FrameAccumulator();
            for (int i = 0; i < 120; i++) d.Add(i / 120.0, 50.0 + i * 0.0001, 1000.0 / 120.0);
            FrameStats burst = d.Compute(50.05);
            ScreenSelfTest.Check("frames.presentationTimestamps", burst.CurrentFps.HasValue && Math.Abs(burst.CurrentFps.Value - 120.0) < 2.0, "current=" + burst.CurrentFps);
            FrameStats held = d.Compute(54.0);
            ScreenSelfTest.Check("frames.heldAcrossDeliveryGap", held.CurrentFps.HasValue && Math.Abs(held.CurrentFps.Value - 120.0) < 2.0, "current=" + held.CurrentFps);
            FrameStats expired = d.Compute(55.02);
            ScreenSelfTest.Check("frames.expiredAfterStaleWindow", !expired.CurrentFps.HasValue, "current=" + expired.CurrentFps);

            var c = new FrameAccumulator();
            for (int i = 0; i < FrameAccumulator.MaxSessionSamples + 1; i++) c.Add(i * 0.001, 5.0);
            FrameStats many = c.Compute(FrameAccumulator.MaxSessionSamples * 0.001 + 0.5);
            ScreenSelfTest.Check("frames.boundedSamples", c.SampleCount <= FrameAccumulator.MaxSessionSamples / 2 + 2, "samples=" + c.SampleCount);
            ScreenSelfTest.Check("frames.decimatedStats", many.Frames == FrameAccumulator.MaxSessionSamples + 1 && Math.Abs((many.AvgFps ?? 0) - 200.0) < 0.1, "avg=" + many.AvgFps);
            c.Reset();
            ScreenSelfTest.Check("frames.reset", c.SampleCount == 0 && !c.Compute(200.0).HasData);
        }

        private static void TestFieldCatalogAndStore(string dir)
        {
            ScreenSelfTest.Section("性能监视字段与设置");
            var s = new MonitorFrameSnapshot();
            s.Running = true; s.FpsAvailable = true; s.CpuPercent = 18.24; s.GpuPercent = 87.44; s.CurrentFps = 142.0;
            s.AvgFps = 138.6; s.OnePercentLow = 96.3; s.PointOnePercentLow = 81.5; s.FrameTimeMs = 7.21; s.MemoryMb = 5120;
            string line = MonitorFieldCatalog.BuildRowLine(MonitorFieldCatalog.DefaultFields(), s);
            ScreenSelfTest.Check("fields.defaultLine", line == "CPU 18.2%   GPU 87.4%   FPS 142   1% Low 96.3", line);
            ScreenSelfTest.Check("fields.formatMemory", MonitorFieldCatalog.FormatValue(MetricField.MemoryMb, 5120) == "5.0 GB" && MonitorFieldCatalog.FormatValue(MetricField.MemoryMb, 512) == "512 MB");
            ScreenSelfTest.Check("fields.formatFrameTime", MonitorFieldCatalog.FormatValue(MetricField.FrameTimeMs, 7.21) == "7.21 ms");
            var none = new MonitorFrameSnapshot(); none.Running = false;
            ScreenSelfTest.Check("fields.notRunningDash", MonitorFieldCatalog.RowText(MetricField.Cpu, none) == "CPU —" && MonitorFieldCatalog.RowText(MetricField.OnePercentLow, none) == "1% Low —" && !MonitorFieldCatalog.IsAvailable(MetricField.Gpu, none));
            var noFps = new MonitorFrameSnapshot(); noFps.Running = true; noFps.FpsAvailable = false; noFps.CpuPercent = 1.0;
            ScreenSelfTest.Check("fields.noFpsSourceDash", MonitorFieldCatalog.RowText(MetricField.CurrentFps, noFps) == "FPS —" && MonitorFieldCatalog.RowText(MetricField.Cpu, noFps) == "CPU 1.0%");

            var defaults = new MonitorSettings();
            ScreenSelfTest.Check("monitorSettings.defaults", defaults.ShowOnlyRunning && defaults.GetFields().Count == 4 && defaults.GetFields()[0] == MetricField.Cpu && defaults.GetFields()[3] == MetricField.OnePercentLow);

            string path = Path.Combine(dir, "monitor-store.json");
            var st = new MonitorSettings();
            st.ShowOnlyRunning = false;
            int customColor = unchecked((int)0xFF33CCFF);
            st.HudTextColor = customColor;
            st.SetFields(new[] { MetricField.Gpu, MetricField.AvgFps, MetricField.MemoryMb });
            var e1 = new MonitorEntry(); e1.Id = "id1"; e1.Name = "Game A"; e1.Path = "C:\\Temp\\GameA.exe"; e1.ExcludeChildren = true;
            var e2 = new MonitorEntry(); e2.Name = "Dup"; e2.Path = "C:\\Temp\\GameA.exe";
            var e3 = new MonitorEntry(); e3.Name = "Game B"; e3.Path = "C:\\Temp\\GameB.exe";
            st.Entries.Add(e1); st.Entries.Add(e2); st.Entries.Add(e3);
            ScreenSelfTest.Check("monitorStore.save", MonitorStore.Save(path, st) && File.Exists(path));
            MonitorSettings loaded = MonitorStore.Load(path);
            ScreenSelfTest.Check("monitorStore.options", !loaded.ShowOnlyRunning && loaded.Entries.Count == 2);
            ScreenSelfTest.Check("monitorStore.hudColor", loaded.HudTextColor == customColor, loaded.HudTextColor.ToString("X8"));
            ScreenSelfTest.Check("monitorStore.fieldsOrder", loaded.GetFields().Count == 3 && loaded.GetFields()[0] == MetricField.Gpu && loaded.GetFields()[2] == MetricField.MemoryMb);
            ScreenSelfTest.Check("monitorStore.entryFlags", loaded.Entries[0].Id == "id1" && !loaded.Entries[0].IncludeChildren && loaded.Entries[1].IncludeChildren && loaded.Entries[1].Id.Length > 0);
            string bad = Path.Combine(dir, "monitor-bad.json"); File.WriteAllText(bad, "not json");
            ScreenSelfTest.Check("monitorStore.badFallback", MonitorStore.Load(bad).GetFields().Count == 4);
            string v1path = Path.Combine(dir, "monitor-v1.json");
            File.WriteAllText(v1path, "{\"Version\":1,\"Entries\":[],\"Fields\":[0,1,2,4],\"ShowOnlyRunning\":true}");
            MonitorSettings v1 = MonitorStore.Load(v1path);
            ScreenSelfTest.Check("monitorStore.v1HudDefaults", v1.Version == 2 && !v1.DisableHud && v1.HudCorner == 1 && v1.HudColumns == 2 && v1.HudFontSize == 1 && v1.HudOpacityPercent == 82 && v1.HudOffsetX == 18 && v1.HudOffsetY == 18 && v1.HudTextColor == MonitorSettings.DefaultHudTextColor, "version=" + v1.Version + " corner=" + v1.HudCorner + " opacity=" + v1.HudOpacityPercent);
            ScreenSelfTest.Check("monitorStore.hudColorDefault", MonitorSettings.NormalizeHudTextColor(0) == MonitorSettings.DefaultHudTextColor && MonitorSettings.NormalizeHudTextColor(0x0033CCFF) == customColor);
        }

        private static void TestPresentMonParser()
        {
            ScreenSelfTest.Section("PresentMon CSV 解析");
            var pids = new List<int>(); var times = new List<double>(); var presents = new List<double>(); var diags = new List<string>();
            using (var src = new PresentMonSource(delegate(int pid, double ms, double presentSeconds) { pids.Add(pid); times.Add(ms); presents.Add(presentSeconds); }, delegate(string msg) { diags.Add(msg); }))
            {
                string header = "Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI,msBetweenPresents,AllowsTearing,PresentMode,msUntilRenderComplete,msUntilDisplayed,msBetweenDisplayChange";
                src.IngestLine(header);
                ScreenSelfTest.Check("pmCsv.header", src.HasHeader);
                src.IngestLine("Game.exe,4242,0x0,Other,-1,0,0,0.100,0.010,10.500,0,Hardware: Independent Flip,0.100,2.0,10.4");
                src.IngestLine("Game.exe,4242,0x0,Other,-1,0,1,0.200,0.010,99.000,0,Hardware: Independent Flip,0.100,2.0,99.0");
                src.IngestLine("Game.exe,4242,0x0,Other,-1,0,0,0.300,0.010,,0,Hardware: Independent Flip,0.100,2.0,12.250");
                src.IngestLine("\"Game, Inc.exe\",5555,0x0,Other,-1,0,0,0.400,0.010,8.000,0,Hardware: Independent Flip,0.100,2.0,7.9");
                ScreenSelfTest.Check("pmCsv.frameCount", src.FrameCount == 3 && pids.Count == 3, "frames=" + src.FrameCount);
                ScreenSelfTest.Check("pmCsv.values", pids.Count == 3 && pids[0] == 4242 && Math.Abs(times[0] - 10.5) < 0.001 && Math.Abs(times[1] - 12.25) < 0.001 && pids[2] == 5555 && Math.Abs(times[2] - 8.0) < 0.001, pids.Count > 1 ? (times[0] + "/" + times[1]) : "none");
                ScreenSelfTest.Check("pmCsv.presentationTimes", presents.Count == 3 && Math.Abs(presents[0] - 0.100) < 0.001 && Math.Abs(presents[1] - 0.300) < 0.001 && Math.Abs(presents[2] - 0.400) < 0.001, presents.Count >= 3 ? (presents[0] + "/" + presents[1] + "/" + presents[2]) : "none");
                List<string> parts = PresentMonSource.SplitCsv("a,\"b,c\",d");
                ScreenSelfTest.Check("pmCsv.quotedFields", parts.Count == 3 && parts[1] == "b,c");
            }
        }

        private static void TestPreviewService(string dir)
        {
            ScreenSelfTest.Section("性能监视服务（预览）");
            var svc = new MonitorService(Path.Combine(dir, "monitor-ui.json"), null, true);
            svc.PreparePreview();
            List<MonitorEntry> entries = svc.GetEntries();
            ScreenSelfTest.Check("monitorPreview.entries", entries.Count == 2 && entries[0].Name == "EscapeFromTarkov" && entries[0].IncludeChildren);
            MonitorFrameSnapshot s1 = svc.GetSnapshot(entries[0].Id); MonitorFrameSnapshot s2 = svc.GetSnapshot(entries[1].Id);
            ScreenSelfTest.Check("monitorPreview.snapshot", s1 != null && s1.Running && s1.CpuPercent == 18.2 && s1.GpuPercent == 87.4 && s1.CurrentFps == 142.0 && s1.OnePercentLow == 96.3 && s2 != null && !s2.Running);
            ScreenSelfTest.Check("monitorPreview.fieldsDefault", svc.GetFields().Count == 4 && svc.ShowOnlyRunning);
            svc.SetShowOnlyRunning(false);
            ScreenSelfTest.Check("monitorPreview.onlyToggle", !svc.ShowOnlyRunning);
            svc.SetVisibleFields(new[] { MetricField.MemoryMb, MetricField.Gpu });
            List<MetricField> f = svc.GetFields();
            ScreenSelfTest.Check("monitorPreview.customFields", f.Count == 2 && f[0] == MetricField.MemoryMb && f[1] == MetricField.Gpu);
            svc.SetVisibleFields(new MetricField[0]);
            ScreenSelfTest.Check("monitorPreview.rejectEmptyFields", svc.GetFields().Count == 2);
            svc.ResetFields();
            ScreenSelfTest.Check("monitorPreview.resetFields", svc.GetFields().Count == 4 && svc.GetFields()[0] == MetricField.Cpu);
            MonitorHudOptions ho = svc.GetHudOptions();
            ScreenSelfTest.Check("hud.defaults", ho.Enabled && ho.Corner == 1 && ho.Columns == 2 && ho.FontSize == 1 && ho.OpacityPercent == 82 && ho.OffsetX == 18 && ho.OffsetY == 18 && ho.TextColor == MonitorSettings.DefaultHudTextColor);
            svc.SetHudOptions(false, 9, 5, 9, 5, -3, 999, 0);
            ho = svc.GetHudOptions();
            ScreenSelfTest.Check("hud.clamped", !ho.Enabled && ho.Corner == 1 && ho.Columns == 2 && ho.FontSize == 1 && ho.OpacityPercent == 35 && ho.OffsetX == 0 && ho.OffsetY == 200 && ho.TextColor == MonitorSettings.DefaultHudTextColor);
            svc.SetHudOptions(true, 3, 1, 2, 60, 24, 30, unchecked((int)0xFFFF3B30));
            ho = svc.GetHudOptions();
            ScreenSelfTest.Check("hud.custom", ho.Enabled && ho.Corner == 3 && ho.Columns == 1 && ho.FontSize == 2 && ho.OpacityPercent == 60 && ho.OffsetX == 24 && ho.OffsetY == 30 && ho.TextColor == unchecked((int)0xFFFF3B30));
            List<string> dummy = new List<string>(); dummy.Add("C:\\Windows\\System32\\dwm.exe");
            ScreenSelfTest.Check("monitorPreview.noWrites", svc.AddPaths(dummy) == 0 && !File.Exists(Path.Combine(dir, "monitor-ui.json")));
            svc.Dispose();
        }

        private static object FieldOf(object target, string name)
        {
            FieldInfo fi = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (fi == null) throw new MissingFieldException(target.GetType().Name, name);
            return fi.GetValue(target);
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo fi = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (fi == null) throw new MissingFieldException(target.GetType().Name, name);
            fi.SetValue(target, value);
        }

        private static object InvokePrivate(object target, string name, params object[] args)
        {
            MethodInfo mi = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (mi == null) throw new MissingMethodException(target.GetType().Name, name);
            return mi.Invoke(target, args);
        }

        private static void TestFieldDialog()
        {
            ScreenSelfTest.Section("字段选择对话框");
            List<MetricField> saved = null;
            using (var dlg = new MonitorFieldPickerDialog(new[] { MetricField.Cpu, MetricField.Gpu }, delegate(List<MetricField> f) { saved = f; }))
            {
                dlg.StartPosition = FormStartPosition.Manual; dlg.Location = new Point(-20000, -20000); dlg.ShowInTaskbar = false;
                dlg.Show(); Application.DoEvents();
                var list = (MonitorOrderList)FieldOf(dlg, "list");
                ScreenSelfTest.Check("monitorFields.dialogList", list.ItemCount == 8 && list.SelectedIndex == 0);
                list.MoveSelected(1);
                SetField(list, "selected", 7);
                List<MetricField> before = list.GetVisibleFields();
                ScreenSelfTest.Check("monitorFields.move", before.Count == 2 && before[0] == MetricField.Gpu && before[1] == MetricField.Cpu);
                InvokePrivate(list, "ToggleAt", 7);
                List<MetricField> after = list.GetVisibleFields();
                ScreenSelfTest.Check("monitorFields.toggle", after.Count == 3 && after[2] == MetricField.MemoryMb);
                InvokePrivate(dlg, "Save"); Application.DoEvents();
                ScreenSelfTest.Check("monitorFields.saveOrder", saved != null && saved.Count == 3 && saved[0] == MetricField.Gpu && saved[1] == MetricField.Cpu && saved[2] == MetricField.MemoryMb);
                dlg.Close();
            }
        }

        private static void TestHudMath()
        {
            ScreenSelfTest.Section("悬浮窗定位");
            Rectangle client = new Rectangle(100, 200, 800, 600); Size hud = new Size(220, 90);
            var o = new MonitorHudOptions();
            ScreenSelfTest.Check("hudBounds.topRight", MonitorOverlay.ComputeBounds(client, hud, o) == new Rectangle(662, 218, 220, 90));
            o.Corner = 0;
            ScreenSelfTest.Check("hudBounds.topLeft", MonitorOverlay.ComputeBounds(client, hud, o) == new Rectangle(118, 218, 220, 90));
            o.Corner = 2;
            ScreenSelfTest.Check("hudBounds.bottomLeft", MonitorOverlay.ComputeBounds(client, hud, o) == new Rectangle(118, 692, 220, 90));
            o.Corner = 3;
            ScreenSelfTest.Check("hudBounds.bottomRight", MonitorOverlay.ComputeBounds(client, hud, o) == new Rectangle(662, 692, 220, 90));
            o.Corner = 1;
            Rectangle small = new Rectangle(10, 20, 100, 60);
            ScreenSelfTest.Check("hudBounds.clampedInsideSmallWindow", MonitorOverlay.ComputeBounds(small, hud, o) == new Rectangle(10, 20, 220, 90), MonitorOverlay.ComputeBounds(small, hud, o).ToString());
        }

        private static void TestHudDialog()
        {
            ScreenSelfTest.Section("悬浮窗设置对话框");
            var start = new MonitorHudOptions(); MonitorHudOptions captured = null;
            using (var dlg = new MonitorHudDialog(start, delegate(bool enabled, int corner, int columns, int fontSize, int opacity, int ox, int oy, int textColor)
            {
                captured = new MonitorHudOptions(); captured.Enabled = enabled; captured.Corner = corner; captured.Columns = columns;
                captured.FontSize = fontSize; captured.OpacityPercent = opacity; captured.OffsetX = ox; captured.OffsetY = oy; captured.TextColor = textColor;
            }))
            {
                dlg.StartPosition = FormStartPosition.Manual; dlg.Location = new Point(-20000, -20000); dlg.ShowInTaskbar = false;
                dlg.Show(); Application.DoEvents();
                ((Toggle)FieldOf(dlg, "swEnable")).Checked = true;
                ((TechSelect)FieldOf(dlg, "cornerSelect")).Index = 3;
                ((TechSelect)FieldOf(dlg, "colSelect")).Index = 1;
                ((TechSelect)FieldOf(dlg, "fontSelect")).Index = 2;
                ((ScreenSliderRow)FieldOf(dlg, "opacityRow")).SetValueSilently(60);
                ((ScreenSliderRow)FieldOf(dlg, "offsetXRow")).SetValueSilently(24);
                ((ScreenSliderRow)FieldOf(dlg, "offsetYRow")).SetValueSilently(30);
                SetField(dlg, "selectedColor", Color.FromArgb(255, 51, 204, 255));
                InvokePrivate(dlg, "Save"); Application.DoEvents();
                ScreenSelfTest.Check("hudDialog.collectsOptions", captured != null && captured.Enabled && captured.Corner == 3 && captured.Columns == 1 && captured.FontSize == 2 && captured.OpacityPercent == 60 && captured.OffsetX == 24 && captured.OffsetY == 30 && captured.TextColor == unchecked((int)0xFF33CCFF), captured == null ? "null" : captured.TextColor.ToString("X8"));
                dlg.Close();
            }
        }

        private static void TestMonitorUi(string dir)
        {
            ScreenSelfTest.Section("性能监视页面（预览）");
            var core = new SuppressionCore();
            var tamer = new Tamer(core);
            var mode = new GameMode(dir, core);
            using (var screenSvc = new ScreenService(Path.Combine(dir, "monitorpage-screen.json"), true, false))
            using (var svc = new MonitorService(Path.Combine(dir, "monitorpage-monitor.json"), mode, true))
            {
                screenSvc.PreparePreview(); svc.PreparePreview();
                using (Icon icon = IconArt.MakeIcon(Dpi.S(24)))
                using (var form = new PanelForm(tamer, mode, screenSvc, svc, icon, true))
                {
                    form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.ShowInTaskbar = false;
                    form.Show(); Application.DoEvents();
                    form.ShowPageForShot(PageId.Monitor); Application.DoEvents();
                    var list = (MonitorListView)FieldOf(form, "monitorList");
                    var summary = (Label)FieldOf(form, "lblMonitorSummary");
                    var source = (Label)FieldOf(form, "lblMonitorFrameSource");
                    var values = (Label[])FieldOf(form, "monitorDetailValues");
                    var toggle = (Toggle)FieldOf(form, "swMonitorOnlyRunning");
                    ScreenSelfTest.Check("monitorUi.built", list != null && list.VisibleCount == 1 && list.SelectedEntry != null && list.SelectedEntry.Name == "EscapeFromTarkov", "visible=" + (list != null ? list.VisibleCount : -1));
                    ScreenSelfTest.Check("monitorUi.summary", summary.Text == "已添加 2 个 · 1 个运行中" && source.Text.IndexOf("PresentMon") >= 0, summary.Text + " / " + source.Text);
                    ScreenSelfTest.Check("monitorUi.detail", values[0].Text == "18.2%" && values[1].Text == "87.4%" && values[4].Text == "96.3" && values[7].Text == "5.0 GB", values[0].Text + " " + values[4].Text + " " + values[7].Text);
                    toggle.Checked = false; Application.DoEvents();
                    ScreenSelfTest.Check("monitorUi.showAllToggle", !svc.ShowOnlyRunning && list.VisibleCount == 2, "visible=" + list.VisibleCount);
                    svc.SetVisibleFields(new[] { MetricField.Cpu, MetricField.Gpu, MetricField.MemoryMb }); Application.DoEvents();
                    ScreenSelfTest.Check("monitorUi.fieldRefresh", svc.GetFields().Count == 3 && svc.GetFields()[2] == MetricField.MemoryMb);
                    toggle.Checked = true; Application.DoEvents();
                    ScreenSelfTest.Check("monitorUi.hideNotRunning", svc.ShowOnlyRunning && list.VisibleCount == 1);
                    form.RealExit = true; form.Close();
                }
            }
        }
        private static void TestRealService(string dir)
        {
            ScreenSelfTest.Section("真实监视服务（只跟踪已添加的 LumenGuard.exe）");
            string path = Path.Combine(dir, "monitor-real.json");
            var svc = new MonitorService(path, null, false);
            try
            {
                ScreenSelfTest.Check("monitorReal.helperFound", svc.FrameHelperFound, svc.FrameHelperPath ?? "null");
                svc.Start();
                Thread.Sleep(1700); Application.DoEvents();
                ScreenSelfTest.Check("monitorReal.noEntriesNoHelper", !svc.FrameHelperRunning, svc.FrameSourceStatus);
                int added = svc.AddPaths(new List<string> { Application.ExecutablePath });
                ScreenSelfTest.Check("monitorReal.add", added == 1 && svc.GetEntries().Count == 1);
                if (added != 1) return;
                string id = svc.GetEntries()[0].Id;
                MonitorFrameSnapshot snap = null; bool helper = false; int waited = 0;
                while (waited < 6000)
                {
                    Thread.Sleep(250); Application.DoEvents();
                    snap = svc.GetSnapshot(id); helper = svc.FrameHelperRunning;
                    if (snap != null && snap.Running && helper) break;
                    waited += 250;
                }
                ScreenSelfTest.Check("monitorReal.runningDetected", snap != null && snap.Running && snap.ProcessCount >= 1, snap == null ? "no snapshot" : ("running=" + snap.Running + " pids=" + snap.ProcessCount + " status=" + svc.FrameSourceStatus));
                ScreenSelfTest.Check("monitorReal.helperStarted", helper, svc.FrameSourceStatus);
                // 自测用合成帧时间送入真实服务：仍按已添加软件的 PID 归属映射，验证整条聚合链路。
                int selfPid; using (Process self = Process.GetCurrentProcess()) selfPid = self.Id;
                for (int i = 0; i < 120; i++) { svc.InjectFrameForTest(selfPid, 5.0); Thread.Sleep(5); }
                waited = 0;
                while (waited < 3200 && (snap == null || snap.Frames < 120))
                {
                    Thread.Sleep(200); Application.DoEvents(); snap = svc.GetSnapshot(id); waited += 200;
                }
                ScreenSelfTest.Check("monitorReal.framesCounted", snap != null && snap.Frames >= 120 && snap.FpsAvailable, snap == null ? "no snapshot" : ("frames=" + snap.Frames + " status=" + svc.FrameSourceStatus + " " + svc.FrameDebug));
                ScreenSelfTest.Check("monitorReal.ratesPlausible", snap != null && snap.AvgFps.HasValue && snap.AvgFps.Value > 100.0 && snap.AvgFps.Value < 400.0 && snap.FrameTimeMs.HasValue && snap.FrameTimeMs.Value > 3.5 && snap.FrameTimeMs.Value < 7.0 && snap.OnePercentLow.HasValue && snap.OnePercentLow.Value > 0.0 && snap.PointOnePercentLow.HasValue && snap.PointOnePercentLow.Value > 0.0,
                    snap == null ? "no snapshot" : ("avg=" + snap.AvgFps + " frameMs=" + snap.FrameTimeMs + " low1=" + snap.OnePercentLow + " low01=" + snap.PointOnePercentLow));
                ScreenSelfTest.Check("monitorReal.cpuMemory", snap != null && snap.CpuPercent.HasValue && snap.MemoryMb.HasValue && snap.MemoryMb.Value > 0.0, snap == null ? "no snapshot" : ("cpu=" + snap.CpuPercent + " mem=" + snap.MemoryMb));
                if (snap != null && snap.GpuPercent.HasValue) ScreenSelfTest.Check("monitorReal.gpuAvailable", true, "gpu=" + snap.GpuPercent);
                else ScreenSelfTest.Check("monitorReal.gpuUnavailable", true, "GPU Engine 计数器在本机不可用");
                // 悬浮窗：用本进程的一个普通窗口作为已添加软件的前台窗口，验证定位、显示与鼠标穿透窗口的创建。
                using (var targetForm = new Form())
                {
                    targetForm.FormBorderStyle = FormBorderStyle.FixedToolWindow; targetForm.StartPosition = FormStartPosition.Manual;
                    targetForm.Location = new Point(120, 140); targetForm.ClientSize = new Size(520, 320); targetForm.ShowInTaskbar = false;
                    targetForm.BackColor = Theme.Bg; targetForm.Text = "LumenGuard HUD target"; targetForm.Show(); Application.DoEvents();
                    using (var overlay = new MonitorOverlay(svc))
                    {
                        overlay.RefreshForWindowForTest(targetForm.Handle);
                        Rectangle client = targetForm.RectangleToScreen(targetForm.ClientRectangle);
                        MonitorHudOptions ho = svc.GetHudOptions();
                        Rectangle expect = MonitorOverlay.ComputeBounds(client, overlay.Size, ho);
                        ScreenSelfTest.Check("hudOverlay.shownForAddedWindow", overlay.Visible && overlay.LastLayeredUpdateOk && overlay.ActualWindowBounds == expect,
                            "visible=" + overlay.Visible + " ulw=" + overlay.LastLayeredUpdateOk + " windowBounds=" + overlay.ActualWindowBounds + " expect=" + expect + " size=" + overlay.Size);
                        Bitmap textSurface = overlay.SurfaceForTest;
                        bool clearCorners = textSurface != null && textSurface.Width == overlay.Size.Width && textSurface.Height == overlay.Size.Height
                            && textSurface.GetPixel(0, 0).A == 0 && textSurface.GetPixel(textSurface.Width - 1, textSurface.Height - 1).A == 0;
                        int opaquePixels = 0;
                        if (textSurface != null) for (int yy = 0; yy < textSurface.Height; yy++) for (int xx = 0; xx < textSurface.Width; xx++) if (textSurface.GetPixel(xx, yy).A > 24) opaquePixels++;
                        ScreenSelfTest.Check("hudOverlay.textOnlyNoBackground", clearCorners && opaquePixels > 30, "clearCorners=" + clearCorners + " textPixels=" + opaquePixels + " size=" + overlay.Size);
                        ScreenSelfTest.Check("hudOverlay.unaddedPidHidden", svc.GetSnapshotForPid(4) == null);
                        overlay.Hide();
                    }
                    targetForm.Close();
                }
                bool removed = svc.RemoveEntry(id);
                Thread.Sleep(1800); Application.DoEvents();
                ScreenSelfTest.Check("monitorReal.remove", removed && svc.GetEntries().Count == 0 && svc.GetSnapshot(id) == null);
                ScreenSelfTest.Check("monitorReal.helperStopped", !svc.FrameHelperRunning, svc.FrameSourceStatus);
                MonitorSettings saved = MonitorStore.Load(path);
                ScreenSelfTest.Check("monitorReal.persisted", saved.Entries.Count == 0);
            }
            finally { svc.Shutdown(); svc.Dispose(); }
        }
    }
}

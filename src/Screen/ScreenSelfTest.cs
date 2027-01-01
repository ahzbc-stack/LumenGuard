// 显示调节模块自测：--screen-selftest [报告路径]
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    internal static class ScreenSelfTest
    {
        private static readonly List<string> Lines = new List<string>();
        private static int passed, failed;

        internal static void Check(string name, bool ok, string detail = "")
        {
            if (ok) passed++; else failed++;
            Lines.Add((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : "  [" + detail + "]"));
        }

        internal static void Section(string name) { Lines.Add("-- " + name + " --"); }

        public static int Run(string reportPath)
        {
            passed = 0; failed = 0; Lines.Clear();
            string dir = Path.Combine(Path.GetTempPath(), "LumenGuardScreenTest_" + System.Diagnostics.Process.GetCurrentProcess().Id);
            try
            {
                Directory.CreateDirectory(dir);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Dpi.Init(); Paths.Init(); Lang.Init();
                TestCurve();
                TestHotkeyFormat();
                TestStore(dir);
                TestLegacyImport(dir);
                TestPreviewService(dir);
                TestDisplayManager();
                TestHotkeyRegistration();
                TestStartupTask();
                TestRealServiceLifecycle(dir);
                MonitorSelfTest.RunAll(dir);
                UpdateSelfTest.RunAll(Check, Section, dir);
                CrosshairSelfTest.RunAll(dir);
                TestUiIntegration(dir);
            }
            catch (Exception ex)
            {
                failed++;
                Lines.Add("FAIL unhandled  [" + ex.GetType().Name + ": " + ex.Message + "]");
                Lines.Add(ex.StackTrace ?? "");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
            Lines.Add("TOTAL passed=" + passed + " failed=" + failed);
            string text = string.Join(Environment.NewLine, Lines.ToArray()) + Environment.NewLine;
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

        // ------------------------------------------------------------ 曲线

        private static ushort ExpectedValue(int channel, int index, ScreenAdjustment a)
        {
            double gamma = a.GammaPercent / 100.0;
            double contrast = a.Contrast / 100.0;
            double brightness = a.Brightness / 100.0;
            double gain = (channel == 0 ? a.Red : (channel == 1 ? a.Green : a.Blue)) / 100.0;
            double y = Math.Pow(index / 255.0, 1.0 / gamma);
            y = (y - 0.5) * contrast + 0.5;
            y = Math.Max(0.0, Math.Min(1.0, y));
            y = y * brightness * gain;
            y = Math.Max(0.0, Math.Min(1.0, y));
            return (ushort)Math.Round(y * 65535.0);
        }

        private static void TestCurve()
        {
            Section("伽马曲线");
            ushort[] identity = ScreenCurve.Identity();
            ushort[] def = ScreenCurve.Build(new ScreenAdjustment());
            Check("curve.identityLength", identity.Length == 768 && def.Length == 768);
            bool same = true;
            for (int i = 0; i < 768; i++) if (identity[i] != def[i] || identity[i] != ((i % 256) * 257)) { same = false; break; }
            Check("curve.defaultIsIdentity", same);
            Check("curve.nullIsIdentity", ArrayEquals(ScreenCurve.Build(null), identity));
            Check("curve.endpoints", def[0] == 0 && def[255] == 65535 && def[256] == 0 && def[511] == 65535);

            var a = new ScreenAdjustment();
            a.Brightness = 80; a.Contrast = 120; a.GammaPercent = 150; a.Red = 90; a.Green = 100; a.Blue = 110;
            Check("curve.formulaSample", CurveMatches(a));
            a.Brightness = 200; a.Contrast = 200; a.GammaPercent = 300; a.Red = 200; a.Green = 200; a.Blue = 200;
            Check("curve.clampMax", CurveMatches(a));
            a.Brightness = 0; a.Contrast = 0; a.GammaPercent = 30; a.Red = 0; a.Green = 0; a.Blue = 0;
            Check("curve.clampMin", CurveMatches(a));
            a = new ScreenAdjustment(); a.Brightness = 50;
            Check("curve.brightnessHalf", ScreenCurve.Build(a)[128] == ExpectedValue(0, 128, a));

            bool mono = true;
            int[][][] combos = new int[][][]
            {
                new int[][] { new int[] { 70, 95, 130, 100, 95, 90 } },
                new int[][] { new int[] { 150, 125, 70, 110, 100, 90 } },
                new int[][] { new int[] { 200, 200, 300, 200, 200, 200 } },
                new int[][] { new int[] { 0, 50, 30, 0, 0, 0 } },
                new int[][] { new int[] { 100, 0, 100, 100, 100, 100 } },
                new int[][] { new int[] { 100, 200, 100, 200, 0, 100 } },
                new int[][] { new int[] { 33, 177, 250, 12, 188, 77 } },
                new int[][] { new int[] { 100, 100, 30, 100, 100, 100 } }
            };
            for (int k = 0; k < combos.Length && mono; k++)
            {
                int[] v = combos[k][0];
                var t = new ScreenAdjustment();
                t.Brightness = v[0]; t.Contrast = v[1]; t.GammaPercent = v[2]; t.Red = v[3]; t.Green = v[4]; t.Blue = v[5];
                ushort[] ramp = ScreenCurve.Build(t);
                for (int c = 0; c < 3 && mono; c++)
                    for (int i = 1; i < 256; i++)
                        if (ramp[c * 256 + i] < ramp[c * 256 + i - 1]) { mono = false; break; }
                if (!CurveMatches(t)) mono = false;
            }
            Check("curve.monotonicAndExpected", mono);

            a = new ScreenAdjustment(); a.Brightness = 500; a.GammaPercent = 1; a.Normalize();
            Check("adjustment.normalize", a.Brightness == 200 && a.GammaPercent == 30 && a.Red == 100);
        }

        private static bool CurveMatches(ScreenAdjustment a)
        {
            ScreenAdjustment copy = a.Clone(); copy.Normalize();
            ushort[] ramp = ScreenCurve.Build(a);
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < 256; i++)
                    if (ramp[c * 256 + i] != ExpectedValue(c, i, copy)) return false;
            return true;
        }

        private static bool ArrayEquals(ushort[] a, ushort[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ------------------------------------------------------------ 热键格式

        private static void TestHotkeyFormat()
        {
            Section("热键格式");
            Check("hotkey.formatCtrlAltB", ScreenHotkeyText.Format(ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Alt, 0x42) == "Ctrl+Alt+B");
            Check("hotkey.formatSingleF9", ScreenHotkeyText.Format(0, 0x78) == "F9");
            Check("hotkey.formatShiftF11", ScreenHotkeyText.Format(ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Shift, 0x7A) == "Ctrl+Shift+F11");
            Check("hotkey.validSingleKeys", ScreenHotkeyText.IsValid(0, 0x78) && ScreenHotkeyText.IsValid(0, 0x50) && ScreenHotkeyText.IsValid(0, 0x31));
            Check("hotkey.rejectModifierAndMouse", !ScreenHotkeyText.IsValid(0, 0x11) && !ScreenHotkeyText.IsValid(0, 0x10) && !ScreenHotkeyText.IsValid(0, 0x01) && !ScreenHotkeyText.IsValid(0, 0));
            Check("hotkey.rejectWinKeyAndRange", !ScreenHotkeyText.IsValid(0, 0x5B) && !ScreenHotkeyText.IsValid(0, 0xFF));
            Check("hotkey.keyNames", ScreenHotkeyText.KeyName(0x26) == "Up" && ScreenHotkeyText.KeyName(0x7A) == "F11" && ScreenHotkeyText.KeyName(0x31) == "1");
        }

        // ------------------------------------------------------------ 设置持久化

        private static void TestStore(string dir)
        {
            Section("设置持久化");
            string path = Path.Combine(dir, "screen.json");
            var s = new ScreenSettings();
            s.ApplyOnStartup = false; s.RestoreOnExit = true;
            s.LastAll = new ScreenAdjustment(); s.LastAll.Brightness = 80; s.LastAll.GammaPercent = 120;
            var a1 = new ScreenAdjustment(); a1.Brightness = 75; a1.Blue = 88;
            var a2 = new ScreenAdjustment(); a2.Contrast = 130; a2.Red = 105;
            s.SetMonitor("DISP1", a1); s.SetMonitor("DISP2", a2);
            var p = new ScreenPreset(); p.Name = "夜间"; p.HotkeyModifiers = ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Alt; p.HotkeyKey = 0x4E; p.Adjust = a1.Clone(); s.Presets.Add(p);
            var p2 = new ScreenPreset(); p2.Name = "无热键"; p2.Adjust = new ScreenAdjustment(); s.Presets.Add(p2);
            Check("store.save", ScreenStore.Save(path, s) && File.Exists(path));
            ScreenSettings loaded = ScreenStore.Load(path);
            Check("store.options", !loaded.ApplyOnStartup && loaded.RestoreOnExit);
            Check("store.lastAll", loaded.LastAll.Brightness == 80 && loaded.LastAll.GammaPercent == 120);
            Check("store.monitors", loaded.Monitors.Count == 2 && loaded.GetMonitor("DISP1").Blue == 88 && loaded.GetMonitor("DISP2").Red == 105);
            Check("store.presets", loaded.Presets.Count == 2 && loaded.Presets[0].Name == "夜间" && loaded.Presets[0].Adjust.Brightness == 75);
            Check("store.hotkeys", loaded.Presets[0].HotkeyKey == 0x4E && (loaded.Presets[0].HotkeyModifiers & ScreenHotkeyMasks.Mask) == 3 && !loaded.Presets[1].HasHotkey);
            Check("store.missingFallback", ScreenStore.Load(Path.Combine(dir, "missing.json")).ApplyOnStartup);
            string broken = Path.Combine(dir, "broken.json"); File.WriteAllText(broken, "{ this is not json");
            Check("store.brokenFallback", ScreenStore.Load(broken).Presets.Count == 0);
        }

        private static void TestLegacyImport(string dir)
        {
            Section("GammaPal 旧配置导入");
            string legacy = string.Join("\n", new string[]
            {
                "{",
                "  \"Version\": 1,",
                "  \"StartWithWindows\": true,",
                "  \"ApplyOnStartup\": false,",
                "  \"RestoreOnExit\": false,",
                "  \"MinimizeToTray\": true,",
                "  \"LastAll\": { \"Brightness\": 110, \"Contrast\": 105, \"GammaPercent\": 120, \"Red\": 96, \"Green\": 100, \"Blue\": 90 },",
                "  \"Displays\": {",
                "    \"DISP1\": { \"Brightness\": 85, \"Contrast\": 90, \"GammaPercent\": 130, \"Red\": 100, \"Green\": 92, \"Blue\": 80 },",
                "    \"DISP2\": { \"Brightness\": 120, \"Contrast\": 110, \"GammaPercent\": 90, \"Red\": 105, \"Green\": 100, \"Blue\": 100 }",
                "  },",
                "  \"Presets\": [",
                "    { \"Name\": \"夜间护眼\", \"Adjust\": { \"Brightness\": 72, \"Contrast\": 94, \"GammaPercent\": 122, \"Red\": 100, \"Green\": 94, \"Blue\": 82 }, \"HotkeyModifiers\": 3, \"HotkeyKey\": 78 },",
                "    { \"Name\": \"坏热键\", \"Adjust\": { \"Brightness\": 100, \"Contrast\": 100, \"GammaPercent\": 100, \"Red\": 100, \"Green\": 100, \"Blue\": 100 }, \"HotkeyModifiers\": 0, \"HotkeyKey\": 17 }",
                "  ]",
                "}"
            });
            string legacyPath = Path.Combine(dir, "legacy-gamma.json"); File.WriteAllText(legacyPath, legacy, new UTF8Encoding(false));
            bool imported; string dest = Path.Combine(dir, "imported.json");
            ScreenSettings s = ScreenStore.LoadOrImport(dest, legacyPath, true, out imported);
            Check("legacy.importedFlag", imported);
            Check("legacy.options", !s.ApplyOnStartup && !s.RestoreOnExit);
            Check("legacy.lastAll", s.LastAll.Brightness == 110 && s.LastAll.Blue == 90 && s.LastAll.GammaPercent == 120);
            Check("legacy.monitors", s.Monitors.Count == 2 && s.GetMonitor("DISP1").Brightness == 85 && s.GetMonitor("DISP2").Red == 105);
            Check("legacy.presets", s.Presets.Count == 2 && s.Presets[0].Name == "夜间护眼" && s.Presets[0].Adjust.Brightness == 72);
            Check("legacy.hotkeys", s.Presets[0].HotkeyDisplay == "Ctrl+Alt+N" && !s.Presets[1].HasHotkey);

            var listStyle = ScreenLegacyImport.Import("{\"Displays\":[{\"Key\":\"D3\",\"Value\":{\"Brightness\":66}}],\"Presets\":[]}");
            Check("legacy.arrayMonitors", listStyle.Monitors.Count == 1 && listStyle.GetMonitor("D3").Brightness == 66);

            bool imported2; ScreenStore.LoadOrImport(dest, legacyPath, true, out imported2);
            ScreenStore.Save(dest, s);
            bool imported3; ScreenSettings reloaded = ScreenStore.LoadOrImport(dest, legacyPath, true, out imported3);
            Check("legacy.noReimportAfterOwnSave", !imported3 && reloaded.Presets.Count == 2 && reloaded.LastAll.Brightness == 110);

            string oldDir = Path.Combine(dir, "old-pavise-data");
            string newDir = Path.Combine(dir, "new-lumenguard-data");
            Directory.CreateDirectory(oldDir); Directory.CreateDirectory(newDir);
            File.WriteAllText(Path.Combine(oldDir, "Pavise.games.txt"), "EscapeFromTarkov|E:\\TKF\n");
            File.WriteAllText(Path.Combine(oldDir, "Pavise.profiles.dat"), "profile-data");
            File.WriteAllText(Path.Combine(oldDir, "Pavise.whitelist.txt"), "white-data");
            int copied = Paths.ImportLegacyPaviseDataFrom(oldDir, newDir);
            Check("legacyData.copy", copied == 3 && File.Exists(Path.Combine(newDir, "LumenGuard.games.txt")) && File.Exists(Path.Combine(newDir, "LumenGuard.profiles.dat")) && File.Exists(Path.Combine(newDir, "LumenGuard.whitelist.txt")), "copied=" + copied);
            File.WriteAllText(Path.Combine(oldDir, "Pavise.games.txt"), "changed");
            int copiedAgain = Paths.ImportLegacyPaviseDataFrom(oldDir, newDir);
            Check("legacyData.idempotentNoOverwrite", copiedAgain == 0 && File.ReadAllText(Path.Combine(newDir, "LumenGuard.games.txt")).StartsWith("EscapeFromTarkov"));
        }

        // ------------------------------------------------------------ 业务服务（预览模式不写显卡）

        private static void TestPreviewService(string dir)
        {
            Section("显示调节业务");
            string path = Path.Combine(dir, "preview.json");
            var svc = new ScreenService(path, true, false);
            svc.PreparePreview();
            Check("service.previewPresets", svc.Presets.Count == 2 && svc.Presets[0].Name == "夜间护眼");
            svc.SetField(ScreenField.Brightness, 86);
            Check("service.liveField", svc.CurrentAdjustment.Brightness == 86);
            svc.SetField(ScreenField.Brightness, 999);
            Check("service.liveClamp", svc.CurrentAdjustment.Brightness == 200);
            svc.ApplyPreset(0, false);
            Check("service.applyPreset", svc.CurrentAdjustment.Brightness == 72 && svc.CurrentAdjustment.GammaPercent == 122);
            svc.ApplyPreset(1, true);
            Check("service.applyPresetAll", svc.CurrentAdjustment.Brightness == 108 && svc.CurrentAdjustment.Contrast == 112);
            svc.ResetTargets(false);
            Check("service.resetTargets", svc.CurrentAdjustment.IsDefault);
            svc.ApplyPreset(0, false);
            svc.NudgeBrightness(5);
            Check("service.nudgeBrightness", svc.CurrentAdjustment.Brightness == 77);
            svc.NudgeBrightness(-100);
            Check("service.nudgeClamp", svc.CurrentAdjustment.Brightness == 0);

            int before = svc.Presets.Count;
            uint mods = ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Alt | ScreenHotkeyMasks.Shift;
            svc.AddPreset("测试预设", mods, 0x7B, svc.CurrentAdjustment);
            Check("service.addPreset", svc.Presets.Count == before + 1 && svc.Presets[before].Name == "测试预设" && svc.Presets[before].HotkeyDisplay == "Ctrl+Alt+Shift+F12");
            string dup = svc.ValidateHotkey(mods, 0x7B, -1);
            Check("service.duplicateHotkeyRejected", dup != null && dup.IndexOf("已分配") >= 0, dup ?? "null");
            string invalid = svc.ValidateHotkey(0, 0x11, -1);
            Check("service.invalidHotkeyRejected", invalid != null);
            Check("service.validateSelfAllowed", svc.ValidateHotkey(mods, 0x7B, before) == null);
            svc.EditPreset(before, "改名预设", mods, 0x7B);
            Check("service.editPreset", svc.Presets[before].Name == "改名预设" && svc.Presets[before].HotkeyDisplay == "Ctrl+Alt+Shift+F12");
            svc.ApplyPreset(1, false);
            svc.UpdatePresetFromCurrent(before);
            Check("service.updatePresetFromCurrent", svc.Presets[before].Adjust.Brightness == 108 && svc.Presets[before].HasHotkey);
            svc.SetApplyOnStartup(false); svc.SetRestoreOnExit(false);
            svc.SaveNow();
            Check("service.saveFile", File.Exists(path) && svc.Presets.Count == before + 1);
            ScreenSettings saved = ScreenStore.Load(path);
            Check("service.savedOptions", !saved.ApplyOnStartup && !saved.RestoreOnExit && saved.Presets.Count == before + 1);
            svc.DeletePreset(before);
            Check("service.deletePreset", svc.Presets.Count == before);
            if (svc.DisplayCount > 0)
            {
                svc.SelectDevice(svc.GetDisplays()[0].DeviceName);
                Check("service.selectDevice", svc.SelectedDevice == svc.GetDisplays()[0].DeviceName);
                svc.SelectDevice(null);
                Check("service.selectAll", svc.SelectedDevice == null);
            }
            svc.Dispose();
        }

        // ------------------------------------------------------------ 真实显示器读写/还原

        private static void TestDisplayManager()
        {
            Section("真实显示器伽马表读写与还原");
            using (var dm = new ScreenDisplayManager())
            {
                dm.Refresh();
                List<ScreenDisplayInfo> list = dm.Displays;
                Check("display.enumerate", list.Count > 0, "count=" + list.Count);
                if (list.Count == 0) return;
                Lines.Add("INFO display.first=" + list[0].DeviceName + " " + list[0].Width + "x" + list[0].Height + " primary=" + list[0].IsPrimary);
                for (int di = 0; di < list.Count && di < 2; di++)
                {
                    string dev = list[di].DeviceName;
                    var before = new ushort[ScreenCurve.RampLength];
                    int err;
                    bool read = dm.GetCurrentRamp(dev, before, out err);
                    Check("display.read[" + dev + "]", read, "Win32=" + err);
                    if (!read) continue;
                    var adj = new ScreenAdjustment();
                    adj.Brightness = 97; adj.Contrast = 101; adj.GammaPercent = 105; adj.Red = 99; adj.Green = 100; adj.Blue = 101;
                    bool set = false, restored = false;
                    try
                    {
                        ushort[] wanted = ScreenCurve.Build(adj);
                        set = dm.SetRamp(dev, wanted, out err);
                        Check("display.write[" + dev + "]", set, "Win32=" + err);
                        if (set)
                        {
                            var got = new ushort[ScreenCurve.RampLength];
                            bool rb = dm.GetCurrentRamp(dev, got, out err);
                            Check("display.readback[" + dev + "]", rb && ArrayEquals(got, wanted), "Win32=" + err);
                        }
                        dm.Refresh();
                        Check("display.originalCache[" + dev + "]", dm.HasOriginal(dev));
                        restored = dm.RestoreOriginal(dev, out err);
                        Check("display.restore[" + dev + "]", restored, "Win32=" + err);
                        if (restored)
                        {
                            var now = new ushort[ScreenCurve.RampLength];
                            bool rb = dm.GetCurrentRamp(dev, now, out err);
                            Check("display.originalReadback[" + dev + "]", rb && ArrayEquals(now, before), "Win32=" + err);
                        }
                    }
                    finally
                    {
                        if (!restored && set)
                        {
                            try { dm.Refresh(); dm.RestoreOriginal(dev, out err); } catch { }
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------ 全局热键注册与消息分发

        private static void TestHotkeyRegistration()
        {
            Section("全局热键注册与分发");
            using (var hk = new ScreenHotkeys())
            {
                uint mods = ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Alt | ScreenHotkeyMasks.Shift;
                uint chosen = 0; int err = 0;
                for (uint vk = 0x78; vk <= 0x7B; vk++)
                {
                    if (hk.Probe(mods, vk, out err)) { chosen = vk; break; }
                }
                Check("hotkeys.probeAvailable", chosen != 0, "lastError=" + err);
                if (chosen == 0) return;
                var p = new ScreenPreset();
                p.Name = "自测"; p.HotkeyModifiers = mods; p.HotkeyKey = chosen;
                var presets = new List<ScreenPreset>(); presets.Add(p);
                int got = -1;
                hk.RegisterAll(presets, delegate(int id) { got = id; });
                Check("hotkeys.registered", hk.IsRegistered(ScreenHotkeys.PresetHotkeyBase), "vk=0x" + chosen.ToString("X2"));
                if (hk.IsRegistered(ScreenHotkeys.PresetHotkeyBase))
                {
                    ScreenNative.PostMessage(hk.Handle, ScreenNative.WM_HOTKEY, (IntPtr)ScreenHotkeys.PresetHotkeyBase, IntPtr.Zero);
                    for (int i = 0; i < 30 && got < 0; i++) { Application.DoEvents(); Thread.Sleep(10); }
                    Check("hotkeys.messageDispatch", got == ScreenHotkeys.PresetHotkeyBase, "got=" + got);
                }
                hk.UnregisterAll();
                Check("hotkeys.unregistered", !hk.IsRegistered(ScreenHotkeys.PresetHotkeyBase));
            }
        }

        // ------------------------------------------------------------ 真实服务启动 / 应用 / 退出还原

        private static void TestRealServiceLifecycle(string dir)
        {
            Section("真实显示服务启动、应用与退出还原");
            string dev = null;
            var before = new ushort[ScreenCurve.RampLength];
            using (var probe = new ScreenDisplayManager())
            {
                probe.Refresh();
                if (probe.Count > 0)
                {
                    dev = probe.Displays[0].DeviceName;
                    int err;
                    if (!probe.GetCurrentRamp(dev, before, out err)) dev = null;
                }
            }
            if (dev == null) { Check("service.realStartup", false, "没有可读写的显示器"); return; }

            string path = Path.Combine(dir, "real-service.json");
            var adj = new ScreenAdjustment();
            adj.Brightness = 96; adj.Contrast = 102; adj.GammaPercent = 106; adj.Red = 99; adj.Green = 100; adj.Blue = 101;
            var settings = new ScreenSettings();
            settings.ApplyOnStartup = true; settings.RestoreOnExit = true;
            settings.SetMonitor(dev, adj);
            settings.LastAll = adj.Clone();
            ScreenStore.Save(path, settings);

            var svc = new ScreenService(path, false, false);
            try
            {
                svc.Start();
                Check("service.realStartup", svc.StatusText.IndexOf("应用失败") < 0, svc.StatusText);
                var applied = new ushort[ScreenCurve.RampLength];
                using (var verify = new ScreenDisplayManager())
                {
                    verify.Refresh(); int err;
                    bool read = verify.GetCurrentRamp(dev, applied, out err);
                    Check("service.realStartupAppliedRamp", read && ArrayEquals(applied, ScreenCurve.Build(adj)), "Win32=" + err);
                }
                svc.SetField(ScreenField.Brightness, 88);
                Check("service.realLiveField", svc.CurrentAdjustment.Brightness == 88);
            }
            finally { svc.Shutdown(); svc.Dispose(); }

            var after = new ushort[ScreenCurve.RampLength];
            using (var verify = new ScreenDisplayManager())
            {
                verify.Refresh(); int err;
                bool read = verify.GetCurrentRamp(dev, after, out err);
                Check("service.shutdownRestoredOriginal", read && ArrayEquals(after, before), "Win32=" + err);
            }
        }

        // ------------------------------------------------------------ 开机自启计划任务

        private static void TestStartupTask()
        {
            Section("开机自启计划任务");
            bool before = false;
            try { before = TaskHelper.TaskExists(); } catch { }
            bool created = false, cleanupOk = true;
            try
            {
                int rc = TaskHelper.CreateStartupTask();
                created = rc == 0 && TaskHelper.TaskExists();
                Check("startupTask.create", created, "rc=" + rc);
            }
            finally
            {
                if (created)
                {
                    int drc = TaskHelper.DeleteStartupTask();
                    cleanupOk = drc == 0 && !TaskHelper.TaskExists();
                }
            }
            Check("startupTask.delete", cleanupOk);
            if (before)
            {
                try { TaskHelper.CreateStartupTask(); } catch { }
            }
        }

        // ------------------------------------------------------------ 界面与托盘集成（预览模式，不改真实显卡）

        private static object FieldOf(object target, string name)
        {
            FieldInfo fi = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (fi == null) throw new MissingFieldException(target.GetType().Name, name);
            return fi.GetValue(target);
        }

        private static object InvokePrivate(object target, string name, params object[] args)
        {
            MethodInfo mi = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (mi == null) throw new MissingMethodException(target.GetType().Name, name);
            return mi.Invoke(target, args);
        }

        private static PillButton FindPill(Control root, string text)
        {
            foreach (Control c in root.Controls)
            {
                var b = c as PillButton;
                if (b != null && b.Text == text) return b;
                PillButton nested = FindPill(c, text);
                if (nested != null) return nested;
            }
            return null;
        }

        private static void TestUiIntegration(string dir)
        {
            Section("界面与托盘集成（预览模式）");
            var core = new SuppressionCore();
            var tamer = new Tamer(core);
            var mode = new GameMode(dir, core);
            using (var svc = new ScreenService(Path.Combine(dir, "ui-screen.json"), true, false))
            {
                svc.PreparePreview();
                var uiMonitor = new MonitorService(Path.Combine(dir, "ui-monitor.json"), mode, true);
                uiMonitor.PreparePreview();
                using (Icon icon = IconArt.MakeIcon(Dpi.S(24)))
                using (var form = new PanelForm(tamer, mode, svc, uiMonitor, icon, true))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-20000, -20000);
                    form.ShowInTaskbar = false;
                    form.Show();
                    Application.DoEvents();
                    form.ShowPageForShot(PageId.Screen);
                    Application.DoEvents();

                    var sliders = (ScreenSliderRow[])FieldOf(form, "screenSliders");
                    var presetList = (ScreenPresetList)FieldOf(form, "screenPresetList");
                    var status = (Label)FieldOf(form, "lblScreenStatus");
                    Check("ui.pageBuilt", sliders != null && sliders.Length == 6 && presetList != null && presetList.PresetCount == 2,
                        "presets=" + (presetList != null ? presetList.PresetCount : -1));
                    if (sliders == null) return;

                    sliders[0].Value = 150;
                    Application.DoEvents();
                    Check("ui.sliderLiveChange", svc.CurrentAdjustment.Brightness == 150 && status.Text.IndexOf("150%") >= 0, status.Text);
                    sliders[2].Value = 130;
                    Application.DoEvents();
                    Check("ui.sliderGammaChange", svc.CurrentAdjustment.GammaPercent == 130, "gamma=" + svc.CurrentAdjustment.GammaPercent);
                    sliders[3].Value = 90;
                    Application.DoEvents();
                    Check("ui.sliderRedChange", svc.CurrentAdjustment.Red == 90);
                    sliders[0].Value = 100; sliders[2].Value = 100; sliders[3].Value = 100;
                    Application.DoEvents();

                    var swApply = (Toggle)FieldOf(form, "swScreenApply");
                    bool applyBefore = svc.ApplyOnStartup;
                    if (swApply != null)
                    {
                        swApply.Checked = !applyBefore;
                        Application.DoEvents();
                        Check("ui.applyOnStartupToggle", svc.ApplyOnStartup != applyBefore);
                        swApply.Checked = applyBefore;
                        Application.DoEvents();
                    }
                    else Check("ui.applyOnStartupToggle", false, "toggle missing");

                    svc.ApplyPreset(0, false);
                    Application.DoEvents();
                    Check("ui.presetSyncSliders", sliders[0].Value == 72 && sliders[2].Value == 122,
                        "brightness=" + sliders[0].Value + " gamma=" + sliders[2].Value);

                    if (svc.DisplayCount > 0)
                    {
                        InvokePrivate(form, "OnScreenTargetChanged", 1);
                        Application.DoEvents();
                        Check("ui.selectSingleDisplay", svc.SelectedDevice == svc.GetDisplays()[0].DeviceName);
                        InvokePrivate(form, "OnScreenTargetChanged", 0);
                        Application.DoEvents();
                        Check("ui.selectAllDisplays", svc.SelectedDevice == null);
                    }

                    var reset = (PillButton)FieldOf(form, "btnScreenReset");
                    if (reset != null) { reset.PerformClick(); Application.DoEvents(); }
                    Check("ui.resetButton", svc.CurrentAdjustment.IsDefault, svc.CurrentAdjustment.ToString());

                    bool accepted = false; string dlgName = null; uint dlgMods = 999, dlgKey = 999;
                    using (var dlg = new ScreenPresetDialog("保存预设", "测试预设", 0, 0, "将保存：" + svc.CurrentAdjustment,
                        delegate(uint m, uint k) { return null; }, true))
                    {
                        dlg.StartPosition = FormStartPosition.Manual;
                        dlg.Location = new Point(-20000, -20000);
                        dlg.ShowInTaskbar = false;
                        dlg.Show();
                        Application.DoEvents();
                        var tb = (TextBox)FieldOf(dlg, "tbName");
                        tb.Text = "热键预设";
                        var rec = (ScreenHotkeyBox)FieldOf(dlg, "recorder");
                        rec.StartRecording();
                        InvokePrivate(rec, "OnKeyDown", new KeyEventArgs(Keys.F9));
                        Application.DoEvents();
                        Check("ui.dialogRecordsSingleKey", rec.HasHotkey && rec.DisplayText == "F9", rec.DisplayText);
                        InvokePrivate(dlg, "TryAccept");
                        Application.DoEvents();
                        accepted = dlg.DialogResult == DialogResult.OK;
                        dlgName = dlg.ResultName; dlgMods = dlg.ResultModifiers; dlgKey = dlg.ResultKey;
                        dlg.Close();
                    }
                    Check("ui.dialogAccept", accepted && dlgName == "热键预设" && dlgKey == 0x78 && dlgMods == 0, dlgName + " / " + dlgKey);

                    using (var dlg = new ScreenPresetDialog("保存预设", "示例", 0, 0, "将保存：默认",
                        delegate(uint m, uint k) { return null; }, false))
                    {
                        dlg.StartPosition = FormStartPosition.Manual;
                        dlg.Location = new Point(-20000, -20000);
                        dlg.ShowInTaskbar = false;
                        dlg.Show();
                        Application.DoEvents();
                        var tb = (TextBox)FieldOf(dlg, "tbName");
                        tb.Text = "";
                        InvokePrivate(dlg, "TryAccept");
                        var msg = (Label)FieldOf(dlg, "lblMessage");
                        Check("ui.dialogRejectsEmptyName", dlg.DialogResult == DialogResult.None && msg.Text.IndexOf("请输入") >= 0, msg.Text);
                        dlg.Close();
                    }

                    if (accepted)
                    {
                        svc.AddPreset(dlgName, dlgMods, dlgKey, new ScreenAdjustment());
                        Application.DoEvents();
                        Check("ui.presetListRefreshes", presetList.PresetCount == 3, "count=" + presetList.PresetCount);
                    }

                    using (var box = new ScreenHotkeyBox())
                    {
                        bool changed = false;
                        box.ValueChanged += delegate { changed = true; };
                        box.StartRecording();
                        InvokePrivate(box, "OnKeyDown", new KeyEventArgs(Keys.ControlKey));
                        bool waiting = box.IsRecording;
                        InvokePrivate(box, "OnKeyDown", new KeyEventArgs(Keys.F9));
                        Check("ui.hotkeyBoxSingleKey", waiting && changed && box.HasHotkey && box.DisplayText == "F9" && box.Key == 0x78, box.DisplayText);
                        box.StartRecording();
                        InvokePrivate(box, "OnKeyDown", new KeyEventArgs(Keys.Back));
                        Check("ui.hotkeyBoxClear", !box.HasHotkey && !box.IsRecording);
                    }

                    if (svc.Presets.Count < 3) { svc.AddPreset("待删除预设", 0, 0, new ScreenAdjustment()); Application.DoEvents(); }

                    // 回归：关闭预设右键菜单时不能释放 ContextMenuStrip；编辑 / 删除弹窗期间菜单对象必须仍有效。
                    try
                    {
                        InvokePrivate(form, "ShowScreenPresetMenu", 0, new Point(-18000, -18000));
                        Application.DoEvents();
                        var firstMenu = FieldOf(form, "screenPresetMenu") as ContextMenuStrip;
                        if (firstMenu != null) firstMenu.Close();
                        Application.DoEvents();
                        ScreenSelfTest.Check("ui.screenPresetMenuSurvivesClose", firstMenu != null && !firstMenu.IsDisposed, firstMenu == null ? "missing" : firstMenu.IsDisposed.ToString());
                        InvokePrivate(form, "ShowScreenPresetMenu", 0, new Point(-18000, -18000));
                        Application.DoEvents();
                        var secondMenu = FieldOf(form, "screenPresetMenu") as ContextMenuStrip;
                        ScreenSelfTest.Check("ui.screenPresetMenuReplaced", firstMenu != null && firstMenu.IsDisposed && secondMenu != null && !secondMenu.IsDisposed && !ReferenceEquals(firstMenu, secondMenu));
                        if (secondMenu != null) secondMenu.Close();
                        Application.DoEvents();
                    }
                    catch (Exception ex) { ScreenSelfTest.Check("ui.screenPresetMenuLifecycle", false, ex.GetType().Name + ": " + ex.Message); }

                    // 回归：从右键菜单点击「删除」时弹出的确认对话框会关闭菜单；菜单对象不能在点击回调期间被释放。
                    int beforeDelete = svc.Presets.Count;
                    bool deleteInvoked = false; string deleteError = "";
                    if (beforeDelete >= 3)
                    {
                        System.Windows.Forms.Timer closer = null;
                        try
                        {
                            InvokePrivate(form, "ShowScreenPresetMenu", 2, new Point(-18000, -18000));
                            Application.DoEvents();
                            var delMenu = FieldOf(form, "screenPresetMenu") as ContextMenuStrip;
                            ToolStripItem delItem = null;
                            if (delMenu != null)
                                foreach (ToolStripItem it in delMenu.Items) if (it.Text == "删除") { delItem = it; break; }
                            if (delMenu == null || delItem == null) deleteError = "未找到删除菜单项";
                            else
                            {
                                closer = new System.Windows.Forms.Timer(); closer.Interval = 80; int ticks = 0;
                                closer.Tick += delegate
                                {
                                    ticks++;
                                    PaviseDialog pd = null;
                                    foreach (Form of in Application.OpenForms) { pd = of as PaviseDialog; if (pd != null) break; }
                                    if (pd == null) { if (ticks > 8) closer.Stop(); return; }
                                    PillButton ok = FindPill(pd, Lang.T("dlg.confirm"));
                                    if (ok != null) { closer.Stop(); ok.PerformClick(); }
                                    else if (ticks > 30) { closer.Stop(); pd.Close(); }
                                };
                                closer.Start();
                                MethodInfo onItem = typeof(ToolStripDropDown).GetMethod("OnItemClicked", BindingFlags.Instance | BindingFlags.NonPublic);
                                if (onItem == null) deleteError = "OnItemClicked 不可用";
                                else
                                {
                                    try
                                    {
                                        // 先触发菜单项点击（打开模态确认框并删除），再走原生下拉菜单在点击后执行的 OnItemClicked。
                                        delItem.PerformClick();
                                        onItem.Invoke(delMenu, new object[] { new ToolStripItemClickedEventArgs(delItem) });
                                        deleteInvoked = true;
                                    }
                                    catch (Exception ex)
                                    {
                                        Exception inner = ex.InnerException ?? ex;
                                        deleteError = inner.GetType().Name + ": " + inner.Message;
                                    }
                                }
                            }
                        }
                        catch (Exception ex) { deleteError = ex.GetType().Name + ": " + ex.Message; }
                        finally { if (closer != null) { try { closer.Stop(); closer.Dispose(); } catch { } } }
                        Application.DoEvents();
                        ScreenSelfTest.Check("ui.screenPresetMenuDeleteWithDialog", deleteInvoked && svc.Presets.Count == beforeDelete - 1,
                            deleteError.Length > 0 ? deleteError : ("count=" + svc.Presets.Count + " before=" + beforeDelete));
                        var afterMenu = FieldOf(form, "screenPresetMenu") as ContextMenuStrip;
                        if (afterMenu != null && !afterMenu.IsDisposed) afterMenu.Close();
                        Application.DoEvents();
                    }

                    form.RealExit = true;
                    form.Close();
                }

                var tray = new TrayMenu(tamer, mode, svc, delegate { }, delegate { }, delegate { }, delegate { });
                ToolStripMenuItem disp = null;
                foreach (ToolStripItem item in tray.Strip.Items)
                {
                    var mi = item as ToolStripMenuItem;
                    if (mi != null && mi.Text == "显示调节") { disp = mi; break; }
                }
                Check("ui.traySubmenu", disp != null);
                ToolStripItem presetItem = null;
                if (disp != null)
                {
                    for (int i = 0; i < disp.DropDownItems.Count; i++)
                    {
                        ToolStripItem it = disp.DropDownItems[i];
                        if (it.Text != null && it.Text.StartsWith("竞技鲜明")) { presetItem = it; break; }
                    }
                }
                if (presetItem != null) presetItem.PerformClick();
                Application.DoEvents();
                Check("ui.trayApplyPreset", presetItem != null && svc.CurrentAdjustment.Brightness == 108 && svc.CurrentAdjustment.Contrast == 112, svc.CurrentAdjustment.ToString());
                tray.Strip.Dispose();
                uiMonitor.Dispose();
            }
        }
    }
}

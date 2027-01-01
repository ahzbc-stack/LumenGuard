// 准星功能自测：设置归一化与读写、绘制、位置计算、热键切换和设置对话框
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    internal static class CrosshairSelfTest
    {
        public static void RunAll(string dir)
        {
            TestSettingsAndStore(dir);
            TestRendererAndGeometry();
            TestDialog();
            TestHotkeyAndToggle(dir);
        }

        private static void TestSettingsAndStore(string dir)
        {
            ScreenSelfTest.Section("准星设置与配置读写");
            var d = new CrosshairSettings();
            ScreenSelfTest.Check("crosshair.defaults", d.Style == CrosshairSettings.StyleCross && d.CrosshairColor == CrosshairSettings.DefaultCrosshairColor
                && d.Size == 12 && d.Thickness == 2 && d.OpacityPercent == 85 && d.OffsetX == 0 && d.OffsetY == 0
                && d.HotkeyModifiers == CrosshairSettings.DefaultHotkeyModifiers && d.HotkeyKey == CrosshairSettings.DefaultHotkeyKey);
            var bad = new CrosshairSettings();
            bad.Style = 9; bad.CrosshairColor = unchecked((int)0x00123456); bad.Size = 500; bad.Thickness = 99;
            bad.OpacityPercent = 1; bad.OffsetX = 99999; bad.OffsetY = -99999; bad.HotkeyModifiers = 0; bad.HotkeyKey = 0;
            bad.Normalize();
            ScreenSelfTest.Check("crosshair.normalize", bad.Style == CrosshairSettings.StyleCross && bad.CrosshairColor == unchecked((int)0xFF123456)
                && bad.Size == 200 && bad.Thickness == 20 && bad.OpacityPercent == 10 && bad.OffsetX == 4000 && bad.OffsetY == -4000
                && bad.HotkeyKey == CrosshairSettings.DefaultHotkeyKey && bad.HotkeyModifiers == CrosshairSettings.DefaultHotkeyModifiers);

            string path = Path.Combine(dir, "crosshair-store.json");
            var svc = new CrosshairService(path);
            var custom = new CrosshairSettings();
            custom.Style = CrosshairSettings.StyleDot; custom.CrosshairColor = unchecked((int)0xFF33CCFF);
            custom.Size = 18; custom.Thickness = 3; custom.OpacityPercent = 70;
            custom.OffsetX = 120; custom.OffsetY = -45;
            custom.HotkeyModifiers = ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Shift; custom.HotkeyKey = 0x5A;
            string error = svc.ApplySettings(custom);
            ScreenSelfTest.Check("crosshair.applyStopped", error == null && File.Exists(path), error ?? "");
            svc.Dispose();
            var loaded = new CrosshairService(path);
            CrosshairSettings got = loaded.GetSettings();
            ScreenSelfTest.Check("crosshair.storeRoundTrip", got.Style == CrosshairSettings.StyleDot && got.CrosshairColor == unchecked((int)0xFF33CCFF)
                && got.Size == 18 && got.Thickness == 3 && got.OpacityPercent == 70 && got.OffsetX == 120 && got.OffsetY == -45
                && got.HotkeyModifiers == (ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Shift) && got.HotkeyKey == 0x5A);
            loaded.Dispose();
        }

        private static void TestRendererAndGeometry()
        {
            ScreenSelfTest.Section("准星绘制与位置");
            var s = new CrosshairSettings();
            s.Size = 21; s.Thickness = 3; s.OpacityPercent = 100; s.CrosshairColor = unchecked((int)0xFFFF0000);
            using (Bitmap bmp = CrosshairRenderer.Render(s))
            {
                Color mid = bmp.GetPixel(10, 10); Color corner = bmp.GetPixel(0, 0); Color arm = bmp.GetPixel(0, 10);
                ScreenSelfTest.Check("crosshair.renderCross", bmp.Width == 21 && bmp.Height == 21 && mid.A == 255 && mid.R == 255 && mid.G == 0 && corner.A == 0 && arm.A == 255);
            }
            s.Style = CrosshairSettings.StyleDot; s.Size = 15; s.OpacityPercent = 50;
            using (Bitmap bmp = CrosshairRenderer.Render(s))
            {
                Color mid = bmp.GetPixel(7, 7); Color corner = bmp.GetPixel(0, 0);
                ScreenSelfTest.Check("crosshair.renderDot", bmp.Width == 15 && mid.A >= 126 && mid.A <= 129 && mid.R >= 254 && corner.A == 0, "a=" + mid.A);
            }

            var g = new CrosshairSettings(); g.Size = 20; g.OffsetX = 0; g.OffsetY = 0;
            Rectangle primary = new Rectangle(0, 0, 1920, 1080);
            ScreenSelfTest.Check("crosshair.boundsCenter", CrosshairGeometry.ComputeBounds(g, primary, primary) == new Rectangle(950, 530, 20, 20));
            g.OffsetX = 100; g.OffsetY = -50;
            ScreenSelfTest.Check("crosshair.boundsOffset", CrosshairGeometry.ComputeBounds(g, primary, primary) == new Rectangle(1050, 480, 20, 20));
            g.OffsetX = 1000; g.OffsetY = -1000;
            ScreenSelfTest.Check("crosshair.boundsClamp", CrosshairGeometry.ComputeBounds(g, primary, primary) == new Rectangle(1900, 0, 20, 20));
            g.OffsetX = 0; g.OffsetY = 0;
            ScreenSelfTest.Check("crosshair.boundsSecondary", CrosshairGeometry.ComputeBounds(g, new Rectangle(1920, 0, 1920, 1080), new Rectangle(-1920, 0, 5760, 1080)) == new Rectangle(2870, 530, 20, 20));
        }

        private static void TestDialog()
        {
            ScreenSelfTest.Section("准星设置对话框");
            CrosshairSettings captured = null;
            var start = new CrosshairSettings();
            using (var dlg = new CrosshairDialog(start, delegate(CrosshairSettings next) { captured = next; return null; }))
            {
                dlg.StartPosition = FormStartPosition.Manual; dlg.Location = new Point(-20000, -20000);
                dlg.ShowInTaskbar = false; dlg.Show(); Application.DoEvents();
                ((TechSelect)FieldOf(dlg, "styleSelect")).Index = 1;
                ((ScreenSliderRow)FieldOf(dlg, "sizeRow")).SetValueSilently(30);
                ((ScreenSliderRow)FieldOf(dlg, "thicknessRow")).SetValueSilently(4);
                ((ScreenSliderRow)FieldOf(dlg, "opacityRow")).SetValueSilently(70);
                ((ScreenSliderRow)FieldOf(dlg, "offsetXRow")).SetValueSilently(120);
                ((ScreenSliderRow)FieldOf(dlg, "offsetYRow")).SetValueSilently(-45);
                ((ScreenHotkeyBox)FieldOf(dlg, "hotkeyBox")).SetValue(ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Shift, 0x5A);
                SetField(dlg, "selectedColor", Color.FromArgb(255, 0, 128, 255));
                InvokePrivate(dlg, "Save"); Application.DoEvents();
                ScreenSelfTest.Check("crosshair.dialogCollects", captured != null && captured.Style == CrosshairSettings.StyleDot
                    && captured.CrosshairColor == unchecked((int)0xFF0080FF) && captured.Size == 30 && captured.Thickness == 4
                    && captured.OpacityPercent == 70 && captured.OffsetX == 120 && captured.OffsetY == -45
                    && captured.HotkeyModifiers == (ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Shift) && captured.HotkeyKey == 0x5A,
                    captured == null ? "null" : captured.CrosshairColor.ToString("X8"));
                dlg.Close();
            }

            bool blocked = false;
            using (var dlg = new CrosshairDialog(start, delegate(CrosshairSettings next) { blocked = true; return null; }))
            {
                dlg.StartPosition = FormStartPosition.Manual; dlg.Location = new Point(-20000, -20000);
                dlg.ShowInTaskbar = false; dlg.Show(); Application.DoEvents();
                ((ScreenHotkeyBox)FieldOf(dlg, "hotkeyBox")).ClearHotkey();
                InvokePrivate(dlg, "Save"); Application.DoEvents();
                ScreenSelfTest.Check("crosshair.dialogRequiresHotkey", !blocked && !dlg.IsDisposed);
                dlg.Close();
            }
        }

        private static void TestHotkeyAndToggle(string dir)
        {
            ScreenSelfTest.Section("准星热键开关");
            string path = Path.Combine(dir, "crosshair-service.json");
            using (var svc = new CrosshairService(path))
            {
                svc.Start();
                ScreenSelfTest.Check("crosshair.serviceStart", svc.IsStarted && svc.HotkeyWindowHandle != IntPtr.Zero);
                ScreenNative.PostMessage(svc.HotkeyWindowHandle, ScreenNative.WM_HOTKEY, (IntPtr)CrosshairService.HotkeyId, IntPtr.Zero);
                for (int i = 0; i < 30 && !svc.IsVisible; i++) { Application.DoEvents(); Thread.Sleep(10); }
                ScreenSelfTest.Check("crosshair.hotkeyShow", svc.IsVisible);
                ScreenNative.PostMessage(svc.HotkeyWindowHandle, ScreenNative.WM_HOTKEY, (IntPtr)CrosshairService.HotkeyId, IntPtr.Zero);
                for (int i = 0; i < 30 && svc.IsVisible; i++) { Application.DoEvents(); Thread.Sleep(10); }
                ScreenSelfTest.Check("crosshair.hotkeyHide", !svc.IsVisible);
            }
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
    }
}

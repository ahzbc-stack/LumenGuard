// 准星服务：加载设置、注册开关热键并显示 / 隐藏屏幕准星
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class CrosshairService : IDisposable
    {
        internal const int HotkeyId = 0x2500;

        private sealed class HotkeyWindow : NativeWindow
        {
            private readonly CrosshairService owner;
            public HotkeyWindow(CrosshairService owner)
            {
                this.owner = owner;
                var cp = new CreateParams();
                cp.Caption = "LumenGuardCrosshairHotkey";
                CreateHandle(cp);
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == ScreenNative.WM_HOTKEY)
                {
                    owner.OnHotkey(m.WParam.ToInt32());
                    return;
                }
                base.WndProc(ref m);
            }
        }

        private readonly string filePath;
        private CrosshairSettings settings;
        private CrosshairOverlay overlay;
        private HotkeyWindow hotkeyWindow;
        private bool started, disposed, visible, hotkeyRegistered;

        public event EventHandler Changed;
        public string HotkeyError { get; private set; }

        public CrosshairService(string filePath)
        {
            this.filePath = filePath;
            settings = CrosshairStore.Load(filePath);
            settings.Normalize();
        }

        public bool IsStarted { get { return started; } }
        public bool IsVisible { get { return visible; } }
        public bool HotkeyRegistered { get { return hotkeyRegistered; } }
        public IntPtr HotkeyWindowHandle { get { return hotkeyWindow == null ? IntPtr.Zero : hotkeyWindow.Handle; } }

        public CrosshairSettings GetSettings()
        {
            CrosshairSettings copy = settings.Clone();
            copy.Normalize();
            return copy;
        }

        public bool Start()
        {
            if (disposed) return false;
            if (started) return true;
            started = true;
            try { overlay = new CrosshairOverlay(); }
            catch (Exception ex) { Logger.LogFailure("准星窗口创建失败", ex); }
            try { hotkeyWindow = new HotkeyWindow(this); }
            catch (Exception ex) { Logger.LogFailure("准星热键窗口创建失败", ex); }
            settings.Normalize();
            int error;
            if (TryRegister(settings, out error))
            {
                HotkeyError = null;
                Logger.Log("准星服务启动 热键=" + ScreenHotkeyText.Format(settings.HotkeyModifiers, settings.HotkeyKey));
            }
            else
            {
                HotkeyError = DescribeRegisterError(settings, error);
                Logger.Log("准星热键注册失败 " + HotkeyError);
            }
            return true;
        }

        /// <summary>保存新的准星设置并立即注册新热键。返回 null 表示成功，否则返回错误文本且不修改旧设置。</summary>
        public string ApplySettings(CrosshairSettings next)
        {
            if (disposed) return "准星服务已停止";
            if (next == null) return "准星设置无效";
            CrosshairSettings candidate = next.Clone();
            candidate.Normalize();
            CrosshairSettings old = settings.Clone();
            if (started)
            {
                UnregisterHotkey();
                int error;
                if (!TryRegister(candidate, out error))
                {
                    string message = DescribeRegisterError(candidate, error);
                    HotkeyError = message;
                    TryRegister(old, out error);
                    return message;
                }
                HotkeyError = null;
            }
            settings = candidate;
            CrosshairStore.Save(filePath, settings);
            if (visible && overlay != null)
            {
                try { overlay.UpdateCrosshair(settings); } catch (Exception ex) { Logger.LogFailure("准星刷新失败", ex); }
            }
            RaiseChanged();
            return null;
        }

        public void ShowCrosshair()
        {
            if (disposed || overlay == null) return;
            try { overlay.UpdateCrosshair(settings); visible = true; RaiseChanged(); }
            catch (Exception ex) { Logger.LogFailure("准星显示失败", ex); }
        }

        public void HideCrosshair()
        {
            if (overlay != null) { try { overlay.HideCrosshair(); } catch { } }
            if (visible) { visible = false; RaiseChanged(); }
        }

        public bool ToggleForTest() { Toggle(); return visible; }

        private void Toggle()
        {
            if (visible) HideCrosshair(); else ShowCrosshair();
        }

        private void OnHotkey(int id)
        {
            if (disposed || id != HotkeyId) return;
            Toggle();
        }

        private bool TryRegister(CrosshairSettings target, out int error)
        {
            error = 0;
            hotkeyRegistered = false;
            if (target == null || target.HotkeyKey == 0 || hotkeyWindow == null || hotkeyWindow.Handle == IntPtr.Zero) return false;
            uint mods = target.HotkeyModifiers & ScreenHotkeyMasks.Mask;
            if (!ScreenNative.RegisterHotKey(hotkeyWindow.Handle, HotkeyId, mods | ScreenNative.MOD_NOREPEAT, target.HotkeyKey))
            {
                error = Marshal.GetLastWin32Error();
                return false;
            }
            hotkeyRegistered = true;
            return true;
        }

        private void UnregisterHotkey()
        {
            if (hotkeyRegistered && hotkeyWindow != null && hotkeyWindow.Handle != IntPtr.Zero)
                ScreenNative.UnregisterHotKey(hotkeyWindow.Handle, HotkeyId);
            hotkeyRegistered = false;
        }

        private static string DescribeRegisterError(CrosshairSettings target, int error)
        {
            if (target == null || target.HotkeyKey == 0) return "请设置准星开关热键。";
            string key = ScreenHotkeyText.Format(target.HotkeyModifiers, target.HotkeyKey);
            if (error == 1409) return "热键 " + key + " 已被其他程序或显示预设占用，请换一个组合。";
            if (error == 0) return "准星热键窗口不可用，无法注册热键 " + key + "。";
            return "无法注册准星热键 " + key + "（错误 " + error + "），请换一个组合。";
        }

        private void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h == null) return;
            try { h(this, EventArgs.Empty); } catch (Exception ex) { Logger.LogFailure("准星界面刷新失败", ex); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            UnregisterHotkey();
            try { if (hotkeyWindow != null) hotkeyWindow.DestroyHandle(); } catch { }
            hotkeyWindow = null;
            if (overlay != null)
            {
                try { overlay.HideCrosshair(); overlay.Dispose(); } catch { }
                overlay = null;
            }
            visible = false;
            Logger.Log("准星服务已停止");
        }
    }

    internal sealed class CrosshairOverlay : Form
    {
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        private Bitmap surface;

        public CrosshairOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Name = "LumenGuardCrosshair";
            DoubleBuffered = true;
            IntPtr h = Handle;
            GC.KeepAlive(h);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        internal void UpdateCrosshair(CrosshairSettings settings)
        {
            Bitmap next = CrosshairRenderer.Render(settings);
            Rectangle bounds = CrosshairGeometry.CurrentBounds(settings);
            Bitmap old = surface; surface = next; if (old != null) { try { old.Dispose(); } catch { } }
            Bounds = bounds;
            if (!Visible) Show();
            PushLayered(bounds);
        }

        internal void HideCrosshair()
        {
            if (Visible) Hide();
        }

        private void PushLayered(Rectangle bounds)
        {
            if (surface == null || !IsHandleCreated) return;
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, oldBmp = IntPtr.Zero;
            try
            {
                hBmp = surface.GetHbitmap(Color.FromArgb(0));
                oldBmp = SelectObject(memDc, hBmp);
                var dst = new POINT(); dst.X = bounds.Left; dst.Y = bounds.Top;
                var size = new SIZE(); size.cx = bounds.Width; size.cy = bounds.Height;
                var src = new POINT(); src.X = 0; src.Y = 0;
                var blend = new BLENDFUNCTION();
                blend.BlendOp = AC_SRC_OVER; blend.BlendFlags = 0; blend.SourceConstantAlpha = 255; blend.AlphaFormat = AC_SRC_ALPHA;
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (oldBmp != IntPtr.Zero) { try { SelectObject(memDc, oldBmp); } catch { } }
                if (hBmp != IntPtr.Zero) { try { DeleteObject(hBmp); } catch { } }
                if (memDc != IntPtr.Zero) { try { DeleteDC(memDc); } catch { } }
                if (screenDc != IntPtr.Zero) { try { ReleaseDC(IntPtr.Zero, screenDc); } catch { } }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (surface != null) surface.Dispose(); surface = null; } catch { }
            }
            base.Dispose(disposing);
        }
    }
}

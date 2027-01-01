// 已添加软件的纯文字悬浮指标：透明无背景、无图标、置顶、鼠标穿透；只在前台窗口属于已添加软件时显示
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class MonitorOverlay : Form
    {
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        private const uint GA_ROOT = 2;
        private const int ULW_ALPHA = 2;

        private readonly MonitorService monitor;
        private readonly System.Windows.Forms.Timer timer;
        private readonly List<string> lineTexts = new List<string>();
        private string lastSignature = "";
        private int columns = 2, colWidth = 80, rowHeight = 18, padX = 4, padY = 3, gapX = 18, gapY = 2;
        private Font valueFont;
        private Bitmap surface;
        private bool pushed;
        private Rectangle pushedBounds;
        private string lastError = "";

        public MonitorOverlay(MonitorService monitor)
        {
            this.monitor = monitor;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            timer = new System.Windows.Forms.Timer(); timer.Interval = 250; timer.Tick += delegate { Tick(); };
            IntPtr h = Handle; GC.KeepAlive(h);
            timer.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020 | 0x00080000; // NOACTIVATE | TOOLWINDOW | TRANSPARENT | LAYERED
                return cp;
            }
        }

        // 绘制由 UpdateLayeredWindow 的 32 位透明位图完成，这里不画任何背景 / 图标 / 边框。
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        internal Bitmap SurfaceForTest { get { return surface; } }
        internal bool LastLayeredUpdateOk { get; private set; }
        internal Rectangle ActualWindowBounds
        {
            get { RECT r; if (!GetWindowRect(Handle, out r)) return Rectangle.Empty; return new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); }
        }

        private void Tick()
        {
            if (IsDisposed || monitor == null) return;
            try { RefreshFromForeground(); lastError = ""; }
            catch (Exception ex)
            {
                HideOverlay();
                if (ex.Message != lastError) { lastError = ex.Message; Logger.LogFailure("悬浮文字刷新失败", ex); }
            }
        }

        private void RefreshFromForeground()
        {
            MonitorHudOptions opt = monitor.GetHudOptions();
            if (!opt.Enabled) { HideOverlay(); return; }
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) { HideOverlay(); return; }
            RefreshForWindow(fg, opt);
        }

        internal void RefreshForWindowForTest(IntPtr window) { RefreshForWindow(window, monitor.GetHudOptions()); }

        private void RefreshForWindow(IntPtr window, MonitorHudOptions opt)
        {
            if (!opt.Enabled || window == IntPtr.Zero) { HideOverlay(); return; }
            uint pid; GetWindowThreadProcessId(window, out pid);
            MonitorFrameSnapshot snap = pid > 0 ? monitor.GetSnapshotForPid((int)pid) : null;
            if (snap == null || !snap.Running) { HideOverlay(); return; }
            IntPtr root = GetAncestor(window, GA_ROOT); if (root == IntPtr.Zero) root = window;
            if (!IsWindowVisible(root) || IsIconic(root)) { HideOverlay(); return; }
            RECT cr; if (!GetClientRect(root, out cr)) { HideOverlay(); return; }
            int cw = cr.Right - cr.Left, ch = cr.Bottom - cr.Top;
            if (cw <= 0 || ch <= 0) { HideOverlay(); return; }
            POINT origin = new POINT(); origin.X = 0; origin.Y = 0;
            if (!ClientToScreen(root, ref origin)) { HideOverlay(); return; }
            Rectangle client = new Rectangle(origin.X, origin.Y, cw, ch);
            List<MetricField> fields = monitor.GetFields();
            bool rebuilt = ApplyVisual(snap, fields, opt);
            Rectangle bounds = ComputeBounds(client, Size, opt);
            bool wasVisible = Visible;
            if (!wasVisible) Show();
            if (rebuilt || !pushed || pushedBounds != bounds)
            {
                PushLayered(bounds);
                pushed = LastLayeredUpdateOk; pushedBounds = bounds;
            }
        }

        internal static Rectangle ComputeBounds(Rectangle client, Size hudSize, MonitorHudOptions opt)
        {
            int x, y;
            switch (opt.Corner)
            {
                case 0: x = client.Left + opt.OffsetX; y = client.Top + opt.OffsetY; break;
                case 2: x = client.Left + opt.OffsetX; y = client.Bottom - opt.OffsetY - hudSize.Height; break;
                case 3: x = client.Right - opt.OffsetX - hudSize.Width; y = client.Bottom - opt.OffsetY - hudSize.Height; break;
                default: x = client.Right - opt.OffsetX - hudSize.Width; y = client.Top + opt.OffsetY; break;
            }
            int maxX = Math.Max(client.Left, client.Right - hudSize.Width);
            int maxY = Math.Max(client.Top, client.Bottom - hudSize.Height);
            x = Math.Max(client.Left, Math.Min(x, maxX));
            y = Math.Max(client.Top, Math.Min(y, maxY));
            return new Rectangle(x, y, hudSize.Width, hudSize.Height);
        }

        private bool ApplyVisual(MonitorFrameSnapshot snap, List<MetricField> fields, MonitorHudOptions opt)
        {
            if (fields == null || fields.Count == 0) fields = MonitorFieldCatalog.DefaultFields();
            int fi = opt.FontSize < 0 ? 0 : (opt.FontSize > 2 ? 2 : opt.FontSize);
            float vs = fi == 0 ? 8.4f : (fi == 1 ? 9.6f : 11.0f);
            valueFont = Theme.UI(vs, false);
            int cols = opt.Columns == 1 ? 1 : 2; if (fields.Count < cols) cols = fields.Count;
            lineTexts.Clear();
            for (int i = 0; i < fields.Count; i++) lineTexts.Add(MonitorFieldCatalog.RowText(fields[i], snap));
            columns = Math.Max(1, cols);
            int opacity = opt.OpacityPercent < 20 ? 20 : (opt.OpacityPercent > 100 ? 100 : opt.OpacityPercent);
            Color textColor = Color.FromArgb(MonitorSettings.NormalizeHudTextColor(opt.TextColor));
            string sig = string.Join("|", lineTexts.ToArray()) + "|" + columns + "|" + fi + "|" + opacity + "|" + textColor.ToArgb();
            if (sig == lastSignature && surface != null) return false;
            lastSignature = sig;
            int colW = 1, rowH = 18;
            using (var scratch = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(scratch))
            using (StringFormat fmt = StringFormat.GenericTypographic)
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int i = 0; i < lineTexts.Count; i++)
                {
                    SizeF sz = g.MeasureString(lineTexts[i], valueFont, 4096, fmt);
                    int w = (int)Math.Ceiling(sz.Width) + Theme.S(3);
                    if (w > colW) colW = w;
                }
                rowH = (int)Math.Ceiling(valueFont.GetHeight(g)) + Theme.S(1);
            }
            colWidth = colW; rowHeight = Math.Max(Theme.S(13), rowH);
            padX = Theme.S(4); padY = Theme.S(3); gapX = Theme.S(18); gapY = Theme.S(2);
            int rowCount = (lineTexts.Count + columns - 1) / columns;
            int width = Math.Max(Theme.S(40), columns * colWidth + (columns - 1) * gapX + padX * 2);
            int height = Math.Max(Theme.S(16), padY * 2 + rowCount * rowHeight + Math.Max(0, rowCount - 1) * gapY);

            var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (StringFormat fmt = StringFormat.GenericTypographic)
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                int alpha = opacity * 255 / 100;
                int shadowAlpha = alpha * 190 / 255;
                double luminance = textColor.R * 0.299 + textColor.G * 0.587 + textColor.B * 0.114;
                Color shadowColor = luminance < 110.0
                    ? Color.FromArgb(shadowAlpha, 255, 255, 255)
                    : Color.FromArgb(shadowAlpha, 0, 0, 0);
                using (var shadow = new SolidBrush(shadowColor))
                using (var ink = new SolidBrush(Color.FromArgb(alpha, textColor.R, textColor.G, textColor.B)))
                {
                    for (int i = 0; i < lineTexts.Count; i++)
                    {
                        int c = i % columns, r = i / columns;
                        float x = padX + c * (colWidth + gapX);
                        float y = padY + r * (rowHeight + gapY);
                        g.DrawString(lineTexts[i], valueFont, shadow, x + Theme.S(1), y + Theme.S(1), fmt);
                        g.DrawString(lineTexts[i], valueFont, ink, x, y, fmt);
                    }
                }
            }
            Bitmap old = surface; surface = bmp; if (old != null) { try { old.Dispose(); } catch { } }
            Size = new Size(width, height);
            return true;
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
                var blend = new BLENDFUNCTION(); blend.BlendOp = 0; blend.BlendFlags = 0; blend.SourceConstantAlpha = 255; blend.AlphaFormat = 1; // AC_SRC_OVER + AC_SRC_ALPHA
                LastLayeredUpdateOk = UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (oldBmp != IntPtr.Zero) { try { SelectObject(memDc, oldBmp); } catch { } }
                if (hBmp != IntPtr.Zero) { try { DeleteObject(hBmp); } catch { } }
                if (memDc != IntPtr.Zero) { try { DeleteDC(memDc); } catch { } }
                if (screenDc != IntPtr.Zero) { try { ReleaseDC(IntPtr.Zero, screenDc); } catch { } }
            }
        }

        private void HideOverlay()
        {
            if (Visible) Hide();
            pushed = false; lastSignature = "";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { timer.Stop(); timer.Dispose(); } catch { }
                try { if (surface != null) surface.Dispose(); surface = null; } catch { }
            }
            base.Dispose(disposing);
        }
    }
}

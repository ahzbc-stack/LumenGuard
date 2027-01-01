// 显示调节页面使用的自绘控件：滑块行、预设列表、热键录制框
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class ScreenSliderRow : FxControl
    {
        private int value;
        private bool dragging;
        public ScreenField Field;
        public int Minimum, Maximum, DefaultValue;
        public string Caption = "";
        public Color Tint = Color.White;
        public Color CaptionColor = Color.White;
        public Func<int, string> Formatter;
        public event EventHandler ValueChanged;

        public ScreenSliderRow()
        {
            TabStop = true;
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
        }

        public int Value
        {
            get { return value; }
            set { SetValue(value, true); }
        }

        private static int Clamp(int v, int min, int max) { return v < min ? min : (v > max ? max : v); }

        private string Format(int v)
        {
            return Formatter != null ? Formatter(v) : v.ToString();
        }

        public void SetValueSilently(int v)
        {
            value = Clamp(v, Minimum, Maximum);
            Invalidate();
        }

        private void SetValue(int v, bool notify)
        {
            v = Clamp(v, Minimum, Maximum);
            if (v == value) return;
            value = v;
            Invalidate();
            if (notify)
            {
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        private void TrackMetrics(out int left, out int right, out int h)
        {
            left = Theme.S(96);
            right = Width - Theme.S(68);
            h = Math.Max(Theme.S(4), 4);
            if (right <= left + h) right = left + h + 1;
        }

        private void UpdateFromX(int x)
        {
            int left, right, h;
            TrackMetrics(out left, out right, out h);
            double t = (double)(x - left) / Math.Max(1, right - left);
            if (t < 0) t = 0; else if (t > 1) t = 1;
            int v = (int)Math.Round(Minimum + t * (Maximum - Minimum));
            SetValue(v, true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            Capture = true;
            Focus();
            UpdateFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) UpdateFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && dragging)
            {
                dragging = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && dragging) { dragging = false; Invalidate(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left) SetValue(DefaultValue, true);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End
                || key == Keys.PageUp || key == Keys.PageDown) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int next = value;
            if (e.KeyCode == Keys.Left) next = value - 1;
            else if (e.KeyCode == Keys.Right) next = value + 1;
            else if (e.KeyCode == Keys.PageDown) next = value - 10;
            else if (e.KeyCode == Keys.PageUp) next = value + 10;
            else if (e.KeyCode == Keys.Home) next = Minimum;
            else if (e.KeyCode == Keys.End) next = Maximum;
            else return;
            SetValue(next, true);
            e.Handled = true;
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            FillBg(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int cy = Height / 2;
            TextRenderer.DrawText(g, Caption, Theme.UI(9f, false),
                new Rectangle(0, 0, Theme.S(88), Height), Enabled ? CaptionColor : Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            int left, right, h;
            TrackMetrics(out left, out right, out h);
            var track = new Rectangle(left, cy - h / 2, Math.Max(h, right - left), h);
            using (var trackPath = Theme.Rounded(track, h / 2))
            {
                using (var off = new SolidBrush(Theme.TrackOff)) g.FillPath(off, trackPath);
                if (hover.Value > 0.01f || (Focused && !dragging))
                    using (var edge = new Pen(Col.Alpha(Theme.StrokeHi, (int)(120 * Math.Max(hover.Value, 0.5f)))))
                        g.DrawPath(edge, trackPath);
            }

            double t = (double)(value - Minimum) / Math.Max(1, Maximum - Minimum);
            int thumbX = left + (int)Math.Round((right - left) * t);
            int thumbR = Theme.S(7);
            int fillW = thumbX - left;
            if (fillW > 0)
            {
                if (fillW < h) fillW = h;
                var fillRect = new Rectangle(left, track.Y, fillW, h);
                using (var fillPath = Theme.Rounded(fillRect, h / 2))
                using (var brush = new LinearGradientBrush(
                    new Rectangle(left, Math.Max(0, track.Y - 1), Math.Max(2, Math.Min(fillW, right - left)), h + 2),
                    Col.Alpha(Enabled ? Tint : Theme.Faint, 150), Enabled ? Tint : Theme.Faint, LinearGradientMode.Horizontal))
                    g.FillPath(brush, fillPath);
            }

            if (Enabled && (dragging || hover.Value > 0.3f || Focused))
                using (var glow = new SolidBrush(Col.Alpha(Tint, dragging ? 48 : 26)))
                    g.FillEllipse(glow, thumbX - thumbR - Theme.S(5), cy - thumbR - Theme.S(5),
                        (thumbR + Theme.S(5)) * 2, (thumbR + Theme.S(5)) * 2);
            using (var shadow = new SolidBrush(Color.FromArgb(75, 0, 0, 0)))
                g.FillEllipse(shadow, thumbX - thumbR, cy - thumbR + Theme.S(1), thumbR * 2, thumbR * 2);
            using (var knob = new SolidBrush(Enabled ? Color.White : Color.FromArgb(150, 154, 162)))
                g.FillEllipse(knob, thumbX - thumbR, cy - thumbR, thumbR * 2, thumbR * 2);
            using (var ring = new Pen(Enabled ? Tint : Theme.Faint, Math.Max(2f, Theme.S(2))))
                g.DrawEllipse(ring, thumbX - thumbR, cy - thumbR, thumbR * 2, thumbR * 2);

            string text = Format(value);
            Color valueColor = Enabled ? Tint : Theme.Faint;
            TextRenderer.DrawText(g, text, Theme.UI(9.25f, true),
                new Rectangle(Width - Theme.S(64), 0, Theme.S(64), Height), valueColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            if (!Enabled)
                using (var veil = new SolidBrush(Col.Alpha(Theme.Card, 100))) g.FillRectangle(veil, ClientRectangle);
        }
    }

    internal sealed class ScreenPresetList : Control
    {
        private List<ScreenPreset> presets = new List<ScreenPreset>();
        private int hoverIndex = -1;
        private int scroll;
        public Action<int> ApplyRequested;
        public Action<int, Point> MenuRequested;

        public ScreenPresetList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Default;
            TabStop = false;
        }

        internal int PresetCount { get { return presets.Count; } }

        public void SetPresets(List<ScreenPreset> list)
        {
            presets = list ?? new List<ScreenPreset>();
            ClampScroll();
            if (presets.Count == 0) hoverIndex = -1;
            Invalidate();
        }

        private int RowH { get { return Theme.S(36); } }
        private int Gap { get { return Theme.S(5); } }
        private int Pitch { get { return RowH + Gap; } }
        private int ContentH { get { return presets.Count <= 0 ? 0 : presets.Count * Pitch - Gap; } }
        private int MaxScroll { get { int m = ContentH - Height; return m > 0 ? m : 0; } }

        private void ClampScroll()
        {
            if (scroll < 0) scroll = 0;
            int max = MaxScroll;
            if (scroll > max) scroll = max;
        }

        private int RowAt(int y)
        {
            if (presets.Count == 0) return -1;
            int yy = y + scroll;
            if (yy < 0) return -1;
            int i = yy / Pitch;
            if (i < 0 || i >= presets.Count) return -1;
            return (yy % Pitch) < RowH ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = RowAt(e.Y);
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            if (i != hoverIndex) { hoverIndex = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Focus();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = RowAt(e.Y);
            if (i < 0) return;
            if (e.Button == MouseButtons.Left)
            {
                Action<int> a = ApplyRequested;
                if (a != null) a(i);
            }
            else if (e.Button == MouseButtons.Right)
            {
                Action<int, Point> m = MenuRequested;
                if (m != null) m(i, PointToScreen(e.Location));
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (presets.Count == 0) { base.OnMouseWheel(e); return; }
            int steps = SystemInformation.MouseWheelScrollLines;
            if (steps <= 0) steps = 3;
            scroll -= (e.Delta / 120) * Pitch * steps;
            ClampScroll();
            hoverIndex = RowAt(e.Y);
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ClampScroll(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (presets.Count == 0)
            {
                int w = Width;
                bool hasGlyph = true;
                try { Glyphs.Draw(g, "sun", new Rectangle(w / 2 - Theme.S(11), Theme.S(10), Theme.S(22), Theme.S(22)), Col.Alpha(Theme.Accent, 190)); }
                catch { hasGlyph = false; }
                if (!hasGlyph) { }
                TextRenderer.DrawText(g, "还没有预设", Theme.UI(9.25f, true),
                    new Rectangle(0, Theme.S(38), w, Theme.S(22)), Theme.Fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, "调好屏幕后点击「保存当前」", Theme.UI(8.25f, false),
                    new Rectangle(Theme.S(6), Theme.S(64), w - Theme.S(12), Theme.S(18)), Theme.Dim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, "可录制全局热键，一键切换参数", Theme.UI(8.25f, false),
                    new Rectangle(Theme.S(6), Theme.S(84), w - Theme.S(12), Theme.S(18)), Theme.Faint,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                return;
            }

            bool bar = MaxScroll > 0;
            int rowW = Width - (bar ? Theme.S(9) : 0);
            int y0 = -scroll;
            for (int i = 0; i < presets.Count; i++)
            {
                int y = y0 + i * Pitch;
                if (y + RowH < 0 || y > Height) continue;
                ScreenPreset p = presets[i];
                bool hov = i == hoverIndex;
                var row = new Rectangle(0, y, Math.Max(1, rowW - 1), RowH);
                using (GraphicsPath path = Theme.TechPath(row, Theme.S(7)))
                {
                    Color fill = hov ? Col.Lerp(Theme.Inset, Theme.Accent, 0.10f) : Theme.Inset;
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    using (var pen = new Pen(hov ? Col.Alpha(Theme.Accent, 120) : Theme.Stroke)) g.DrawPath(pen, path);
                }
                if (hov)
                    using (var marker = new SolidBrush(Theme.Accent))
                        g.FillRectangle(marker, row.Left + 1, row.Top + Theme.S(9), Math.Max(2, Theme.S(2)), RowH - Theme.S(18));

                int textX = Theme.S(13);
                int rightReserve = Theme.S(24);
                if (p.HasHotkey)
                {
                    string hk = p.HotkeyDisplay;
                    Font hf = Theme.Mono(7f);
                    Size hs = TextRenderer.MeasureText(g, hk, hf, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                    int bw = hs.Width + Theme.S(14);
                    int bh = Theme.S(18);
                    var pill = new Rectangle(row.Right - Theme.S(9) - bw, y + (RowH - bh) / 2, bw, bh);
                    using (GraphicsPath bp = Theme.TechPath(pill, Theme.S(4)))
                    {
                        using (var fb = new SolidBrush(Col.Alpha(Theme.Accent, 24))) g.FillPath(fb, bp);
                        using (var fp = new Pen(Col.Alpha(Theme.Accent, 88))) g.DrawPath(fp, bp);
                    }
                    TextRenderer.DrawText(g, hk, hf, pill, hov ? Theme.Fg : Theme.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    rightReserve = bw + Theme.S(20);
                }
                TextRenderer.DrawText(g, p.Name, Theme.UI(9f, hov),
                    new Rectangle(textX, y, Math.Max(1, row.Right - textX - rightReserve), RowH),
                    hov ? Theme.Fg : Theme.Fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                if (!p.HasHotkey)
                    TextRenderer.DrawText(g, "\u203A", Theme.UI(10f, false),
                        new Rectangle(row.Right - Theme.S(20), y, Theme.S(14), RowH), hov ? Theme.Accent : Theme.Faint,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            if (bar)
            {
                var track = new Rectangle(Width - Theme.S(4), Theme.S(2), Theme.S(3), Height - Theme.S(4));
                using (GraphicsPath tp = Theme.Rounded(track, Theme.S(2)))
                using (var tb = new SolidBrush(Theme.TrackOff)) g.FillPath(tb, tp);
                int thumbH = Math.Max(Theme.S(22), (int)((long)track.Height * Height / Math.Max(1, ContentH)));
                if (thumbH > track.Height) thumbH = track.Height;
                int range = Math.Max(0, track.Height - thumbH);
                int ty = track.Top + (int)((long)range * scroll / Math.Max(1, MaxScroll));
                var thumb = new Rectangle(track.X, ty, track.Width, thumbH);
                using (GraphicsPath sp = Theme.Rounded(thumb, Theme.S(2)))
                using (var sb = new SolidBrush(hoverIndex >= 0 ? Theme.StrokeHi : Theme.Stroke)) g.FillPath(sb, sp);
            }
        }
    }

    internal sealed class ScreenHotkeyBox : FxControl
    {
        private bool recording;
        private uint modifiers;
        private uint key;
        private string problem = "";
        public event EventHandler ValueChanged;

        public ScreenHotkeyBox()
        {
            TabStop = true;
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
            Font = Theme.UI(9.25f, false);
            SetStyle(ControlStyles.Selectable, true);
        }

        public bool IsRecording { get { return recording; } }
        public uint Modifiers { get { return modifiers; } }
        public uint Key { get { return key; } }
        public bool HasHotkey { get { return key != 0; } }
        public string DisplayText { get { return key != 0 ? ScreenHotkeyText.Format(modifiers, key) : ""; } }

        public void SetValue(uint mods, uint vk)
        {
            if (vk != 0 && !ScreenHotkeyText.IsValid(mods, vk)) return;
            modifiers = vk == 0 ? 0 : mods & ScreenHotkeyMasks.Mask;
            key = vk;
            recording = false;
            problem = "";
            Invalidate();
        }

        public void ClearHotkey()
        {
            bool had = key != 0;
            modifiers = 0; key = 0; recording = false; problem = "";
            Invalidate();
            if (had) RaiseChanged();
        }

        public void SetProblem(string text)
        {
            problem = text ?? "";
            Invalidate();
        }

        public void CancelRecording()
        {
            if (!recording) return;
            recording = false;
            problem = "";
            Invalidate();
        }

        public void StartRecording()
        {
            recording = true;
            problem = "";
            Focus();
            Invalidate();
        }

        private void RaiseChanged()
        {
            EventHandler h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            recording = true;
            problem = "";
            Invalidate();
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            recording = true;
            problem = "";
            Invalidate();
        }

        protected override void OnLeave(EventArgs e)
        {
            recording = false;
            problem = "";
            Invalidate();
            base.OnLeave(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys keyData)
        {
            if (recording) return true;
            return base.IsInputKey(keyData);
        }

        private static bool IsWinDown()
        {
            return (ScreenNative.GetAsyncKeyState(0x5B) & 0x8000) != 0
                || (ScreenNative.GetAsyncKeyState(0x5C) & 0x8000) != 0;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!recording) { base.OnKeyDown(e); return; }
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (ScreenHotkeyText.IsModifierKey(e.KeyCode)) return;
            uint mods = 0;
            if (e.Control) mods |= ScreenHotkeyMasks.Control;
            if (e.Alt) mods |= ScreenHotkeyMasks.Alt;
            if (e.Shift) mods |= ScreenHotkeyMasks.Shift;
            if (IsWinDown()) mods |= ScreenHotkeyMasks.Win;
            if (e.KeyCode == Keys.Escape && mods == 0)
            {
                recording = false; problem = ""; Invalidate(); return;
            }
            if (e.KeyCode == Keys.Back && mods == 0)
            {
                modifiers = 0; key = 0; recording = false; problem = ""; Invalidate(); RaiseChanged(); return;
            }
            uint vk = (uint)e.KeyValue;
            if (!ScreenHotkeyText.IsValid(mods, vk))
            {
                problem = "这个按键不能单独用作热键，请换一个按键";
                Invalidate();
                return;
            }
            modifiers = mods; key = vk; recording = false; problem = "";
            Invalidate();
            RaiseChanged();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            FillBg(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var body = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.TechPath(body, Theme.S(7)))
            {
                using (var fill = new SolidBrush(Theme.Inset)) g.FillPath(fill, path);
                Color border = recording ? Theme.Accent : (Focused ? Theme.StrokeHi : Theme.Stroke);
                using (var pen = new Pen(border, recording ? Math.Max(1.6f, Theme.S(1)) : 1f)) g.DrawPath(pen, path);
            }
            if (recording)
                using (var mark = new SolidBrush(Theme.Accent))
                    g.FillRectangle(mark, 1, Theme.S(9), Math.Max(2, Theme.S(2)), Height - Theme.S(18));

            string text;
            Color color;
            Font font = Font;
            if (recording)
            {
                text = "请按下想要的按键或组合键…（Esc 取消，Backspace 清除）";
                color = Theme.Accent;
            }
            else if (problem.Length > 0)
            {
                text = problem; color = Theme.Danger;
            }
            else if (key != 0)
            {
                text = DisplayText; color = Theme.Fg; font = Theme.UI(9.5f, true);
            }
            else
            {
                text = "点击此处后按下热键（可选）"; color = Theme.Faint;
            }
            TextRenderer.DrawText(g, text, font,
                new Rectangle(Theme.S(14), 0, Math.Max(1, Width - Theme.S(28)), Height), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }
}

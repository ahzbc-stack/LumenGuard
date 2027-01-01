// 性能监视页自绘控件：只显示已添加软件的列表、字段排序列表
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class MonitorListView : Control
    {
        private readonly List<MonitorEntry> entries = new List<MonitorEntry>();
        private readonly List<MonitorFrameSnapshot> snaps = new List<MonitorFrameSnapshot>();
        private List<MetricField> fields = new List<MetricField>();
        private string selectedId = null;
        private int selected = -1;
        private int hover = -1;
        private int scroll = 0;
        private string emptyTitle = "还没有添加软件";
        private string emptyDetail = "点击上方「添加软件」选择要监视的进程";
        public Action<int> SelectionChanged;

        public MonitorListView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card; Cursor = Cursors.Default; TabStop = false;
        }

        public int SelectedIndex { get { return selected; } }

        public MonitorEntry SelectedEntry
        {
            get { return selected >= 0 && selected < entries.Count ? entries[selected] : null; }
        }

        public MonitorFrameSnapshot SelectedSnapshot
        {
            get { return selected >= 0 && selected < snaps.Count ? snaps[selected] : null; }
        }

        public int VisibleCount { get { lock (entries) return entries.Count; } }

        public void SetData(List<MonitorEntry> allEntries, List<MonitorFrameSnapshot> allSnaps, IList<MetricField> visibleFields, bool showOnlyRunning)
        {
            lock (entries)
            {
                entries.Clear(); snaps.Clear();
                fields = new List<MetricField>();
                if (visibleFields != null) for (int i = 0; i < visibleFields.Count; i++) fields.Add(visibleFields[i]);
                if (allEntries != null)
                {
                    for (int i = 0; i < allEntries.Count; i++)
                    {
                        MonitorEntry e = allEntries[i];
                        MonitorFrameSnapshot s = (allSnaps != null && i < allSnaps.Count) ? allSnaps[i] : null;
                        if (showOnlyRunning && (s == null || !s.Running)) continue;
                        entries.Add(e); snaps.Add(s);
                    }
                }
                selected = -1;
                if (selectedId != null)
                {
                    for (int i = 0; i < entries.Count; i++)
                        if (string.Equals(entries[i].Id, selectedId, StringComparison.OrdinalIgnoreCase)) { selected = i; break; }
                }
                if (selected < 0 && entries.Count > 0) { selected = 0; selectedId = entries[0].Id; }
                if (selected < 0) selectedId = null;
                ClampScroll();
                Invalidate();
            }
        }

        public void SetSelectedById(string id)
        {
            lock (entries)
            {
                selectedId = id; selected = -1;
                for (int i = 0; i < entries.Count; i++)
                    if (string.Equals(entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) { selected = i; break; }
            }
            Invalidate();
        }

        private int RowH { get { return Theme.S(86); } }
        private int Gap { get { return Theme.S(6); } }
        private int Pitch { get { return RowH + Gap; } }
        private int ContentH { get { return entries.Count <= 0 ? 0 : entries.Count * Pitch - Gap; } }
        private int MaxScroll { get { int m = ContentH - Height; return m > 0 ? m : 0; } }

        private void ClampScroll()
        {
            if (scroll < 0) scroll = 0;
            int max = MaxScroll; if (scroll > max) scroll = max;
        }

        private int RowAt(int y)
        {
            lock (entries)
            {
                if (entries.Count == 0) return -1;
                int yy = y + scroll; if (yy < 0) return -1;
                int i = yy / Pitch; if (i < 0 || i >= entries.Count) return -1;
                return (yy % Pitch) < RowH ? i : -1;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = RowAt(e.Y);
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            if (i != hover) { hover = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e); if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int i = RowAt(e.Y); if (i < 0) return;
            lock (entries) { selected = i; selectedId = entries[i].Id; }
            Invalidate();
            Action<int> h = SelectionChanged; if (h != null) h(i);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (entries.Count == 0) { base.OnMouseWheel(e); return; }
            int steps = SystemInformation.MouseWheelScrollLines; if (steps <= 0) steps = 3;
            scroll -= (e.Delta / 120) * Pitch * steps;
            lock (entries) ClampScroll();
            hover = RowAt(e.Y); Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); lock (entries) ClampScroll(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            lock (entries)
            {
                if (entries.Count == 0)
                {
                    int cy = Math.Max(Theme.S(46), Height / 2 - Theme.S(34));
                    Glyphs.Draw(g, "pulse", new Rectangle(Width / 2 - Theme.S(15), cy - Theme.S(38), Theme.S(30), Theme.S(30)), Col.Alpha(Theme.Accent, 190));
                    TextRenderer.DrawText(g, emptyTitle, Theme.UI(10f, true),
                        new Rectangle(Theme.S(16), cy, Width - Theme.S(32), Theme.S(24)), Theme.Fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, emptyDetail, Theme.UI(8.4f, false),
                        new Rectangle(Theme.S(24), cy + Theme.S(28), Width - Theme.S(48), Theme.S(44)), Theme.Dim,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    return;
                }
                int rowW = Width - (MaxScroll > 0 ? Theme.S(9) : 0);
                int y0 = -scroll;
                for (int i = 0; i < entries.Count; i++)
                {
                    int y = y0 + i * Pitch;
                    if (y + RowH < 0 || y > Height) continue;
                    MonitorEntry entry = entries[i]; MonitorFrameSnapshot s = i < snaps.Count ? snaps[i] : null;
                    bool running = s != null && s.Running;
                    bool sel = i == selected, hov = i == hover;
                    var row = new Rectangle(0, y, Math.Max(1, rowW - 1), RowH);
                    using (GraphicsPath path = Theme.TechPath(row, Theme.S(8)))
                    {
                        Color fill = sel ? Col.Lerp(Theme.Inset, Theme.Accent, 0.15f)
                            : (hov ? Col.Lerp(Theme.Inset, Theme.Accent, 0.07f) : Theme.Inset);
                        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                        Color edge = sel ? Col.Alpha(Theme.Accent, 150) : (hov ? Col.Alpha(Theme.Accent, 80) : Theme.Stroke);
                        using (var pen = new Pen(edge)) g.DrawPath(pen, path);
                    }
                    if (sel)
                        using (var marker = new SolidBrush(Theme.Accent))
                            g.FillRectangle(marker, row.Left + 1, row.Top + Theme.S(12), Math.Max(2, Theme.S(2)), RowH - Theme.S(24));

                    int tx = Theme.S(16);
                    using (var dot = new SolidBrush(running ? Theme.Green : Theme.Faint)) g.FillEllipse(dot, tx, y + Theme.S(16), Theme.S(7), Theme.S(7));
                    TextRenderer.DrawText(g, entry.Name ?? "", Theme.UI(9.8f, true),
                        new Rectangle(tx + Theme.S(13), y + Theme.S(8), row.Width - tx - Theme.S(109), Theme.S(22)), Theme.Fg,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, entry.Path ?? "", Theme.UI(7.6f, false),
                        new Rectangle(tx + Theme.S(13), y + Theme.S(28), row.Width - tx - Theme.S(24), Theme.S(16)), Theme.Dim,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    string status = running ? (s.FpsAvailable ? "运行中" : "运行中 · 无帧率源") : "未运行";
                    TextRenderer.DrawText(g, status, Theme.UI(7.7f, true),
                        new Rectangle(row.Right - Theme.S(94), y + Theme.S(9), Theme.S(82), Theme.S(18)), running ? Theme.Green : Theme.Faint,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    string metrics = running ? MonitorFieldCatalog.BuildRowLine(fields, s) : "打开软件后显示所选指标";
                    TextRenderer.DrawText(g, metrics, Theme.UI(8.25f, false),
                        new Rectangle(tx, y + Theme.S(46), row.Width - tx - Theme.S(10), Theme.S(34)),
                        running ? (sel || hov ? Theme.Fg : Theme.Dim) : Theme.Faint,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                if (MaxScroll > 0)
                {
                    var track = new Rectangle(Width - Theme.S(4), Theme.S(3), Theme.S(3), Height - Theme.S(6));
                    using (GraphicsPath tp = Theme.Rounded(track, Theme.S(2))) using (var tb = new SolidBrush(Theme.TrackOff)) g.FillPath(tb, tp);
                    int thumbH = Math.Max(Theme.S(24), (int)((long)track.Height * Height / Math.Max(1, ContentH)));
                    if (thumbH > track.Height) thumbH = track.Height;
                    int range = Math.Max(0, track.Height - thumbH);
                    int ty = track.Top + (int)((long)range * scroll / Math.Max(1, MaxScroll));
                    var thumb = new Rectangle(track.X, ty, track.Width, thumbH);
                    using (GraphicsPath sp = Theme.Rounded(thumb, Theme.S(2))) using (var sb = new SolidBrush(Theme.StrokeHi)) g.FillPath(sb, sp);
                }
            }
        }

        public void SetEmptyText(string title, string detail)
        {
            emptyTitle = title ?? ""; emptyDetail = detail ?? ""; Invalidate();
        }
    }

    internal sealed class MonitorFieldChoice
    {
        public MetricField Field;
        public bool Visible;
    }

    internal sealed class MonitorOrderList : Control
    {
        private readonly List<MonitorFieldChoice> items = new List<MonitorFieldChoice>();
        private int selected = -1, hover = -1, scroll = 0;
        public Action Changed;

        public MonitorOrderList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card; TabStop = false;
        }

        public int ItemCount { get { return items.Count; } }
        public int SelectedIndex { get { return selected; } }

        public void SetFields(IList<MetricField> visibleFields)
        {
            items.Clear();
            var seen = new HashSet<int>();
            if (visibleFields != null)
            {
                for (int i = 0; i < visibleFields.Count; i++)
                {
                    if (!seen.Add((int)visibleFields[i])) continue;
                    var c = new MonitorFieldChoice(); c.Field = visibleFields[i]; c.Visible = true; items.Add(c);
                }
            }
            for (int i = 0; i < MonitorFieldCatalog.All.Length; i++)
            {
                MetricField f = MonitorFieldCatalog.All[i];
                if (!seen.Add((int)f)) continue;
                var c = new MonitorFieldChoice(); c.Field = f; c.Visible = false; items.Add(c);
            }
            selected = items.Count > 0 ? 0 : -1; scroll = 0;
            Invalidate(); Notify();
        }

        public List<MetricField> GetVisibleFields()
        {
            var list = new List<MetricField>();
            for (int i = 0; i < items.Count; i++) if (items[i].Visible) list.Add(items[i].Field);
            return list;
        }

        private void Notify() { Action a = Changed; if (a != null) a(); }
        private int RowH { get { return Theme.S(34); } }
        private int ContentH { get { return items.Count * RowH; } }
        private int MaxScroll { get { int m = ContentH - Height; return m > 0 ? m : 0; } }

        private int RowAt(int y)
        {
            int yy = y + scroll; if (yy < 0) return -1;
            int i = yy / RowH;
            return i >= 0 && i < items.Count ? i : -1;
        }

        public void MoveSelected(int delta)
        {
            if (selected < 0) return;
            int to = selected + delta;
            if (to < 0 || to >= items.Count) return;
            MonitorFieldChoice c = items[selected]; items.RemoveAt(selected); items.Insert(to, c);
            selected = to;
            int top = selected * RowH, bottom = top + RowH;
            if (top < scroll) scroll = top;
            if (bottom > scroll + Height) scroll = bottom - Height;
            if (scroll < 0) scroll = 0; if (scroll > MaxScroll) scroll = MaxScroll;
            Invalidate(); Notify();
        }

        private void ToggleAt(int i)
        {
            if (i < 0 || i >= items.Count) return;
            if (items[i].Visible)
            {
                int visibleCount = 0; for (int k = 0; k < items.Count; k++) if (items[k].Visible) visibleCount++;
                if (visibleCount <= 1) return;
            }
            items[i].Visible = !items[i].Visible;
            Invalidate(); Notify();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = RowAt(e.Y); Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            if (i != hover) { hover = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover != -1) { hover = -1; Invalidate(); } }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return;
            int i = RowAt(e.Y); if (i < 0) return;
            selected = i;
            if (e.X <= Theme.S(42)) ToggleAt(i);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (items.Count == 0) { base.OnMouseWheel(e); return; }
            scroll -= (e.Delta / 120) * RowH * 3;
            if (scroll < 0) scroll = 0; if (scroll > MaxScroll) scroll = MaxScroll;
            hover = RowAt(e.Y); Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int y0 = -scroll;
            for (int i = 0; i < items.Count; i++)
            {
                int y = y0 + i * RowH;
                if (y + RowH < 0 || y > Height) continue;
                MonitorFieldChoice c = items[i];
                bool sel = i == selected, hov = i == hover;
                if (sel || hov)
                    using (GraphicsPath p = Theme.TechPath(new Rectangle(0, y + 1, Width - 1, RowH - 2), Theme.S(6)))
                    using (var b = new SolidBrush(sel ? Col.Lerp(Theme.Inset, Theme.Accent, 0.14f) : Theme.Inset)) g.FillPath(b, p);
                int bs = Theme.S(15);
                var box = new Rectangle(Theme.S(12), y + (RowH - bs) / 2, bs, bs);
                using (GraphicsPath bp = Theme.Rounded(box, Theme.S(3)))
                {
                    if (c.Visible)
                    {
                        using (var fb = new SolidBrush(Theme.Accent)) g.FillPath(fb, bp);
                    }
                    else
                    {
                        using (var eb = new SolidBrush(Theme.Inset)) g.FillPath(eb, bp);
                        using (var ep = new Pen(Theme.StrokeHi)) g.DrawPath(ep, bp);
                    }
                }
                if (c.Visible)
                {
                    using (var pen = new Pen(Theme.OnAccent, Math.Max(1.8f, Theme.S(2))))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new[] {
                            new PointF(box.X + box.Width * 0.22f, box.Y + box.Height * 0.52f),
                            new PointF(box.X + box.Width * 0.43f, box.Y + box.Height * 0.72f),
                            new PointF(box.X + box.Width * 0.80f, box.Y + box.Height * 0.28f) });
                    }
                }
                TextRenderer.DrawText(g, MonitorFieldCatalog.Name(c.Field), Theme.UI(9f, sel),
                    new Rectangle(Theme.S(42), y, Width - Theme.S(118), RowH), c.Visible ? Theme.Fg : Theme.Faint,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, c.Visible ? "显示" : "隐藏", Theme.UI(7.6f, false),
                    new Rectangle(Width - Theme.S(66), y, Theme.S(54), RowH), c.Visible ? Theme.Accent : Theme.Faint,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (MaxScroll > 0)
            {
                var track = new Rectangle(Width - Theme.S(3), 0, Theme.S(3), Height);
                using (var tb = new SolidBrush(Theme.TrackOff)) g.FillRectangle(tb, track);
                int h = Math.Max(Theme.S(20), Height * Height / Math.Max(1, ContentH)); if (h > Height) h = Height;
                int yy = scroll * (Height - h) / Math.Max(1, MaxScroll);
                using (var sb = new SolidBrush(Theme.StrokeHi)) g.FillRectangle(sb, track.X, yy, track.Width, h);
            }
        }
    }
}

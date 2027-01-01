// 悬浮窗设置对话框：启用、四角位置、排列、字号、透明度与边距
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class MonitorHudDialog : Form
    {
        private readonly Toggle swEnable;
        private readonly TechSelect cornerSelect, colSelect, fontSelect;
        private readonly ScreenSliderRow opacityRow, offsetXRow, offsetYRow;
        private readonly PillButton btnSave;
        private readonly Action<bool, int, int, int, int, int, int> onSave;
        private const int DesignW = 500, DesignH = 466;

        public MonitorHudDialog(MonitorHudOptions current, Action<bool, int, int, int, int, int, int> save)
        {
            onSave = save; if (current == null) current = new MonitorHudOptions();
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.UI(9.5f, false); DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(Theme.S(DesignW), Theme.S(DesignH));
            KeyPreview = true;

            swEnable = new Toggle();
            swEnable.SetBounds(Theme.S(28), Theme.S(96), Theme.S(208), Theme.S(26));
            swEnable.Bg = Theme.Bg; swEnable.ForeColor = Theme.Fg; swEnable.Font = Theme.UI(10f, true);
            swEnable.Text = "开启悬浮显示"; swEnable.SetSilently(current.Enabled);
            Controls.Add(swEnable);

            cornerSelect = new TechSelect();
            cornerSelect.SetBounds(Theme.S(28), Theme.S(148), Theme.S(136), Theme.S(32));
            cornerSelect.SetItems(new[] { "左上角", "右上角", "左下角", "右下角" }); cornerSelect.Index = current.Corner;
            Controls.Add(cornerSelect);
            colSelect = new TechSelect();
            colSelect.SetBounds(Theme.S(180), Theme.S(148), Theme.S(136), Theme.S(32));
            colSelect.SetItems(new[] { "两列", "单列" }); colSelect.Index = current.Columns == 1 ? 1 : 0;
            Controls.Add(colSelect);
            fontSelect = new TechSelect();
            fontSelect.SetBounds(Theme.S(332), Theme.S(148), Theme.S(140), Theme.S(32));
            fontSelect.SetItems(new[] { "小", "中", "大" }); fontSelect.Index = current.FontSize < 0 || current.FontSize > 2 ? 1 : current.FontSize;
            Controls.Add(fontSelect);

            opacityRow = MakeSlider("文字透明度", 35, 100, 82, current.OpacityPercent, Theme.S(204));
            offsetXRow = MakeSlider("水平边距", 0, 200, 18, current.OffsetX, Theme.S(248));
            offsetYRow = MakeSlider("垂直边距", 0, 200, 18, current.OffsetY, Theme.S(292));

            var cancel = new PillButton("取消", BtnKind.Normal); cancel.Bg = Theme.Bg;
            cancel.SetBounds(Theme.S(260), Theme.S(406), Theme.S(94), Theme.S(34));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            btnSave = new PillButton("保存", BtnKind.Primary);
            btnSave.SetBounds(Theme.S(364), Theme.S(406), Theme.S(108), Theme.S(34));
            btnSave.Click += delegate { Save(); }; Controls.Add(btnSave);
        }

        private ScreenSliderRow MakeSlider(string caption, int min, int max, int def, int value, int y)
        {
            var row = new ScreenSliderRow();
            row.SetBounds(Theme.S(28), y, Theme.S(444), Theme.S(38));
            row.BackColor = Theme.Bg; row.Field = ScreenField.Brightness; row.Minimum = min; row.Maximum = max; row.DefaultValue = def;
            row.Caption = caption; row.CaptionColor = Theme.Fg; row.Tint = Theme.Accent;
            row.Formatter = delegate(int v) { return (caption == "水平边距" || caption == "垂直边距") ? v + " px" : v + "%"; };
            row.SetValueSilently(value);
            Controls.Add(row);
            return row;
        }

        private void Save()
        {
            int corner = cornerSelect.Index < 0 ? 1 : cornerSelect.Index;
            int cols = colSelect.Index == 1 ? 1 : 2;
            int font = fontSelect.Index < 0 ? 1 : fontSelect.Index;
            Action<bool, int, int, int, int, int, int> h = onSave;
            if (h != null) h(swEnable.Checked, corner, cols, font, opacityRow.Value, offsetXRow.Value, offsetYRow.Value);
            DialogResult = DialogResult.OK; Close();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { Native.RoundCorners(Handle); } catch { } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Fx.EnterForm(this); } catch { }
            BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) swEnable.Focus(); });
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { Save(); e.Handled = true; e.SuppressKeyPress = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            using (var bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, 0, 0, Width, Theme.S(4));
            using (var glow = new SolidBrush(Col.Alpha(Theme.Accent, 16))) g.FillRectangle(glow, 0, Theme.S(4), Width, Theme.S(62));
            TextRenderer.DrawText(g, "悬浮窗显示", Theme.UI(14.5f, true),
                new Rectangle(Theme.S(28), Theme.S(18), Theme.S(444), Theme.S(34)), Theme.Fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "在你添加的软件窗口内只显示指标文字，透明、无背景、无图标；鼠标穿透，不注入目标程序。", Theme.UI(8.3f, false),
                new Rectangle(Theme.S(28), Theme.S(52), Theme.S(444), Theme.S(22)), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "仅在已添加软件位于前台时显示", Theme.UI(8f, false),
                new Rectangle(Theme.S(238), Theme.S(98), Theme.S(234), Theme.S(22)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            DrawCaption(g, "位置", 28); DrawCaption(g, "排列", 180); DrawCaption(g, "字号", 332);
            TextRenderer.DrawText(g, "悬浮窗只跟随已添加软件的窗口，其它程序的窗口不会出现悬浮数据。独占全屏（Exclusive Fullscreen）游戏通常无法显示外部悬浮窗，请使用无边框窗口或窗口化模式。", Theme.UI(7.9f, false),
                new Rectangle(Theme.S(28), Theme.S(338), Theme.S(444), Theme.S(48)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            using (var line = new Pen(Theme.Stroke)) g.DrawLine(line, Theme.S(28), Theme.S(394), Width - Theme.S(28), Theme.S(394));
            using (var accent = new Pen(Theme.Accent, Math.Max(1f, Theme.S(1)))) g.DrawLine(accent, Theme.S(28), Theme.S(394), Theme.S(84), Theme.S(394));
        }

        private static void DrawCaption(Graphics g, string text, int x)
        {
            TextRenderer.DrawText(g, text, Theme.UI(8.2f, true),
                new Rectangle(Theme.S(x), Theme.S(127), Theme.S(130), Theme.S(17)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

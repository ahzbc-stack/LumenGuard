// 准星设置对话框：形状、颜色、大小、粗细、透明度、位置与开关热键
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class CrosshairDialog : Form
    {
        private readonly TechSelect styleSelect;
        private readonly PillButton btnColor, btnSave;
        private readonly ScreenSliderRow sizeRow, thicknessRow, opacityRow, offsetXRow, offsetYRow;
        private readonly ScreenHotkeyBox hotkeyBox;
        private readonly CrosshairPreview preview;
        private readonly Func<CrosshairSettings, string> apply;
        private Color selectedColor;
        private const int DesignW = 500, DesignH = 648;

        public CrosshairDialog(CrosshairSettings current, Func<CrosshairSettings, string> apply)
        {
            this.apply = apply;
            if (current == null) current = new CrosshairSettings();
            CrosshairSettings src = current.Clone(); src.Normalize();
            selectedColor = Color.FromArgb(src.CrosshairColor);
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.UI(9.5f, false); DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(Theme.S(DesignW), Theme.S(DesignH));
            KeyPreview = true;

            styleSelect = new TechSelect();
            styleSelect.SetBounds(Theme.S(28), Theme.S(106), Theme.S(136), Theme.S(32));
            styleSelect.SetItems(new[] { "十字", "圆点" });
            styleSelect.Index = src.Style == CrosshairSettings.StyleDot ? 1 : 0;
            Controls.Add(styleSelect);

            btnColor = new PillButton("选择颜色…", BtnKind.Normal);
            btnColor.Bg = Theme.Bg;
            btnColor.SetBounds(Theme.S(180), Theme.S(106), Theme.S(150), Theme.S(32));
            btnColor.Click += delegate { PickColor(); };
            Controls.Add(btnColor);

            preview = new CrosshairPreview();
            preview.SetBounds(Theme.S(28), Theme.S(162), Theme.S(444), Theme.S(102));
            Controls.Add(preview);

            sizeRow = MakeSlider("大小", 2, 200, 12, src.Size, Theme.S(278), "px");
            thicknessRow = MakeSlider("粗细", 1, 20, 2, src.Thickness, Theme.S(322), "px");
            opacityRow = MakeSlider("透明度", 10, 100, 85, src.OpacityPercent, Theme.S(366), "%");
            offsetXRow = MakeSlider("水平位置", -CrosshairSettings.MaxOffset, CrosshairSettings.MaxOffset, 0, src.OffsetX, Theme.S(410), "px");
            offsetYRow = MakeSlider("垂直位置", -CrosshairSettings.MaxOffset, CrosshairSettings.MaxOffset, 0, src.OffsetY, Theme.S(454), "px");

            hotkeyBox = new ScreenHotkeyBox();
            hotkeyBox.SetBounds(Theme.S(28), Theme.S(520), Theme.S(444), Theme.S(32));
            hotkeyBox.SetValue(src.HotkeyModifiers, src.HotkeyKey);
            Controls.Add(hotkeyBox);

            var cancel = new PillButton("取消", BtnKind.Normal); cancel.Bg = Theme.Bg;
            cancel.SetBounds(Theme.S(260), Theme.S(598), Theme.S(94), Theme.S(34));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            btnSave = new PillButton("保存", BtnKind.Primary);
            btnSave.SetBounds(Theme.S(364), Theme.S(598), Theme.S(108), Theme.S(34));
            btnSave.Click += delegate { Save(); }; Controls.Add(btnSave);

            styleSelect.IndexChanged = delegate(int i) { RefreshPreview(); };
            sizeRow.ValueChanged += delegate { RefreshPreview(); };
            thicknessRow.ValueChanged += delegate { RefreshPreview(); };
            opacityRow.ValueChanged += delegate { RefreshPreview(); };
            offsetXRow.ValueChanged += delegate { RefreshPreview(); };
            offsetYRow.ValueChanged += delegate { RefreshPreview(); };
            RefreshPreview();
        }

        private ScreenSliderRow MakeSlider(string caption, int min, int max, int def, int value, int y, string unit)
        {
            var row = new ScreenSliderRow();
            row.SetBounds(Theme.S(28), y, Theme.S(444), Theme.S(38));
            row.BackColor = Theme.Bg; row.Field = ScreenField.Brightness; row.Minimum = min; row.Maximum = max; row.DefaultValue = def;
            row.Caption = caption; row.CaptionColor = Theme.Fg; row.Tint = Theme.Accent;
            row.Formatter = delegate(int v) { return v + " " + unit; };
            row.SetValueSilently(value);
            Controls.Add(row);
            return row;
        }

        private void PickColor()
        {
            using (var dialog = new ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.AnyColor = true;
                dialog.Color = selectedColor;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                selectedColor = dialog.Color;
                RefreshPreview();
            }
        }

        private CrosshairSettings BuildSettings(bool includeHotkey)
        {
            var next = new CrosshairSettings();
            next.Style = styleSelect.Index == 1 ? CrosshairSettings.StyleDot : CrosshairSettings.StyleCross;
            next.CrosshairColor = selectedColor.ToArgb();
            next.Size = sizeRow.Value; next.Thickness = thicknessRow.Value; next.OpacityPercent = opacityRow.Value;
            next.OffsetX = offsetXRow.Value; next.OffsetY = offsetYRow.Value;
            if (includeHotkey) { next.HotkeyModifiers = hotkeyBox.Modifiers; next.HotkeyKey = hotkeyBox.Key; }
            next.Normalize();
            return next;
        }

        private void RefreshPreview()
        {
            if (preview != null) preview.SetSettings(BuildSettings(false));
        }

        private void Save()
        {
            if (!hotkeyBox.HasHotkey)
            {
                hotkeyBox.SetProblem("请先设置显示 / 隐藏热键");
                hotkeyBox.Focus();
                return;
            }
            CrosshairSettings next = BuildSettings(true);
            string error = apply != null ? apply(next) : null;
            if (!string.IsNullOrEmpty(error))
            {
                PaviseDialog.Warn(this, "准星设置", error);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { Native.RoundCorners(Handle); } catch { } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Fx.EnterForm(this); } catch { }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                if (hotkeyBox.IsRecording) { hotkeyBox.CancelRecording(); e.Handled = true; e.SuppressKeyPress = true; return; }
                DialogResult = DialogResult.Cancel; Close(); e.Handled = true; e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter && !hotkeyBox.IsRecording && !btnColor.Focused)
            {
                e.Handled = true; e.SuppressKeyPress = true;
                Save();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            using (var bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, 0, 0, Width, Theme.S(4));
            using (var glow = new SolidBrush(Col.Alpha(Theme.Accent, 16))) g.FillRectangle(glow, 0, Theme.S(4), Width, Theme.S(62));
            TextRenderer.DrawText(g, "准星设置", Theme.UI(14.5f, true),
                new Rectangle(Theme.S(28), Theme.S(18), Theme.S(444), Theme.S(34)), Theme.Fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "全屏准星叠加层，鼠标穿透、不抢焦点；热键按一下显示，再按一下隐藏。", Theme.UI(8.3f, false),
                new Rectangle(Theme.S(28), Theme.S(52), Theme.S(444), Theme.S(22)), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            DrawCaption(g, "形状", 28, 88);
            DrawCaption(g, "颜色", 180, 88);
            DrawCaption(g, "实时预览", 28, 140);
            DrawCaption(g, "显示 / 隐藏热键", 28, 496);
            TextRenderer.DrawText(g, "位置是相对主显示器中心的偏移，准星会限制在当前桌面范围内；粗细只对十字生效。", Theme.UI(7.9f, false),
                new Rectangle(Theme.S(28), Theme.S(558), Theme.S(444), Theme.S(30)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            using (var line = new Pen(Theme.Stroke)) g.DrawLine(line, Theme.S(28), Theme.S(586), Width - Theme.S(28), Theme.S(586));
            using (var accent = new Pen(Theme.Accent, Math.Max(1f, Theme.S(1)))) g.DrawLine(accent, Theme.S(28), Theme.S(586), Theme.S(84), Theme.S(586));
        }

        private static void DrawCaption(Graphics g, string text, int x, int y)
        {
            TextRenderer.DrawText(g, text, Theme.UI(8.2f, true),
                new Rectangle(Theme.S(x), Theme.S(y), Theme.S(180), Theme.S(17)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private sealed class CrosshairPreview : Control
        {
            private CrosshairSettings settings = new CrosshairSettings();

            public CrosshairPreview()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Theme.Bg;
            }

            public void SetSettings(CrosshairSettings value)
            {
                settings = value == null ? new CrosshairSettings() : value.Clone();
                settings.Normalize();
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var frame = new Rectangle(0, 0, Width - 1, Height - 1);
                using (GraphicsPath path = Theme.TechPath(frame, Theme.S(8)))
                {
                    using (var fill = new LinearGradientBrush(frame,
                        Color.FromArgb(24, 27, 35), Color.FromArgb(96, 102, 116), LinearGradientMode.Horizontal))
                        g.FillPath(fill, path);
                    using (var border = new Pen(Theme.Stroke)) g.DrawPath(border, path);
                }
                using (Bitmap bmp = CrosshairRenderer.Render(settings))
                {
                    int maxSide = Math.Max(4, Math.Min(Width, Height) - Theme.S(20));
                    float scale = Math.Min(1f, maxSide / (float)Math.Max(bmp.Width, bmp.Height));
                    int w = Math.Max(1, (int)Math.Round(bmp.Width * scale));
                    int h = Math.Max(1, (int)Math.Round(bmp.Height * scale));
                    var target = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
                    g.InterpolationMode = scale < 0.999f ? InterpolationMode.NearestNeighbor : InterpolationMode.Default;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(bmp, target);
                    g.PixelOffsetMode = PixelOffsetMode.Default;
                }
            }
        }
    }
}

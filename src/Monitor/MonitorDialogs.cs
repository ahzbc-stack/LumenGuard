// 性能监视字段选择对话框：勾选可见字段并调整顺序
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class MonitorFieldPickerDialog : Form
    {
        private readonly MonitorOrderList list;
        private readonly PillButton btnSave, btnReset;
        private readonly Action<List<MetricField>> onSave;
        private const int DesignW = 480, DesignH = 450;

        public MonitorFieldPickerDialog(IList<MetricField> current, Action<List<MetricField>> save)
        {
            onSave = save;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.UI(9.5f, false);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(Theme.S(DesignW), Theme.S(DesignH));
            KeyPreview = true;

            var wrap = new RoundPanel();
            wrap.SetBounds(Theme.S(28), Theme.S(100), Theme.S(424), Theme.S(272));
            wrap.BackColor = Theme.Card; wrap.Fill = Theme.Inset; wrap.Border = Theme.Stroke; wrap.Radius = Theme.S(10);
            wrap.Padding = new Padding(Theme.S(4));
            Controls.Add(wrap);

            list = new MonitorOrderList();
            list.Dock = DockStyle.Fill; list.BackColor = Theme.Inset;
            list.Changed = delegate { Invalidate(new Rectangle(Theme.S(28), Theme.S(72), Theme.S(424), Theme.S(24))); };
            wrap.Controls.Add(list);
            list.SetFields(current);

            var btnUp = new PillButton("上移", BtnKind.Normal); btnUp.Bg = Theme.Card;
            btnUp.SetBounds(Theme.S(28), Theme.S(388), Theme.S(68), Theme.S(34));
            btnUp.Click += delegate { list.MoveSelected(-1); list.Focus(); }; Controls.Add(btnUp);
            var btnDown = new PillButton("下移", BtnKind.Normal); btnDown.Bg = Theme.Card;
            btnDown.SetBounds(Theme.S(102), Theme.S(388), Theme.S(68), Theme.S(34));
            btnDown.Click += delegate { list.MoveSelected(1); list.Focus(); }; Controls.Add(btnDown);
            btnReset = new PillButton("恢复默认", BtnKind.Normal); btnReset.Bg = Theme.Card;
            btnReset.SetBounds(Theme.S(176), Theme.S(388), Theme.S(88), Theme.S(34));
            btnReset.Click += delegate { list.SetFields(MonitorFieldCatalog.DefaultFields()); list.Focus(); Invalidate(); }; Controls.Add(btnReset);
            var btnCancel = new PillButton("取消", BtnKind.Normal); btnCancel.Bg = Theme.Card;
            btnCancel.SetBounds(Theme.S(272), Theme.S(388), Theme.S(80), Theme.S(34));
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; Controls.Add(btnCancel);
            btnSave = new PillButton("保存", BtnKind.Primary);
            btnSave.SetBounds(Theme.S(360), Theme.S(388), Theme.S(92), Theme.S(34));
            btnSave.Click += delegate { Save(); }; Controls.Add(btnSave);
            btnUp.BringToFront(); btnDown.BringToFront(); btnReset.BringToFront(); btnCancel.BringToFront(); btnSave.BringToFront();
        }

        private void Save()
        {
            List<MetricField> fields = list.GetVisibleFields();
            if (fields.Count == 0)
            {
                PaviseDialog.Warn(this, App.DisplayName, "至少保留一个显示字段。");
                return;
            }
            Action<List<MetricField>> h = onSave;
            if (h != null) h(fields);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { Native.RoundCorners(Handle); } catch { } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Fx.EnterForm(this); } catch { }
            BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) list.Focus(); });
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { Save(); e.Handled = true; e.SuppressKeyPress = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            using (var bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, 0, 0, Width, Theme.S(4));
            using (var glow = new SolidBrush(Col.Alpha(Theme.Accent, 16))) g.FillRectangle(glow, 0, Theme.S(4), Width, Theme.S(62));
            TextRenderer.DrawText(g, "显示字段", Theme.UI(14.5f, true),
                new Rectangle(Theme.S(28), Theme.S(16), Theme.S(424), Theme.S(34)), Theme.Fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "勾选要显示在游戏库与性能监视列表中的字段，并用上移 / 下移调整顺序。至少保留一个字段。", Theme.UI(8.3f, false),
                new Rectangle(Theme.S(28), Theme.S(50), Theme.S(424), Theme.S(20)), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            List<MetricField> visible = list.GetVisibleFields();
            TextRenderer.DrawText(g, "已选 " + visible.Count + " / " + MonitorFieldCatalog.All.Length + " 项 · 仅显示已添加软件的指标", Theme.UI(8f, false),
                new Rectangle(Theme.S(28), Theme.S(74), Theme.S(424), Theme.S(18)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}

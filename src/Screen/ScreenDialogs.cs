// 保存/编辑显示预设对话框：名称与可录制全局热键
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class ScreenPresetDialog : Form
    {
        private readonly string titleText;
        private readonly string summary;
        private readonly Func<uint, uint, string> validator;
        private readonly bool listenFirst;
        private readonly TextBox tbName;
        private readonly ScreenHotkeyBox recorder;
        private readonly Label lblMessage;
        private readonly PillButton btnSave, btnCancel;
        private readonly string note = "保存后在任何窗口按组合键即可切换；也可以不绑定热键。";
        private const int DesignW = 500, DesignH = 382;

        public string ResultName { get; private set; }
        public uint ResultModifiers { get; private set; }
        public uint ResultKey { get; private set; }

        public ScreenPresetDialog(string title, string defaultName, uint modifiers, uint virtualKey,
            string summary, Func<uint, uint, string> validator, bool listenFirst)
        {
            titleText = title ?? "保存预设";
            this.summary = summary ?? "";
            this.validator = validator;
            this.listenFirst = listenFirst;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.UI(9.5f, false);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            KeyPreview = true;
            ClientSize = new Size(Theme.S(DesignW), Theme.S(DesignH));

            tbName = new TextBox();
            tbName.SetBounds(Theme.S(28), Theme.S(118), Theme.S(444), Theme.S(32));
            tbName.BackColor = Theme.Inset; tbName.ForeColor = Theme.Fg;
            tbName.BorderStyle = BorderStyle.FixedSingle;
            tbName.Font = Theme.UI(10f, false);
            tbName.Text = defaultName ?? "";
            try { Native.Dark(tbName); } catch { }
            Controls.Add(tbName);

            recorder = new ScreenHotkeyBox();
            recorder.SetBounds(Theme.S(28), Theme.S(186), Theme.S(444), Theme.S(42));
            recorder.SetValue(modifiers, virtualKey);
            recorder.ValueChanged += OnHotkeyChanged;
            Controls.Add(recorder);

            lblMessage = new Label();
            lblMessage.SetBounds(Theme.S(28), Theme.S(236), Theme.S(444), Theme.S(38));
            lblMessage.BackColor = Theme.Bg; lblMessage.ForeColor = Theme.Faint;
            lblMessage.Font = Theme.UI(8.2f, false); lblMessage.AutoEllipsis = true;
            lblMessage.Text = note;
            Controls.Add(lblMessage);

            btnSave = new PillButton("保存", BtnKind.Primary);
            btnSave.SetBounds(Theme.S(364), Theme.S(328), Theme.S(108), Theme.S(34));
            btnSave.Click += delegate { TryAccept(); };
            Controls.Add(btnSave);

            btnCancel = new PillButton("取消", BtnKind.Normal);
            btnCancel.Bg = Theme.Card;
            btnCancel.SetBounds(Theme.S(260), Theme.S(328), Theme.S(94), Theme.S(34));
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            tbName.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true; e.SuppressKeyPress = true; TryAccept();
                }
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Native.RoundCorners(Handle); } catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Fx.EnterForm(this); } catch { }
            BeginInvoke((MethodInvoker)delegate
            {
                if (IsDisposed) return;
                if (listenFirst)
                {
                    Activate();
                    recorder.StartRecording();
                }
                else
                {
                    tbName.Focus();
                    tbName.SelectAll();
                }
            });
        }

        private void SetMessage(string text, bool error)
        {
            lblMessage.Text = string.IsNullOrEmpty(text) ? note : text;
            lblMessage.ForeColor = error ? Theme.Danger : Theme.Faint;
        }

        private void OnHotkeyChanged(object sender, EventArgs e)
        {
            string problem = null;
            if (recorder.HasHotkey && validator != null)
                problem = validator(recorder.Modifiers, recorder.Key);
            recorder.SetProblem(problem ?? "");
            if (problem != null) SetMessage(problem, true);
            else SetMessage(note, false);
        }

        private void TryAccept()
        {
            string name = tbName.Text == null ? "" : tbName.Text.Trim();
            if (name.Length == 0)
            {
                recorder.CancelRecording();
                SetMessage("请输入预设名称。", true);
                tbName.Focus();
                return;
            }
            if (name.Length > 40) name = name.Substring(0, 40);
            if (recorder.IsRecording) recorder.CancelRecording();
            string problem = null;
            if (recorder.HasHotkey && validator != null)
                problem = validator(recorder.Modifiers, recorder.Key);
            if (problem != null)
            {
                recorder.SetProblem(problem);
                SetMessage(problem, true);
                return;
            }
            ResultName = name;
            ResultModifiers = recorder.HasHotkey ? recorder.Modifiers : 0;
            ResultKey = recorder.HasHotkey ? recorder.Key : 0;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                if (recorder.IsRecording)
                {
                    recorder.CancelRecording();
                    SetMessage(note, false);
                    e.Handled = true; e.SuppressKeyPress = true;
                    return;
                }
                DialogResult = DialogResult.Cancel;
                Close();
                e.Handled = true; e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter && !recorder.IsRecording && !tbName.Focused)
            {
                e.Handled = true; e.SuppressKeyPress = true; TryAccept();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            using (var bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, 0, 0, Width, Theme.S(4));
            using (var glow = new SolidBrush(Col.Alpha(Theme.Accent, 16)))
                g.FillRectangle(glow, 0, Theme.S(4), Width, Theme.S(72));

            TextRenderer.DrawText(g, titleText, Theme.UI(14.5f, true),
                new Rectangle(Theme.S(28), Theme.S(18), Theme.S(444), Theme.S(34)), Theme.Fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, summary, Theme.UI(8.4f, false),
                new Rectangle(Theme.S(28), Theme.S(56), Theme.S(444), Theme.S(34)), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(g, "预设名称", Theme.UI(8.3f, true),
                new Rectangle(Theme.S(28), Theme.S(99), Theme.S(200), Theme.S(16)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "全局热键", Theme.UI(8.3f, true),
                new Rectangle(Theme.S(28), Theme.S(166), Theme.S(120), Theme.S(16)), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "可单独按键，也可搭配 Ctrl / Alt / Shift / Win", Theme.UI(8f, false),
                new Rectangle(Theme.S(130), Theme.S(166), Theme.S(342), Theme.S(16)), Theme.Faint,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            using (var line = new Pen(Theme.Stroke)) g.DrawLine(line, Theme.S(28), Theme.S(306), Width - Theme.S(28), Theme.S(306));
            using (var accent = new Pen(Theme.Accent, Math.Max(1f, Theme.S(1))))
                g.DrawLine(accent, Theme.S(28), Theme.S(306), Theme.S(84), Theme.S(306));
        }
    }
}

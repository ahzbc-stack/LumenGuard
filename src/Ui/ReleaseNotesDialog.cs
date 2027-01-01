// 文件用途 展示版本说明 优先读取 GitHub 缓存 离线回退内置说明

using System;
using System.Drawing;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class ReleaseNotesDialog : Form
    {
        private const int DlgW = 640, DlgH = 520;
        private readonly DBPanel scroll;
        private readonly int cardW, textW;
        private readonly Font bodyFont;
        private bool clockWasSuspended;

        public ReleaseNotesDialog()
        {
            Text = Lang.T("notes.title");
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(DlgW), Theme.S(DlgH));
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.UI(9.5f, false);

            var title = new Label();
            title.Text = Lang.T("notes.title");
            title.ForeColor = Theme.Fg; title.BackColor = Theme.Bg; title.Font = Theme.UI(14f, true);
            title.UseCompatibleTextRendering = false;
            title.SetBounds(Theme.S(22), Theme.S(18), Theme.S(DlgW - 100), Theme.S(30));
            title.MouseDown += DragMove;

            var lblClose = new Label();
            lblClose.Text = "✕";
            lblClose.ForeColor = Theme.Dim; lblClose.BackColor = Theme.Bg;
            lblClose.TextAlign = ContentAlignment.MiddleCenter;
            lblClose.Cursor = Cursors.Hand;
            lblClose.SetBounds(Theme.S(DlgW - 46), Theme.S(16), Theme.S(26), Theme.S(26));
            lblClose.Click += delegate { Close(); };

            var note = new Label();
            note.Text = Lang.F("notes.sub", App.VersionTag);
            note.ForeColor = Theme.Dim; note.BackColor = Theme.Bg; note.Font = Theme.UI(8.5f, false);
            note.UseCompatibleTextRendering = false;
            note.SetBounds(Theme.S(22), Theme.S(50), Theme.S(DlgW - 44), Theme.S(22));

            scroll = new DBPanel();
            scroll.SetBounds(Theme.S(22), Theme.S(80), Theme.S(DlgW - 44), Theme.S(DlgH - 146));
            scroll.BackColor = Theme.Bg;
            scroll.AutoScroll = true;
            Native.Dark(scroll);

            cardW = Theme.S(DlgW - 44 - 24);
            textW = cardW - Theme.S(60);
            bodyFont = Theme.UI(8.8f, false);

            var btnRepo = new PillButton(Lang.T("notes.online"), BtnKind.Normal);
            btnRepo.Bg = Theme.Bg;
            btnRepo.SetBounds(Theme.S(22), Theme.S(DlgH - 52), Theme.S(200), Theme.S(36));
            btnRepo.Enabled = UpdateConfig.Load().IsReady;
            btnRepo.Click += delegate { UpdateService.OpenReleasePage(); };

            var btnClose = new PillButton(Lang.T("notes.close"), BtnKind.Primary);
            btnClose.Bg = Theme.Bg;
            btnClose.SetBounds(Theme.S(DlgW - 162), Theme.S(DlgH - 52), Theme.S(140), Theme.S(36));
            btnClose.Click += delegate { Close(); };

            Controls.AddRange(new Control[] { title, lblClose, note, scroll, btnRepo, btnClose });
            MouseDown += DragMove;
            // 之前联网取到的 GitHub 版本说明覆盖内置说明，没有缓存时才用内置说明。
            LoadNotes(InitialNotes());
            ReleaseNotes.MarkSeen();
        }

        /// <summary>缓存优先；没有可用缓存时回退内置说明。</summary>
        internal static ReleaseNote[] InitialNotes(string cachePath)
        {
            ReleaseNote[] cached = ReleaseNotesCache.Load(cachePath);
            return cached != null && cached.Length > 0 ? cached : ReleaseNotes.All;
        }

        internal static ReleaseNote[] InitialNotes()
        {
            return InitialNotes(ReleaseNotesCache.CachePath);
        }

        private void LoadNotes(ReleaseNote[] notes)
        {
            if (notes == null || notes.Length == 0) notes = ReleaseNotes.All;
            scroll.SuspendLayout();
            while (scroll.Controls.Count > 0)
            {
                Control old = scroll.Controls[0];
                scroll.Controls.RemoveAt(0);
                old.Dispose();
            }
            int sy = 0;
            foreach (ReleaseNote rn in notes)
            {
                bool current = string.Equals(rn.Version, App.Version, StringComparison.OrdinalIgnoreCase);
                var heights = new int[rn.Count];
                int bodyH = 0;
                for (int i = 0; i < rn.Count; i++)
                {
                    heights[i] = MeasureItem(rn.Item(i), textW, bodyFont);
                    bodyH += heights[i] + Theme.S(9);
                }
                var card = new NoteCard(rn, current, textW, bodyFont, heights);
                card.SetBounds(Theme.S(2), sy, cardW, Theme.S(46) + bodyH + Theme.S(10));
                card.Fill = Theme.Card; card.Border = Theme.Stroke; card.AccentEdge = current;
                card.Radius = Theme.S(12);
                scroll.Controls.Add(card);
                sy += card.Height + Theme.S(14);
            }
            scroll.AutoScrollPosition = new Point(0, 0);
            scroll.ResumeLayout();
        }

        private void RefreshFromGitHub()
        {
            ReleaseNotesFeed.LoadAsync(delegate(ReleaseNotesResult result)
            {
                if (result == null) return;
                if (result.Notes == null || result.Notes.Length == 0)
                {
                    if (!string.IsNullOrEmpty(result.Error)) Logger.Log("版本说明 GitHub 刷新失败 " + result.Error);
                    return;
                }
                // 网络读取成功就整份覆盖本地缓存，以后离线也显示这份 GitHub 版本说明。
                try { ReleaseNotesCache.SaveReleases(result.Releases); }
                catch (Exception ex) { Logger.LogFailure("版本说明缓存写入失败", ex); }
                PostToUi(delegate
                {
                    if (IsDisposed) return;
                    LoadNotes(result.Notes);
                    Logger.Log("版本说明 已从 GitHub 加载 " + result.Notes.Length + " 个版本");
                });
            });
        }

        private void PostToUi(Action action)
        {
            if (action == null) return;
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired)
                {
                    BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) action(); });
                }
                else action();
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            clockWasSuspended = UiClock.Borrow();
            Fx.EnterForm(this);
            RefreshFromGitHub();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            UiClock.Return(clockWasSuspended);
            base.OnFormClosed(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void DragMove(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HT_CAPTION, IntPtr.Zero);
            }
        }

        private sealed class NoteCard : RoundPanel
        {
            private const TextFormatFlags LineFlags =
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            private const TextFormatFlags BodyFlags =
                TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

            private readonly string verText, dateText;
            private readonly string[] items;
            private readonly int[] heights;
            private readonly int textW;
            private readonly Font verFont, dateFont, bodyFont;
            private readonly Color verInk;

            public NoteCard(ReleaseNote rn, bool current, int textWidth, Font body, int[] itemHeights)
            {
                verText = rn.Tag + (current ? " " + Lang.T("notes.current") : "");
                dateText = rn.Date;
                items = new string[rn.Count];
                for (int i = 0; i < rn.Count; i++) items[i] = rn.Item(i);
                heights = itemHeights;
                textW = textWidth;
                bodyFont = body;
                verFont = Theme.UI(11f, true);
                dateFont = Theme.UI(8f, false);
                verInk = current ? Theme.Accent : Theme.Fg;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                TextRenderer.DrawText(g, verText, verFont,
                    new Rectangle(Theme.S(20), Theme.S(12), Width - Theme.S(140), Theme.S(24)),
                    verInk, LineFlags);
                TextRenderer.DrawText(g, dateText, dateFont,
                    new Rectangle(Width - Theme.S(118), Theme.S(14), Theme.S(98), Theme.S(20)),
                    Theme.Faint, LineFlags | TextFormatFlags.Right);

                int iy = Theme.S(44);
                for (int i = 0; i < items.Length; i++)
                {
                    TextRenderer.DrawText(g, items[i], bodyFont,
                        new Rectangle(Theme.S(38), iy, textW, heights[i]), Theme.Dim, BodyFlags);
                    iy += heights[i] + Theme.S(9);
                }
            }
        }

        private static int MeasureItem(string text, int widthPx, Font font)
        {
            if (string.IsNullOrEmpty(text)) return Theme.S(18);
            Size s = TextRenderer.MeasureText(text, font, new Size(widthPx, 0), TextFormatFlags.WordBreak);
            return Math.Max(Theme.S(18), s.Height + Theme.S(2));
        }
    }
}

// 文件用途 软件内检查 下载 校验并启动自动更新

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class UpdateDialog : Form
    {
        private const int DlgW = 640, DlgH = 500;
        private UpdateInfo info;
        private bool busy, installStarted, checking, closeEnabled = true, needsCheck;
        private Label lblCurrent, lblStatus, lblClose;
        private TextBox txtNotes;
        private UpdateProgress progress;
        private PillButton btnAction, btnLater;
        private bool clockWasSuspended;

        public UpdateDialog(UpdateInfo initial)
        {
            info = initial;
            needsCheck = initial == null;
            Text = Lang.T("upd.title");
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(DlgW), Theme.S(DlgH));
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.UI(9.5f, false);

            var title = new Label();
            title.Text = Lang.T("upd.title");
            title.ForeColor = Theme.Fg; title.BackColor = Theme.Bg; title.Font = Theme.UI(14f, true);
            title.UseCompatibleTextRendering = false;
            title.SetBounds(Theme.S(22), Theme.S(18), Theme.S(DlgW - 100), Theme.S(30));
            title.MouseDown += DragMove;

            lblClose = new Label();
            lblClose.Text = "✕";
            lblClose.ForeColor = Theme.Dim; lblClose.BackColor = Theme.Bg;
            lblClose.TextAlign = ContentAlignment.MiddleCenter;
            lblClose.Cursor = Cursors.Hand;
            lblClose.SetBounds(Theme.S(DlgW - 46), Theme.S(16), Theme.S(26), Theme.S(26));
            lblClose.Click += delegate { if (closeEnabled) Close(); };

            lblCurrent = new Label();
            lblCurrent.Text = Lang.F("upd.current", App.VersionTag);
            lblCurrent.ForeColor = Theme.Dim; lblCurrent.BackColor = Theme.Bg;
            lblCurrent.Font = Theme.UI(8.8f, false);
            lblCurrent.UseCompatibleTextRendering = false;
            lblCurrent.SetBounds(Theme.S(22), Theme.S(54), Theme.S(DlgW - 44), Theme.S(22));

            var lblNotes = new Label();
            lblNotes.Text = Lang.T("upd.notes");
            lblNotes.ForeColor = Theme.Fg; lblNotes.BackColor = Theme.Bg;
            lblNotes.Font = Theme.UI(9f, true);
            lblNotes.UseCompatibleTextRendering = false;
            lblNotes.SetBounds(Theme.S(22), Theme.S(86), Theme.S(DlgW - 44), Theme.S(20));

            var notesBg = new RoundPanel();
            notesBg.Fill = Theme.Inset; notesBg.Border = Theme.Stroke; notesBg.Radius = Theme.S(10);
            notesBg.SetBounds(Theme.S(22), Theme.S(110), Theme.S(DlgW - 44), Theme.S(234));

            txtNotes = new TextBox();
            txtNotes.Multiline = true; txtNotes.ReadOnly = true; txtNotes.BorderStyle = BorderStyle.None;
            txtNotes.BackColor = Theme.Inset; txtNotes.ForeColor = Theme.Dim;
            txtNotes.Font = Theme.UI(8.8f, false);
            txtNotes.ScrollBars = ScrollBars.Vertical; txtNotes.TabStop = false;
            txtNotes.SetBounds(Theme.S(12), Theme.S(10), Theme.S(DlgW - 44 - 24), Theme.S(234 - 20));
            Native.Dark(txtNotes);
            notesBg.Controls.Add(txtNotes);

            progress = new UpdateProgress();
            progress.SetBounds(Theme.S(22), Theme.S(354), Theme.S(DlgW - 44), Theme.S(8));
            progress.Visible = false;

            lblStatus = new Label();
            lblStatus.ForeColor = Theme.Dim; lblStatus.BackColor = Theme.Bg;
            lblStatus.Font = Theme.UI(8.8f, false);
            lblStatus.UseCompatibleTextRendering = false;
            lblStatus.AutoEllipsis = true;
            lblStatus.SetBounds(Theme.S(22), Theme.S(370), Theme.S(DlgW - 44), Theme.S(52));

            btnLater = new PillButton(Lang.T("upd.later"));
            btnLater.Bg = Theme.Bg;
            btnLater.SetBounds(Theme.S(22), Theme.S(DlgH - 56), Theme.S(110), Theme.S(36));
            btnLater.Click += delegate { if (!busy || checking) Close(); };

            btnAction = new PillButton(Lang.T("upd.install"), BtnKind.Primary);
            btnAction.Bg = Theme.Bg;
            btnAction.SetBounds(Theme.S(DlgW - 22 - 220), Theme.S(DlgH - 56), Theme.S(220), Theme.S(36));
            btnAction.Click += delegate { OnAction(); };

            Controls.AddRange(new Control[] { title, lblClose, lblCurrent, lblNotes, notesBg, progress, lblStatus, btnLater, btnAction });
            MouseDown += DragMove;

            if (!needsCheck) ApplyInfo(initial);
            else SetCheckingUi();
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
            if (needsCheck)
            {
                needsCheck = false;
                StartCheck();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            UiClock.Return(clockWasSuspended);
            base.OnFormClosed(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && !checking && !installStarted && e.CloseReason != CloseReason.ApplicationExitCall)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (!busy || checking) Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SetCheckingUi()
        {
            checking = true;
            installStarted = false;
            btnLater.Enabled = true;
            btnAction.Enabled = false;
            btnAction.Text = Lang.T("upd.checking");
            btnAction.Kind = BtnKind.Primary;
            btnAction.Invalidate();
            SetCloseEnabled(true);
            progress.Visible = false;
            progress.SetValue(0);
            txtNotes.Text = Lang.T("upd.checking");
            SetStatus(Lang.T("upd.checking"), Theme.Dim);
        }

        private void StartCheck()
        {
            if (busy) return;
            SetCheckingUi();
            busy = true;
            checking = true;
            UpdateService.CheckAsync(delegate(UpdateInfo result)
            {
                PostToUi(delegate
                {
                    busy = false;
                    ApplyInfo(result);
                });
            });
        }

        private void ApplyInfo(UpdateInfo result)
        {
            info = result;
            busy = false;
            checking = false;
            installStarted = false;
            btnLater.Enabled = true;
            btnAction.Enabled = true;
            SetCloseEnabled(true);
            progress.Visible = false;
            progress.SetValue(0);

            if (result == null)
            {
                result = new UpdateInfo();
                result.Ok = false;
                result.Error = "没有收到更新检查结果";
                info = result;
            }
            if (!result.Ok)
            {
                lblCurrent.Text = Lang.F("upd.current", App.VersionTag);
                txtNotes.Text = Lang.T("upd.no_notes");
                SetStatus(Lang.F("upd.failed", Clip(result.Error, 180)), Theme.Danger);
                btnAction.Text = Lang.T("upd.retry");
                btnAction.Kind = BtnKind.Primary;
                btnAction.Invalidate();
                btnLater.Text = Lang.T("upd.close");
                Logger.Log("检查更新失败 " + result.Error);
                return;
            }

            if (!result.Newer)
            {
                UpdateState.Remember(result);
                lblCurrent.Text = Lang.F("upd.current", App.VersionTag);
                txtNotes.Text = Lang.T("upd.no_notes");
                SetStatus(Lang.F("upd.latest", App.VersionTag), Theme.Green);
                btnAction.Text = Lang.T("upd.recheck");
                btnAction.Kind = BtnKind.Normal;
                btnAction.Invalidate();
                btnLater.Text = Lang.T("upd.close");
                Logger.Log("检查更新 已是最新版本 " + App.VersionTag);
                return;
            }

            UpdateState.Remember(result);
            lblCurrent.Text = Lang.F("upd.current", App.VersionTag);
            txtNotes.Text = PrepareNotes(result.Notes);
            btnLater.Text = Lang.T("upd.later");
            if (result.CanInstall)
            {
                SetStatus(Lang.F("upd.newver", result.Latest, App.VersionTag), Theme.Accent);
                btnAction.Text = Lang.T("upd.install");
                btnAction.Kind = BtnKind.Primary;
            }
            else
            {
                string reason = string.IsNullOrEmpty(result.Error) ? "无法自动安装" : result.Error;
                SetStatus(Lang.F("upd.newver", result.Latest, App.VersionTag) + " · " + Clip(reason, 120), Theme.Danger);
                btnAction.Text = Lang.T("upd.openpage");
                btnAction.Kind = BtnKind.Normal;
            }
            btnAction.Invalidate();
            Logger.Log("检查更新 发现新版本 " + result.Latest + " 当前 " + App.VersionTag);
        }

        private void OnAction()
        {
            if (busy) return;
            if (info == null || !info.Ok || !info.Newer)
            {
                StartCheck();
                return;
            }
            if (!info.CanInstall)
            {
                if (!UpdateService.OpenReleasePage())
                    FinishFailure("无法打开发布页，请检查 update-source.json 配置");
                return;
            }
            if (UpdateState.RequestExitApp == null)
            {
                FinishFailure("当前程序无法自动退出，已取消自动安装");
                return;
            }
            StartInstall();
        }

        private void StartInstall()
        {
            if (busy || info == null || !info.CanInstall) return;
            // 更新后新版本启动时可能暂时离线，先把 GitHub 上的新版本说明缓存下来。
            try { ReleaseNotesCache.MergeLatest(info); }
            catch (Exception ex) { Logger.LogFailure("更新前缓存版本说明失败", ex); }
            busy = true;
            checking = false;
            installStarted = false;
            btnAction.Enabled = false;
            btnLater.Enabled = false;
            SetCloseEnabled(false);
            progress.Visible = true;
            progress.SetValue(0);
            SetStatus(Lang.T("upd.downloading_unknown"), Theme.Fg);

            string zipPath = UpdateInstaller.DownloadZipPath(info.Latest);
            string stageDir = UpdateInstaller.StagingDir(info.Latest);
            UpdateService.DownloadAsync(info, zipPath,
                delegate(long read, long total)
                {
                    int percent = total > 0 ? (int)Math.Min(100L, read * 100L / total) : -1;
                    PostToUi(delegate
                    {
                        if (!busy || installStarted) return;
                        if (percent >= 0)
                        {
                            progress.SetValue(percent);
                            SetStatus(Lang.F("upd.downloading", percent), Theme.Fg);
                        }
                        else
                        {
                            progress.SetValue(0);
                            SetStatus(Lang.T("upd.downloading_unknown"), Theme.Fg);
                        }
                    });
                },
                delegate(bool ok, string error)
                {
                    if (!ok)
                    {
                        PostToUi(delegate { FinishFailure(error); });
                        return;
                    }
                    PostToUi(delegate
                    {
                        progress.Visible = true;
                        progress.SetValue(100);
                        SetStatus(Lang.T("upd.staging"), Theme.Fg);
                    });
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            string stageError;
                            bool staged = UpdatePackage.Stage(zipPath, info.Latest, stageDir, out stageError);
                            if (!staged)
                            {
                                PostToUi(delegate { FinishFailure(stageError); });
                                return;
                            }
                            string launchError;
                            bool launched = UpdateInstaller.StartInstall(info, zipPath, stageDir, out launchError);
                            if (!launched)
                            {
                                PostToUi(delegate { FinishFailure(launchError); });
                                return;
                            }
                            PostToUi(delegate
                            {
                                if (IsDisposed) return;
                                busy = true;
                                installStarted = true;
                                progress.Visible = true;
                                progress.SetValue(100);
                                SetStatus(Lang.T("upd.ready"), Theme.Green);
                                btnAction.Enabled = false;
                                btnLater.Enabled = false;
                                SetCloseEnabled(false);
                                Logger.Log("自动更新 更新器已启动 " + info.Latest + " 当前 " + App.VersionTag);
                                if (!UpdateState.RequestExit())
                                    FinishFailure("无法请求当前程序退出，更新器将自动取消");
                            });
                        }
                        catch (Exception ex)
                        {
                            PostToUi(delegate { FinishFailure("准备更新失败：" + ex.Message); });
                        }
                    });
                });
        }

        private void FinishFailure(string error)
        {
            busy = false;
            checking = false;
            installStarted = false;
            btnAction.Enabled = true;
            btnAction.Text = Lang.T("upd.retry");
            btnAction.Kind = BtnKind.Primary;
            btnAction.Invalidate();
            btnLater.Enabled = true;
            btnLater.Text = Lang.T("upd.close");
            SetCloseEnabled(true);
            progress.Visible = false;
            SetStatus(Lang.F("upd.failed", Clip(error, 200)), Theme.Danger);
            Logger.Log("自动更新失败 " + (error ?? ""));
        }

        private void SetStatus(string text, Color color)
        {
            lblStatus.Text = text ?? "";
            lblStatus.ForeColor = color;
        }

        private void SetCloseEnabled(bool enabled)
        {
            closeEnabled = enabled;
            lblClose.Enabled = enabled;
            lblClose.ForeColor = enabled ? Theme.Dim : Theme.Faint;
        }

        private static string Clip(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
        }

        private static string PrepareNotes(string notes)
        {
            if (string.IsNullOrEmpty(notes)) return Lang.T("upd.no_notes");
            string text = notes.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            if (text.Length == 0) return Lang.T("upd.no_notes");
            if (text.Length > 30000) text = text.Substring(0, 30000) + "\n…";
            return text.Replace("\n", "\r\n");
        }

        private void PostToUi(Action action)
        {
            if (action == null) return;
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (!IsDisposed) action();
                    });
                }
                else action();
            }
            catch { }
        }

        private void DragMove(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HT_CAPTION, IntPtr.Zero);
            }
        }

        private sealed class UpdateProgress : Control
        {
            private int value;

            public UpdateProgress()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Theme.Bg;
            }

            public void SetValue(int next)
            {
                if (next < 0) next = 0;
                if (next > 100) next = 100;
                if (next == value) return;
                value = next;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var frame = new Rectangle(0, 0, Width - 1, Height - 1);
                using (GraphicsPath path = Theme.TechPath(frame, Math.Max(1, Theme.S(2))))
                {
                    using (var fill = new SolidBrush(Theme.Inset)) g.FillPath(fill, path);
                    if (value > 0)
                    {
                        int fillWidth = Math.Max(1, (int)Math.Round(frame.Width * (value / 100.0)));
                        var part = new Rectangle(frame.X, frame.Y, fillWidth, frame.Height);
                        using (GraphicsPath partPath = Theme.TechPath(part, Math.Max(1, Theme.S(2))))
                        using (var brush = new LinearGradientBrush(part, Theme.Accent, Theme.Accent2, LinearGradientMode.Horizontal))
                            g.FillPath(brush, partPath);
                    }
                    using (var border = new Pen(Theme.Stroke)) g.DrawPath(border, path);
                }
            }
        }
    }
}

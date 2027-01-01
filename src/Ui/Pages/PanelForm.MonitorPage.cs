// 性能监视页：只列出已添加的软件；运行时显示 CPU / GPU / FPS / Low 帧等自选字段
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PaviseApp
{
    internal partial class PanelForm
    {
        private MonitorListView monitorList;
        private Toggle swMonitorOnlyRunning;
        private Label lblMonitorSummary, lblMonitorFrameSource;
        private Label lblMonitorDetailName, lblMonitorDetailPath, lblMonitorDetailStatus, lblMonitorDetailSource;
        private Label[] monitorDetailValues;
        private PillButton btnMonitorRemove;
        private bool monitorPageRefreshing;
        private const int MonitorMainTop = 162;
        private const int MonitorMainH = PageH - MonitorMainTop - 10;

        private void BuildMonitorPage()
        {
            PageHeader(pageMonitor, "性能监视", "只监视已添加的软件；点击「悬浮窗」可在软件窗口内叠加显示所选指标，其它程序不会出现。", 2);

            var bar = MakeConsolePanel(pageMonitor, ContentX, 98, ContentW, 54, true);
            bar.Controls.Clear();
            bar.BackColor = Theme.Bg;

            var btnAdd = new PillButton("＋ 添加软件", BtnKind.Primary);
            btnAdd.SetBounds(Theme.S(12), Theme.S(10), Theme.S(98), Theme.S(34));
            btnAdd.Click += delegate { OnMonitorAddRunning(); };
            bar.Controls.Add(btnAdd);

            var btnFile = new PillButton("选择 EXE", BtnKind.Normal);
            btnFile.Bg = Theme.Card;
            btnFile.SetBounds(Theme.S(116), Theme.S(10), Theme.S(98), Theme.S(34));
            btnFile.Click += delegate { OnMonitorAddFile(); };
            bar.Controls.Add(btnFile);

            var btnFields = new PillButton("显示字段", BtnKind.Normal);
            btnFields.Bg = Theme.Card;
            btnFields.SetBounds(Theme.S(220), Theme.S(10), Theme.S(90), Theme.S(34));
            btnFields.Click += delegate { OnMonitorFields(); };
            bar.Controls.Add(btnFields);

            var btnHud = new PillButton("悬浮窗", BtnKind.Normal);
            btnHud.Bg = Theme.Card;
            btnHud.SetBounds(Theme.S(316), Theme.S(10), Theme.S(90), Theme.S(34));
            btnHud.Click += delegate { OnMonitorHud(); };
            bar.Controls.Add(btnHud);

            var btnCrosshair = new PillButton("准星", BtnKind.Normal);
            btnCrosshair.Bg = Theme.Card;
            btnCrosshair.SetBounds(Theme.S(412), Theme.S(10), Theme.S(74), Theme.S(34));
            btnCrosshair.Click += delegate { OnCrosshairSettings(); };
            bar.Controls.Add(btnCrosshair);

            swMonitorOnlyRunning = new Toggle();
            swMonitorOnlyRunning.SetBounds(Theme.S(494), Theme.S(15), Theme.S(140), Theme.S(24));
            swMonitorOnlyRunning.Bg = Theme.Card; swMonitorOnlyRunning.ForeColor = Theme.Dim;
            swMonitorOnlyRunning.Font = Theme.UI(8.4f, false); swMonitorOnlyRunning.Text = "只显示运行中";
            swMonitorOnlyRunning.SetSilently(monitor == null || monitor.ShowOnlyRunning);
            swMonitorOnlyRunning.CheckedChanged += OnMonitorOnlyRunningToggle;
            bar.Controls.Add(swMonitorOnlyRunning);

            lblMonitorSummary = CardLabel(bar, "", 642, 8, 280, 18, 8.3f, true, Theme.Dim);
            lblMonitorSummary.TextAlign = ContentAlignment.MiddleRight;
            lblMonitorFrameSource = CardLabel(bar, "", 642, 27, 280, 17, 7.7f, false, Theme.Faint);
            lblMonitorFrameSource.TextAlign = ContentAlignment.MiddleRight;
            lblMonitorFrameSource.AutoEllipsis = true;

            var listWrap = MakeConsolePanel(pageMonitor, ContentX, MonitorMainTop, 604, MonitorMainH, false);
            listWrap.Padding = new Padding(Theme.S(9));
            monitorList = new MonitorListView();
            monitorList.Dock = DockStyle.Fill;
            monitorList.SelectionChanged = delegate(int index) { RefreshMonitorDetail(); };
            listWrap.Controls.Add(monitorList);

            var detail = MakeConsolePanel(pageMonitor, ContentX + 620, MonitorMainTop, ContentW - 620, MonitorMainH, true);
            CardLabel(detail, "软件详情", 18, 11, 200, 22, 10f, true, Theme.Fg);
            lblMonitorDetailName = CardLabel(detail, "未选择", 18, 38, 274, 22, 10.2f, true, Theme.Fg);
            lblMonitorDetailPath = CardLabel(detail, "", 18, 61, 274, 16, 7.6f, false, Theme.Dim);
            lblMonitorDetailStatus = CardLabel(detail, "", 18, 80, 274, 18, 8.2f, true, Theme.Faint);
            var line = new Panel(); line.SetBounds(Theme.S(18), Theme.S(102), Theme.S(274), 1); line.BackColor = Theme.Stroke; detail.Controls.Add(line);

            monitorDetailValues = new Label[MonitorFieldCatalog.All.Length];
            for (int i = 0; i < MonitorFieldCatalog.All.Length; i++)
            {
                CardLabel(detail, MonitorFieldCatalog.Name(MonitorFieldCatalog.All[i]), 18, 111 + i * 32, 132, 22, 8.4f, false, Theme.Dim);
                Label v = CardLabel(detail, "—", 146, 111 + i * 32, 146, 22, 9f, true, Theme.Faint);
                v.TextAlign = ContentAlignment.MiddleRight;
                monitorDetailValues[i] = v;
            }
            CardLabel(detail, "只统计该软件及其子进程；其它程序不会出现在监控列表，也不保存指标。FPS 使用 PresentMon 的帧事件。", 18, 382, 274, 48, 7.8f, false, Theme.Faint);
            lblMonitorDetailSource = CardLabel(detail, "", 18, 434, 274, 34, 7.8f, false, Theme.Dim);
            lblMonitorDetailSource.AutoEllipsis = true;
            btnMonitorRemove = new PillButton("移除监控", BtnKind.Danger);
            btnMonitorRemove.Bg = Theme.Card;
            btnMonitorRemove.SetBounds(Theme.S(18), Theme.S(MonitorMainH - 48), Theme.S(132), Theme.S(34));
            btnMonitorRemove.Click += delegate { OnMonitorRemoveSelected(); };
            detail.Controls.Add(btnMonitorRemove);

            RefreshMonitorPage();
        }

        private void OnMonitorAddRunning()
        {
            if (monitor == null || monitor.IsPreview) return;
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<MonitorEntry> entries = monitor.GetEntries();
            for (int i = 0; i < entries.Count; i++) existing.Add(entries[i].Path);
            using (var dlg = new RunningPickerDialog(existing, "添加监控"))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int added = monitor.AddPaths(dlg.Selected);
                if (added == 0) PaviseDialog.Info(this, App.DisplayName, "没有可添加的新软件，或所选程序已不在监控列表中。");
            }
            RefreshMonitorPage();
        }

        private void OnMonitorAddFile()
        {
            if (monitor == null || monitor.IsPreview) return;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择要监视的软件";
                dlg.Filter = "可执行程序 (*.exe)|*.exe";
                dlg.Multiselect = true;
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int added = monitor.AddPaths(dlg.FileNames);
                if (added == 0) PaviseDialog.Info(this, App.DisplayName, "所选程序已经在监控列表中。");
            }
            RefreshMonitorPage();
        }

        private void OnMonitorFields()
        {
            if (monitor == null) return;
            using (var dlg = new MonitorFieldPickerDialog(monitor.GetFields(), delegate(List<MetricField> fields)
            {
                if (monitor != null) monitor.SetVisibleFields(fields);
            }))
            {
                dlg.ShowDialog(this);
            }
            RefreshMonitorPage();
            if (lstGames != null) lstGames.Invalidate();
        }

        private void OnMonitorHud()
        {
            if (monitor == null) return;
            using (var dlg = new MonitorHudDialog(monitor.GetHudOptions(), delegate(bool enabled, int corner, int columns, int fontSize, int opacity, int offsetX, int offsetY, int textColor)
            {
                if (monitor != null) monitor.SetHudOptions(enabled, corner, columns, fontSize, opacity, offsetX, offsetY, textColor);
            }))
            {
                dlg.ShowDialog(this);
            }
            RefreshMonitorDetail();
        }

        private void OnCrosshairSettings()
        {
            if (crosshair == null) return;
            using (var dlg = new CrosshairDialog(crosshair.GetSettings(), delegate(CrosshairSettings next)
            {
                return crosshair.ApplySettings(next);
            }))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OnMonitorOnlyRunningToggle(object sender, EventArgs e)
        {
            if (monitorPageRefreshing || monitor == null) return;
            monitor.SetShowOnlyRunning(swMonitorOnlyRunning.Checked);
            RefreshMonitorPage();
        }

        private void OnMonitorRemoveSelected()
        {
            if (monitor == null) return;
            MonitorEntry e = monitorList != null ? monitorList.SelectedEntry : null;
            if (e == null) return;
            if (!PaviseDialog.Confirm(this, App.DisplayName, "移除「" + e.Name + "」的监控？\r\n\r\n移除后不再采集和显示该软件的指标，不会关闭该软件。", DlgKind.Warn)) return;
            monitor.RemoveEntry(e.Id);
            monitorList.SetSelectedById(null);
            RefreshMonitorPage();
        }

        private void RefreshMonitorPage()
        {
            if (monitor == null || monitorList == null || monitorPageRefreshing) return;
            monitorPageRefreshing = true;
            try
            {
                List<MonitorEntry> entries = monitor.GetEntries();
                var snaps = new List<MonitorFrameSnapshot>();
                int runningCount = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    MonitorFrameSnapshot s = monitor.GetSnapshot(entries[i].Id);
                    snaps.Add(s);
                    if (s != null && s.Running) runningCount++;
                }
                bool only = monitor.ShowOnlyRunning;
                if (entries.Count == 0) monitorList.SetEmptyText("还没有添加软件", "点击上方「添加软件」或「选择 EXE」添加要监视的程序");
                else if (only && runningCount == 0) monitorList.SetEmptyText("当前没有已添加的软件在运行", "其它程序不会显示在这里。取消勾选「只显示运行中」可查看和管理已添加的 " + entries.Count + " 个软件");
                else monitorList.SetEmptyText("", "");
                monitorList.SetData(entries, snaps, monitor.GetFields(), only);
                monitorList.Invalidate();
                if (swMonitorOnlyRunning != null) swMonitorOnlyRunning.SetSilently(only);
                lblMonitorSummary.Text = "已添加 " + entries.Count + " 个 · " + runningCount + " 个运行中";
                lblMonitorSummary.ForeColor = runningCount > 0 ? Theme.Green : Theme.Dim;
                if (monitor.IsPreview) { lblMonitorFrameSource.Text = "FPS 来源：PresentMon（预览）"; lblMonitorFrameSource.ForeColor = Theme.Faint; }
                else if (!monitor.FrameHelperFound) { lblMonitorFrameSource.Text = "缺少 PresentMon 组件，仅显示 CPU / GPU"; lblMonitorFrameSource.ForeColor = Theme.Danger; }
                else { lblMonitorFrameSource.Text = "FPS 来源：PresentMon · " + monitor.FrameSourceStatus; lblMonitorFrameSource.ForeColor = Theme.Faint; }
            }
            finally { monitorPageRefreshing = false; }
            RefreshMonitorDetail();
        }

        private void RefreshMonitorDetail()
        {
            if (monitor == null || monitorList == null || monitorDetailValues == null) return;
            MonitorEntry e = monitorList.SelectedEntry; MonitorFrameSnapshot s = monitorList.SelectedSnapshot;
            if (e == null)
            {
                lblMonitorDetailName.Text = "未选择"; lblMonitorDetailPath.Text = ""; lblMonitorDetailStatus.Text = "";
                lblMonitorDetailSource.Text = ""; btnMonitorRemove.Enabled = false;
                for (int i = 0; i < monitorDetailValues.Length; i++) { monitorDetailValues[i].Text = "—"; monitorDetailValues[i].ForeColor = Theme.Faint; }
                return;
            }
            btnMonitorRemove.Enabled = !monitor.IsPreview;
            lblMonitorDetailName.Text = e.Name ?? "";
            lblMonitorDetailPath.Text = e.Path ?? "";
            lblMonitorDetailPath.ForeColor = Theme.Dim;
            bool running = s != null && s.Running;
            lblMonitorDetailStatus.Text = running ? ("运行中 · " + s.ProcessCount + " 个进程") : "未运行 · 打开软件后开始显示";
            lblMonitorDetailStatus.ForeColor = running ? Theme.Green : Theme.Faint;
            for (int i = 0; i < MonitorFieldCatalog.All.Length; i++)
            {
                MetricField f = MonitorFieldCatalog.All[i];
                bool ok = MonitorFieldCatalog.IsAvailable(f, s);
                monitorDetailValues[i].Text = ok ? MonitorFieldCatalog.FormatValue(f, MonitorFieldCatalog.Value(f, s)) : "—";
                monitorDetailValues[i].ForeColor = ok ? Theme.Fg : Theme.Faint;
            }
            string src = s != null ? s.FrameSource : "";
            if (monitor.IsPreview) lblMonitorDetailSource.Text = "FPS 来源：PresentMon（预览）";
            else if (!monitor.FrameHelperFound) lblMonitorDetailSource.Text = "未找到 PresentMon 组件。CPU / GPU 仍可显示，FPS 与 Low 帧不可用。";
            else lblMonitorDetailSource.Text = "FPS 来源：PresentMon · " + (string.IsNullOrEmpty(src) ? monitor.FrameSourceStatus : src);
            lblMonitorDetailSource.ForeColor = (!monitor.IsPreview && !monitor.FrameHelperFound) ? Theme.Danger : Theme.Dim;
        }

        private void OnMonitorServiceChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke((MethodInvoker)delegate { OnMonitorServiceChanged(sender, e); }); } catch { } return; }
            if (builtLang != Lang.Cur) { RebuildUi(); return; }
            RefreshMonitorPage();
            if (lstGames != null) lstGames.Invalidate();
        }

        public void ShowMonitorPage()
        {
            ShowPanel();
            if (nav != null) nav.Select((int)PageId.Monitor);
        }
    }
}

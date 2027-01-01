// 显示调节页：伽马滑块、多显示器目标、预设列表与热键维护
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace PaviseApp
{
    internal partial class PanelForm
    {
        private Toggle swScreenApply, swScreenRestore, swScreenAuto;
        private TechSelect screenTarget;
        private ScreenSliderRow[] screenSliders;
        private ScreenPresetList screenPresetList;
        private PillButton btnScreenReset, btnScreenSave;
        private Label lblScreenStatus;
        private ToolTip screenTip;
        private ContextMenuStrip screenPresetMenu;
        private bool screenRefreshing;
        private static readonly ScreenField[] ScreenFields = new[]
        {
            ScreenField.Brightness, ScreenField.Contrast, ScreenField.Gamma,
            ScreenField.Red, ScreenField.Green, ScreenField.Blue
        };

        private void BuildScreenPage()
        {
            int y = PageHeader(pageScreen, "显示调节", "实时调整显卡输出伽马表：亮度、对比度、伽马与 RGB 三通道；预设可绑定全局热键。", 2);

            var scroll = new DBPanel();
            scroll.SetBounds(Theme.S(20), Theme.S(y), Theme.S(PageW - 40), Theme.S(PageH - y - 8));
            scroll.BackColor = Theme.Bg;
            scroll.AutoScroll = true;
            Native.Dark(scroll);
            pageScreen.Controls.Add(scroll);

            int leftX = 6, leftY = 2, leftW = 584, leftH = 392;
            RoundPanel left = MakeConsolePanel(scroll, leftX, leftY, leftW, leftH, true);
            CardLabel(left, "显示调节", 18, 12, 220, 25, 11f, true, Theme.Fg);
            CardLabel(left, "拖动即时生效 · 双击滑块恢复默认", 18, 38, 270, 16, 7.8f, false, Theme.Dim);

            screenTarget = new TechSelect();
            screenTarget.SetBounds(Theme.S(leftW - 18 - 218), Theme.S(14), Theme.S(218), Theme.S(30));
            screenTarget.IndexChanged = OnScreenTargetChanged;
            left.Controls.Add(screenTarget);

            var divider = new Panel();
            divider.SetBounds(Theme.S(18), Theme.S(62), Theme.S(leftW - 36), 1);
            divider.BackColor = Theme.Stroke; divider.TabStop = false;
            left.Controls.Add(divider);

            string[] captions = { "亮度", "对比度", "伽马", "红通道", "绿通道", "蓝通道" };
            int[] mins = { ScreenLimits.BrightnessMin, ScreenLimits.ContrastMin, ScreenLimits.GammaMin, ScreenLimits.ChannelMin, ScreenLimits.ChannelMin, ScreenLimits.ChannelMin };
            int[] maxs = { ScreenLimits.BrightnessMax, ScreenLimits.ContrastMax, ScreenLimits.GammaMax, ScreenLimits.ChannelMax, ScreenLimits.ChannelMax, ScreenLimits.ChannelMax };
            int[] defaults = { 100, 100, 100, 100, 100, 100 };
            Color red = Theme.LightMode ? Color.FromArgb(208, 48, 68) : Color.FromArgb(255, 108, 124);
            Color green = Theme.LightMode ? Color.FromArgb(12, 142, 88) : Color.FromArgb(78, 224, 162);
            Color blue = Theme.LightMode ? Color.FromArgb(28, 112, 210) : Color.FromArgb(92, 176, 255);
            Color[] tints = { Theme.Accent, Theme.Accent, Theme.Accent, red, green, blue };
            Color[] captionColors = { Theme.Fg, Theme.Fg, Theme.Accent, red, green, blue };
            screenSliders = new ScreenSliderRow[6];
            for (int i = 0; i < 6; i++)
            {
                var row = new ScreenSliderRow();
                row.Field = ScreenFields[i];
                row.Minimum = mins[i]; row.Maximum = maxs[i]; row.DefaultValue = defaults[i];
                row.Caption = captions[i]; row.Tint = tints[i]; row.CaptionColor = captionColors[i];
                if (ScreenFields[i] == ScreenField.Gamma)
                    row.Formatter = delegate(int v) { return (v / 100.0).ToString("0.00", CultureInfo.InvariantCulture); };
                else
                    row.Formatter = delegate(int v) { return v + "%"; };
                row.SetBounds(Theme.S(18), Theme.S(70 + i * 44), Theme.S(leftW - 36), Theme.S(38));
                row.SetValueSilently(100);
                row.ValueChanged += OnScreenSliderValueChanged;
                left.Controls.Add(row);
                screenSliders[i] = row;
            }

            lblScreenStatus = CardLabel(left, "", 18, 338, 370, 42, 8.25f, false, Theme.Dim);
            lblScreenStatus.AutoEllipsis = true;
            screenTip = new ToolTip();

            btnScreenReset = new PillButton("恢复默认", BtnKind.Normal);
            btnScreenReset.Bg = Theme.Card;
            btnScreenReset.SetBounds(Theme.S(leftW - 18 - 130), Theme.S(340), Theme.S(130), Theme.S(34));
            btnScreenReset.Click += delegate { if (screen != null) screen.ResetTargets(false); };
            left.Controls.Add(btnScreenReset);

            int rightX = 604, rightW = 306, presetsH = 214;
            RoundPanel presetsCard = MakeConsolePanel(scroll, rightX, 2, rightW, presetsH, false);
            CardLabel(presetsCard, "预设", 18, 12, 90, 24, 11f, true, Theme.Fg);
            CardLabel(presetsCard, "点击应用 · 右键管理", 18, 38, 158, 16, 7.8f, false, Theme.Dim);
            btnScreenSave = new PillButton("＋ 保存当前", BtnKind.Primary);
            btnScreenSave.SetBounds(Theme.S(rightW - 18 - 108), Theme.S(12), Theme.S(108), Theme.S(30));
            btnScreenSave.Click += delegate { OnScreenAddPreset(); };
            presetsCard.Controls.Add(btnScreenSave);
            var pdiv = new Panel();
            pdiv.SetBounds(Theme.S(18), Theme.S(58), Theme.S(rightW - 36), 1);
            pdiv.BackColor = Theme.Stroke; pdiv.TabStop = false;
            presetsCard.Controls.Add(pdiv);
            screenPresetList = new ScreenPresetList();
            screenPresetList.SetBounds(Theme.S(12), Theme.S(64), Theme.S(rightW - 24), Theme.S(presetsH - 72));
            screenPresetList.ApplyRequested = delegate(int index) { if (screen != null) screen.ApplyPreset(index, false); };
            screenPresetList.MenuRequested = ShowScreenPresetMenu;
            presetsCard.Controls.Add(screenPresetList);

            int sy = 2 + presetsH + 10, cardH;
            swScreenApply = MakeSwitch(screen != null && screen.ApplyOnStartup, OnScreenApplyToggle);
            MakeAutoCard(scroll, rightX, sy, rightW, 56, "启动时应用上次设置", "启动时回放各显示器上次参数", swScreenApply, out cardH);
            sy += cardH + 8;
            swScreenRestore = MakeSwitch(screen != null && screen.RestoreOnExit, OnScreenRestoreToggle);
            MakeAutoCard(scroll, rightX, sy, rightW, 56, "退出时还原原始伽马表", "退出时恢复首次读取到的原始表", swScreenRestore, out cardH);
            sy += cardH + 8;
            swScreenAuto = MakeSwitch(TaskHelper.TaskExistsCached(), OnScreenAutoToggle);
            MakeAutoCard(scroll, rightX, sy, rightW, 56, "开机自启", "登录后随 LumenGuard 一同后台启动", swScreenAuto, out cardH);
            sy += cardH + 8;

            int infoY = Math.Max(leftY + leftH, sy) + 12;
            RoundPanel info = MakeConsolePanel(scroll, 6, infoY, 910, 78, false);
            CardLabel(info, "使用说明", 18, 11, 160, 20, 9f, true, Theme.Fg);
            CardLabel(info, "调的是显卡输出伽马表，不是显示器硬件背光；HDR 模式下 Windows 可能拒绝写入。", 18, 32, 874, 17, 7.9f, false, Theme.Dim);
            CardLabel(info, "Ctrl + Alt + ↑ / ↓ 微调当前目标亮度 ±5%；预设热键会应用到全部显示器。", 18, 51, 874, 17, 7.9f, false, Theme.Dim);

            RefreshScreenPage();
        }

        private void OnScreenTargetChanged(int index)
        {
            if (screenRefreshing || screen == null) return;
            var displays = screen.GetDisplays();
            string device = index > 0 && index - 1 < displays.Count ? displays[index - 1].DeviceName : null;
            screen.SelectDevice(device);
        }

        private void OnScreenSliderValueChanged(object sender, EventArgs e)
        {
            if (screenRefreshing || screen == null) return;
            var row = sender as ScreenSliderRow;
            if (row == null) return;
            screen.SetField(row.Field, row.Value);
            UpdateScreenStatus();
        }

        private void UpdateScreenStatus()
        {
            if (screen == null || lblScreenStatus == null || lblScreenStatus.IsDisposed) return;
            lblScreenStatus.Text = screen.StatusText;
            lblScreenStatus.ForeColor = screen.StatusIsError ? Theme.Danger : Theme.Dim;
            if (screenTip != null) screenTip.SetToolTip(lblScreenStatus, screen.StatusText);
        }

        private void RefreshScreenPage()
        {
            if (screen == null || screenTarget == null || screenPresetList == null || screenRefreshing) return;
            screenRefreshing = true;
            try
            {
                var displays = screen.GetDisplays();
                string[] items = new string[displays.Count + 1];
                items[0] = "所有显示器（" + displays.Count + " 台）";
                for (int i = 0; i < displays.Count; i++)
                {
                    ScreenDisplayInfo d = displays[i];
                    items[i + 1] = "显示器 " + (i + 1) + " · " + d.Width + "×" + d.Height + (d.IsPrimary ? "  主" : "");
                }
                screenTarget.SetItems(items);
                int targetIndex = 0;
                if (screen.SelectedDevice != null)
                {
                    for (int i = 0; i < displays.Count; i++)
                    {
                        if (string.Equals(displays[i].DeviceName, screen.SelectedDevice, StringComparison.OrdinalIgnoreCase))
                        { targetIndex = i + 1; break; }
                    }
                }
                screenTarget.Index = targetIndex;
                ScreenAdjustment adj = screen.CurrentAdjustment;
                for (int i = 0; i < 6; i++) screenSliders[i].SetValueSilently(adj.Get(ScreenFields[i]));
                btnScreenReset.Enabled = displays.Count > 0;
                screenPresetList.SetPresets(screen.Presets);
                if (swScreenApply != null) swScreenApply.SetSilently(screen.ApplyOnStartup);
                if (swScreenRestore != null) swScreenRestore.SetSilently(screen.RestoreOnExit);
                if (swScreenAuto != null) swScreenAuto.SetSilently(TaskHelper.TaskExistsCached());
                UpdateScreenStatus();
            }
            finally { screenRefreshing = false; }
        }

        private void SyncScreenToggles()
        {
            if (screen == null) return;
            if (swScreenApply != null) swScreenApply.SetSilently(screen.ApplyOnStartup);
            if (swScreenRestore != null) swScreenRestore.SetSilently(screen.RestoreOnExit);
            if (swScreenAuto != null) swScreenAuto.SetSilently(TaskHelper.TaskExistsCached());
        }

        private void OnScreenApplyToggle(object sender, EventArgs e)
        {
            if (screenRefreshing || screen == null) return;
            screen.SetApplyOnStartup(swScreenApply.Checked);
        }

        private void OnScreenRestoreToggle(object sender, EventArgs e)
        {
            if (screenRefreshing || screen == null) return;
            screen.SetRestoreOnExit(swScreenRestore.Checked);
        }

        private void OnScreenAutoToggle(object sender, EventArgs e)
        {
            if (screenRefreshing) return;
            bool want = swScreenAuto.Checked;
            int rc = want ? TaskHelper.CreateStartupTask() : TaskHelper.DeleteStartupTask();
            bool actual = TaskHelper.TaskExists();
            swScreenAuto.SetSilently(actual);
            if (swAuto != null) swAuto.SetSilently(actual);
            if (rc != 0) PaviseDialog.Warn(this, App.DisplayName, Lang.T("msg.taskfail"));
        }

        private void OnScreenAddPreset()
        {
            if (screen == null) return;
            ScreenAdjustment adj = screen.CurrentAdjustment.Clone();
            screen.SuspendHotkeys();
            try
            {
                using (var dlg = new ScreenPresetDialog("保存预设", "预设 " + (screen.Presets.Count + 1), 0, 0,
                    "将保存：" + adj.ToString(),
                    delegate(uint mods, uint vk) { return screen.ValidateHotkey(mods, vk, -1); }, true))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    screen.AddPreset(dlg.ResultName, dlg.ResultModifiers, dlg.ResultKey, adj);
                }
            }
            finally { screen.ResumeHotkeys(); }
        }

        private void OnScreenEditPreset(int index)
        {
            if (screen == null || index < 0 || index >= screen.Presets.Count) return;
            ScreenPreset p = screen.Presets[index];
            screen.SuspendHotkeys();
            try
            {
                using (var dlg = new ScreenPresetDialog("编辑预设", p.Name, p.HotkeyModifiers, p.HotkeyKey,
                    "预设参数：" + p.Adjust.ToString(),
                    delegate(uint mods, uint vk) { return screen.ValidateHotkey(mods, vk, index); }, false))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    screen.EditPreset(index, dlg.ResultName, dlg.ResultModifiers, dlg.ResultKey);
                }
            }
            finally { screen.ResumeHotkeys(); }
        }

        private void OnScreenDeletePreset(int index)
        {
            if (screen == null || index < 0 || index >= screen.Presets.Count) return;
            string name = screen.Presets[index].Name;
            if (!PaviseDialog.Confirm(this, App.DisplayName, "确定删除预设「" + name + "」吗？\r\n\r\n删除后会同时释放它的全局热键。", DlgKind.Warn)) return;
            screen.DeletePreset(index);
        }

        private ToolStripMenuItem ScreenMenuItem(string text, Action action, bool danger)
        {
            var mi = new ToolStripMenuItem(text);
            mi.ForeColor = danger ? Theme.Danger : Theme.Fg;
            mi.Padding = new Padding(0, Theme.S(5), 0, Theme.S(5));
            if (action != null) mi.Click += delegate { action(); };
            return mi;
        }

        private void ShowScreenPresetMenu(int index, Point screenPoint)
        {
            if (screen == null || index < 0 || index >= screen.Presets.Count) return;
            // 菜单不能在自己的 Closed 事件里 Dispose：编辑 / 删除菜单项会弹出模态对话框，
            // 菜单在点击回调尚未返回时就被释放，随后 ToolStripDropDown.OnItemClicked 访问已释放对象会导致界面异常。
            // 上一次菜单在下一次打开时再释放，保证点击回调与对话框结束后对象仍然有效。
            if (screenPresetMenu != null) { try { screenPresetMenu.Dispose(); } catch { } screenPresetMenu = null; }
            ScreenPreset p = screen.Presets[index];
            var menu = new ContextMenuStrip();
            menu.Font = Theme.UI(9f, false);
            menu.ShowImageMargin = false; menu.ShowCheckMargin = false;
            menu.BackColor = Theme.Card; menu.ForeColor = Theme.Fg;
            menu.DropShadowEnabled = false;
            menu.Renderer = new TechMenuRenderer();
            var info = ScreenMenuItem(p.Adjust.ToString(), null, false);
            info.Enabled = false; info.ForeColor = Theme.Faint;
            menu.Items.Add(info);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(ScreenMenuItem("应用此预设（当前目标）", delegate { screen.ApplyPreset(index, false); }, false));
            menu.Items.Add(ScreenMenuItem("应用此预设（全部显示器）", delegate { screen.ApplyPreset(index, true); }, false));
            menu.Items.Add(ScreenMenuItem("用当前参数覆盖", delegate { screen.UpdatePresetFromCurrent(index); }, false));
            menu.Items.Add(ScreenMenuItem("编辑名称 / 热键…", delegate { OnScreenEditPreset(index); }, false));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(ScreenMenuItem("删除", delegate { OnScreenDeletePreset(index); }, true));
            screenPresetMenu = menu;
            menu.Show(screenPoint);
        }

        private void OnScreenServiceChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)delegate { OnScreenServiceChanged(sender, e); }); } catch { }
                return;
            }
            if (IsDisposed) return;
            if (builtLang != Lang.Cur) { RebuildUi(); return; }
            RefreshScreenPage();
        }

        /// <summary>托盘菜单打开显示调节页。</summary>
        public void ShowScreenPage()
        {
            ShowPanel();
            if (nav != null) nav.Select((int)PageId.Screen);
        }
    }
}

// 显示调节业务服务：参数应用、预设、热键分发、显示器热插拔、设置保存与退出还原
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace PaviseApp
{
    internal sealed class ScreenService : IDisposable
    {
        private readonly string filePath;
        private readonly bool previewOnly;
        private readonly ScreenDisplayManager displays = new ScreenDisplayManager();
        private readonly Dictionary<string, ScreenAdjustment> adjustments =
            new Dictionary<string, ScreenAdjustment>(StringComparer.OrdinalIgnoreCase);
        private ScreenSettings settings;
        private ScreenAdjustment allAdjustment = new ScreenAdjustment();
        private string selectedDevice;
        private ScreenHotkeys hotkeys;
        private Timer saveTimer;
        private Timer displayTimer;
        private bool started;
        private bool disposed;
        private string status = "";
        private bool statusError;

        /// <summary>状态、预设列表或目标发生变化时触发；滑块实时拖动不走这个事件。</summary>
        public event EventHandler Changed;

        public ScreenService(string filePath, bool previewOnly, bool allowLegacyImport = true)
        {
            this.filePath = filePath;
            this.previewOnly = previewOnly;
            if (previewOnly) settings = new ScreenSettings();
            else
            {
                bool imported;
                settings = ScreenStore.LoadOrImport(filePath, ScreenStore.LegacyPath, allowLegacyImport, out imported);
            }
            allAdjustment.CopyFrom(settings.LastAll);
            if (!previewOnly)
            {
                try { hotkeys = new ScreenHotkeys(); }
                catch (Exception ex) { Logger.LogFailure("显示调节热键窗口创建失败", ex); }
            }
        }

        public string StorePath { get { return filePath; } }
        public bool IsPreview { get { return previewOnly; } }
        public int DisplayCount { get { return displays.Count; } }
        public string SelectedDevice { get { return selectedDevice; } }
        public string StatusText { get { return status; } }
        public bool StatusIsError { get { return statusError; } }
        public bool ApplyOnStartup { get { return settings.ApplyOnStartup; } }
        public bool RestoreOnExit { get { return settings.RestoreOnExit; } }
        public List<ScreenPreset> Presets { get { return settings.Presets; } }

        public List<ScreenDisplayInfo> GetDisplays() { return displays.Displays; }

        public ScreenAdjustment CurrentAdjustment
        {
            get
            {
                if (selectedDevice != null)
                {
                    ScreenAdjustment a;
                    if (adjustments.TryGetValue(selectedDevice, out a)) return a;
                }
                return allAdjustment;
            }
        }

        private void SetStatus(string text, bool error)
        {
            status = text ?? "";
            statusError = error;
        }

        private void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h == null) return;
            try { h(this, EventArgs.Empty); }
            catch (Exception ex) { Logger.LogFailure("显示调节界面刷新失败", ex); }
        }

        // ------------------------------------------------------------ 生命周期

        /// <summary>真实运行模式：枚举显示器并保存原始伽马表，启动时按选项应用上次参数，并注册全局热键。</summary>
        public bool Start()
        {
            if (disposed) return false;
            if (started) return true;
            if (previewOnly) { PreparePreview(); return true; }
            started = true;
            int failures = 0, applied = 0;
            try
            {
                displays.Refresh();
                adjustments.Clear();
                List<ScreenDisplayInfo> list = displays.Displays;
                for (int i = 0; i < list.Count; i++)
                    adjustments[list[i].DeviceName] = settings.GetMonitor(list[i].DeviceName).Clone();
                if (settings.ApplyOnStartup)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        ScreenDisplayInfo d = list[i];
                        ScreenAdjustment adj = adjustments[d.DeviceName];
                        if (adj.IsDefault) continue;
                        int err;
                        applied++;
                        if (!displays.SetRamp(d.DeviceName, ScreenCurve.Build(adj), out err)) failures++;
                    }
                }
                if (failures > 0) SetStatus("启动时应用失败：" + failures + " 台显示器无法设置伽马表", true);
                else if (list.Count == 0) SetStatus("未检测到显示器", true);
                else SetStatus(list.Count + " 台显示器 · 就绪", false);
                RegisterHotkeys();
                PersistToSettings();
                if (!ScreenStore.Save(filePath, settings))
                    SetStatus("保存设置失败：无法写入 " + filePath, true);
                Logger.Log("显示调节启动 显示器=" + list.Count + " 应用=" + applied + " 失败=" + failures);
            }
            catch (Exception ex)
            {
                Logger.LogFailure("显示调节启动失败", ex);
                SetStatus("显示调节初始化失败：" + ex.Message, true);
            }
            RaiseChanged();
            return true;
        }

        /// <summary>截图/预览模式：只读取显示器和设置，并准备演示预设，不写显卡、不注册热键、不写盘。</summary>
        public void PreparePreview()
        {
            if (!previewOnly) return;
            selectedDevice = null;
            try
            {
                displays.Refresh();
                adjustments.Clear();
                List<ScreenDisplayInfo> list = displays.Displays;
                for (int i = 0; i < list.Count; i++)
                    adjustments[list[i].DeviceName] = settings.GetMonitor(list[i].DeviceName).Clone();
                if (settings.Presets.Count == 0)
                {
                    var night = new ScreenPreset();
                    night.Name = "夜间护眼";
                    night.HotkeyModifiers = ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Alt;
                    night.HotkeyKey = 0x4E;
                    night.Adjust = new ScreenAdjustment();
                    night.Adjust.Brightness = 72; night.Adjust.Contrast = 94; night.Adjust.GammaPercent = 122;
                    night.Adjust.Red = 100; night.Adjust.Green = 94; night.Adjust.Blue = 82;
                    settings.Presets.Add(night);

                    var vivid = new ScreenPreset();
                    vivid.Name = "竞技鲜明";
                    vivid.HotkeyModifiers = ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Alt;
                    vivid.HotkeyKey = 0x4D;
                    vivid.Adjust = new ScreenAdjustment();
                    vivid.Adjust.Brightness = 108; vivid.Adjust.Contrast = 112; vivid.Adjust.GammaPercent = 92;
                    vivid.Adjust.Red = 104; vivid.Adjust.Green = 100; vivid.Adjust.Blue = 98;
                    settings.Presets.Add(vivid);
                }
                allAdjustment.CopyFrom(new ScreenAdjustment());
                allAdjustment.Brightness = 100;
                status = list.Count + " 台显示器 · 预览";
                statusError = false;
            }
            catch (Exception ex)
            {
                Logger.LogFailure("显示调节预览初始化失败", ex);
                SetStatus("预览初始化失败：" + ex.Message, true);
            }
            RaiseChanged();
        }

        private void PersistToSettings()
        {
            settings.LastAll = allAdjustment.Clone();
            foreach (KeyValuePair<string, ScreenAdjustment> kv in adjustments)
                settings.SetMonitor(kv.Key, kv.Value);
        }

        private bool SaveNowInternal(bool notify)
        {
            if (disposed) return false;
            PersistToSettings();
            bool ok = ScreenStore.Save(filePath, settings);
            if (!ok) SetStatus("保存设置失败：无法写入 " + filePath, true);
            if (notify) RaiseChanged();
            return ok;
        }

        public bool SaveNow() { return SaveNowInternal(true); }

        private void ScheduleSave()
        {
            if (disposed || previewOnly) return;
            if (saveTimer == null)
            {
                saveTimer = new Timer();
                saveTimer.Interval = 420;
                saveTimer.Tick += delegate
                {
                    saveTimer.Stop();
                    if (!disposed) SaveNowInternal(true);
                };
            }
            saveTimer.Stop();
            saveTimer.Start();
        }

        public void ScheduleDisplayRefresh()
        {
            if (disposed || previewOnly) return;
            if (displayTimer == null)
            {
                displayTimer = new Timer();
                displayTimer.Interval = 320;
                displayTimer.Tick += delegate
                {
                    displayTimer.Stop();
                    if (!disposed) RefreshDisplays();
                };
            }
            displayTimer.Stop();
            displayTimer.Start();
        }

        // ------------------------------------------------------------ 参数应用

        private List<ScreenDisplayInfo> TargetDisplays()
        {
            if (selectedDevice == null) return displays.Displays;
            List<ScreenDisplayInfo> all = displays.Displays;
            var list = new List<ScreenDisplayInfo>();
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].DeviceName, selectedDevice, StringComparison.OrdinalIgnoreCase)) list.Add(all[i]);
            return list;
        }

        private int ApplyToTargets(ScreenAdjustment adj, List<ScreenDisplayInfo> targets, string prefix)
        {
            adj.Normalize();
            ushort[] ramp = ScreenCurve.Build(adj);
            int ok = 0, fail = 0, lastError = 0;
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    ScreenDisplayInfo d = targets[i];
                    adjustments[d.DeviceName] = adj.Clone();
                    if (previewOnly) { ok++; continue; }
                    int err;
                    if (displays.SetRamp(d.DeviceName, ramp, out err)) ok++;
                    else { fail++; lastError = err; }
                }
            }
            if (ok + fail == 0) SetStatus((prefix ?? "") + "未检测到显示器", true);
            else if (fail == 0) SetStatus((prefix ?? "") + "已应用到 " + ok + " 台显示器 · " + adj.ToString(), false);
            else
            {
                SetStatus((prefix ?? "") + "应用失败：" + fail + " 台显示器无法设置伽马表（Win32 错误 " + lastError + "）", true);
                Logger.Log("显示调节写入失败 失败显示器=" + fail + " Win32=" + lastError);
            }
            return fail;
        }

        /// <summary>滑块实时调节：更新当前目标参数、立即写入伽马表并安排延迟保存。</summary>
        public int SetField(ScreenField field, int value)
        {
            if (disposed) return 0;
            ScreenAdjustment adj = CurrentAdjustment;
            adj.Set(field, value);
            int fail = ApplyToTargets(adj, TargetDisplays(), "");
            PersistToSettings();
            ScheduleSave();
            return fail;
        }

        public void SelectDevice(string device)
        {
            if (disposed) return;
            if (!string.IsNullOrEmpty(device))
            {
                bool found = false;
                List<ScreenDisplayInfo> list = displays.Displays;
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i].DeviceName, device, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                if (!found) device = null;
            }
            else device = null;
            selectedDevice = device;
            if (device == null) SetStatus("当前目标：所有显示器（" + displays.Count + " 台）", false);
            else
            {
                List<ScreenDisplayInfo> list = displays.Displays;
                int idx = -1;
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i].DeviceName, device, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                SetStatus("当前目标：显示器 " + (idx + 1) + " · " + CurrentAdjustment.ToString(), false);
            }
            RaiseChanged();
        }

        public bool ApplyPreset(int index, bool forceAll)
        {
            if (disposed || index < 0 || index >= settings.Presets.Count)
            {
                SetStatus("没有可用的预设", true);
                RaiseChanged();
                return false;
            }
            ScreenPreset p = settings.Presets[index];
            ScreenAdjustment adj = p.Adjust.Clone();
            adj.Normalize();
            string prefix = "已应用预设「" + p.Name + "」 · ";
            if (forceAll || selectedDevice == null)
            {
                allAdjustment.CopyFrom(adj);
                ApplyToTargets(allAdjustment, displays.Displays, prefix);
            }
            else
            {
                ScreenAdjustment current = CurrentAdjustment;
                current.CopyFrom(adj);
                ApplyToTargets(current, TargetDisplays(), prefix);
            }
            PersistToSettings();
            SaveNowInternal(false);
            Logger.Log("显示预设已应用 " + p.Name + (forceAll ? "（全部显示器）" : ""));
            RaiseChanged();
            return true;
        }

        public bool ResetTargets(bool forceAll)
        {
            if (disposed) return false;
            bool all = forceAll || selectedDevice == null;
            List<ScreenDisplayInfo> targets = all ? displays.Displays : TargetDisplays();
            int ok = 0, fail = 0, lastError = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                ScreenDisplayInfo d = targets[i];
                adjustments[d.DeviceName] = new ScreenAdjustment();
                if (previewOnly) { ok++; continue; }
                int err;
                if (displays.RestoreOriginal(d.DeviceName, out err)) ok++;
                else { fail++; lastError = err; }
            }
            if (all) allAdjustment.CopyFrom(new ScreenAdjustment());
            PersistToSettings();
            SaveNowInternal(false);
            if (fail == 0) SetStatus(all ? "已恢复全部显示器（" + ok + " 台）的默认设置" : "已恢复 " + ok + " 台显示器的默认设置", false);
            else SetStatus("恢复默认失败：" + fail + " 台显示器未能还原（Win32 错误 " + lastError + "）", true);
            Logger.Log("显示调节恢复默认 " + (all ? "全部显示器" : "当前显示器") + " 成功=" + ok + " 失败=" + fail);
            RaiseChanged();
            return fail == 0;
        }

        public void NudgeBrightness(int delta)
        {
            if (disposed) return;
            ScreenAdjustment adj = CurrentAdjustment;
            adj.Brightness = ScreenAdjustment.Clamp(adj.Brightness + delta, ScreenLimits.BrightnessMin, ScreenLimits.BrightnessMax);
            ApplyToTargets(adj, TargetDisplays(), "");
            PersistToSettings();
            ScheduleSave();
            RaiseChanged();
        }

        // ------------------------------------------------------------ 预设与热键

        public void AddPreset(string name, uint modifiers, uint virtualKey, ScreenAdjustment adjust)
        {
            if (disposed) return;
            var p = new ScreenPreset();
            p.Name = string.IsNullOrEmpty(name) || name.Trim().Length == 0 ? "预设 " + (settings.Presets.Count + 1) : name.Trim();
            p.Adjust = adjust != null ? adjust.Clone() : new ScreenAdjustment();
            p.HotkeyModifiers = modifiers & ScreenHotkeyMasks.Mask;
            p.HotkeyKey = virtualKey;
            if (!ScreenHotkeyText.IsValid(p.HotkeyModifiers, p.HotkeyKey)) { p.HotkeyModifiers = 0; p.HotkeyKey = 0; }
            settings.Presets.Add(p);
            SaveNowInternal(false);
            RegisterHotkeys();
            Logger.Log("显示预设已保存 " + p.Name + (p.HasHotkey ? " 热键 " + p.HotkeyDisplay : " 未绑定热键"));
            RaiseChanged();
        }

        public void EditPreset(int index, string name, uint modifiers, uint virtualKey)
        {
            if (disposed || index < 0 || index >= settings.Presets.Count) return;
            ScreenPreset p = settings.Presets[index];
            p.Name = string.IsNullOrEmpty(name) || name.Trim().Length == 0 ? p.Name : name.Trim();
            p.HotkeyModifiers = modifiers & ScreenHotkeyMasks.Mask;
            p.HotkeyKey = virtualKey;
            if (!ScreenHotkeyText.IsValid(p.HotkeyModifiers, p.HotkeyKey)) { p.HotkeyModifiers = 0; p.HotkeyKey = 0; }
            SaveNowInternal(false);
            RegisterHotkeys();
            Logger.Log("显示预设已编辑 " + p.Name + (p.HasHotkey ? " 热键 " + p.HotkeyDisplay : " 未绑定热键"));
            RaiseChanged();
        }

        public void UpdatePresetFromCurrent(int index)
        {
            if (disposed || index < 0 || index >= settings.Presets.Count) return;
            ScreenPreset p = settings.Presets[index];
            p.Adjust = CurrentAdjustment.Clone();
            SaveNowInternal(false);
            Logger.Log("显示预设已用当前参数覆盖 " + p.Name);
            SetStatus("已用当前参数更新预设「" + p.Name + "」", false);
            RaiseChanged();
        }

        public void DeletePreset(int index)
        {
            if (disposed || index < 0 || index >= settings.Presets.Count) return;
            string name = settings.Presets[index].Name;
            settings.Presets.RemoveAt(index);
            SaveNowInternal(false);
            RegisterHotkeys();
            Logger.Log("显示预设已删除 " + name);
            RaiseChanged();
        }

        public void SuspendHotkeys()
        {
            if (hotkeys != null) hotkeys.UnregisterAll();
        }

        public void ResumeHotkeys() { RegisterHotkeys(); }

        private void RegisterHotkeys()
        {
            if (previewOnly || !started || hotkeys == null) return;
            hotkeys.RegisterAll(settings.Presets, OnHotkey);
        }

        public string ValidateHotkey(uint modifiers, uint virtualKey, int ignoreIndex)
        {
            if (!ScreenHotkeyText.IsValid(modifiers, virtualKey))
                return "热键无效：请按下一个有效按键（纯修饰键如 Ctrl / Alt 本身不能单独使用）。";
            uint mods = modifiers & ScreenHotkeyMasks.Mask;
            for (int i = 0; i < settings.Presets.Count; i++)
            {
                if (i == ignoreIndex) continue;
                ScreenPreset p = settings.Presets[i];
                if (p.HotkeyKey == virtualKey && (p.HotkeyModifiers & ScreenHotkeyMasks.Mask) == mods)
                    return "该热键已分配给预设「" + p.Name + "」，请换一个组合或先编辑那个预设。";
            }
            if (hotkeys == null) return null;
            int error;
            if (!hotkeys.Probe(mods, virtualKey, out error))
            {
                return error == 1409
                    ? "该热键已被其他程序占用，请换一个组合。"
                    : "系统不接受该热键组合（错误 " + error + "），请换一个。";
            }
            return null;
        }

        private void OnHotkey(int id)
        {
            if (disposed) return;
            if (id == ScreenHotkeys.HotkeyBrightUp) { NudgeBrightness(ScreenLimits.BrightStep); return; }
            if (id == ScreenHotkeys.HotkeyBrightDown) { NudgeBrightness(-ScreenLimits.BrightStep); return; }
            if (id >= ScreenHotkeys.PresetHotkeyBase && id < ScreenHotkeys.PresetHotkeyBase + settings.Presets.Count)
                ApplyPreset(id - ScreenHotkeys.PresetHotkeyBase, true);
        }

        // ------------------------------------------------------------ 选项与热插拔

        public void SetApplyOnStartup(bool value)
        {
            if (disposed) return;
            settings.ApplyOnStartup = value;
            SaveNowInternal(false);
            Logger.Log("显示调节选项 启动时应用=" + value);
        }

        public void SetRestoreOnExit(bool value)
        {
            if (disposed) return;
            settings.RestoreOnExit = value;
            SaveNowInternal(false);
            Logger.Log("显示调节选项 退出时还原=" + value);
        }

        /// <summary>收到 WM_DISPLAYCHANGE 后的防抖处理：重新枚举显示器并回放仍有效的非默认参数。</summary>
        public void RefreshDisplays()
        {
            if (disposed) return;
            try
            {
                displays.Refresh();
                List<ScreenDisplayInfo> list = displays.Displays;
                bool selectedGone = selectedDevice != null;
                int failures = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    ScreenDisplayInfo d = list[i];
                    if (selectedDevice != null && string.Equals(d.DeviceName, selectedDevice, StringComparison.OrdinalIgnoreCase)) selectedGone = false;
                    if (!adjustments.ContainsKey(d.DeviceName)) adjustments[d.DeviceName] = settings.GetMonitor(d.DeviceName).Clone();
                    ScreenAdjustment adj = adjustments[d.DeviceName];
                    if (adj.IsDefault) continue;
                    int err;
                    if (!displays.SetRamp(d.DeviceName, ScreenCurve.Build(adj), out err)) failures++;
                }
                if (selectedGone) selectedDevice = null;
                PersistToSettings();
                SaveNowInternal(false);
                SetStatus("显示设备已变化 · 检测到 " + list.Count + " 台显示器" + (failures > 0 ? "，" + failures + " 台写入失败" : ""), failures > 0);
                Logger.Log("显示设备变化 显示器=" + list.Count + " 写入失败=" + failures);
            }
            catch (Exception ex)
            {
                Logger.LogFailure("刷新显示器失败", ex);
                SetStatus("刷新显示器失败：" + ex.Message, true);
            }
            RaiseChanged();
        }

        public void RestoreOriginalsNow()
        {
            if (previewOnly || disposed) return;
            try
            {
                List<ScreenDisplayInfo> list = displays.Displays;
                for (int i = 0; i < list.Count; i++)
                {
                    int err;
                    if (!displays.RestoreOriginal(list[i].DeviceName, out err))
                        Logger.Log("显示调节还原失败 " + list[i].DeviceName + " Win32=" + err);
                }
            }
            catch (Exception ex) { Logger.LogFailure("显示调节还原失败", ex); }
        }

        /// <summary>“清除全部配置”前调用：停止保存定时器和热键、还原伽马表并释放显示器句柄；之后 Shutdown 不再写回设置。</summary>
        public void WipeAllForReset()
        {
            if (disposed) return;
            try { if (saveTimer != null) saveTimer.Stop(); } catch { }
            try { if (displayTimer != null) displayTimer.Stop(); } catch { }
            if (hotkeys != null) { try { hotkeys.Dispose(); } catch { } hotkeys = null; }
            if (!previewOnly) RestoreOriginalsNow();
            try { displays.Dispose(); } catch { }
            disposed = true;
            Logger.Log("显示调节已释放资源，准备清除全部配置");
        }

        public void Shutdown()
        {
            if (disposed) return;
            try { if (saveTimer != null) saveTimer.Stop(); } catch { }
            try { if (displayTimer != null) displayTimer.Stop(); } catch { }
            if (!previewOnly)
            {
                SaveNowInternal(false);
                if (hotkeys != null) { try { hotkeys.Dispose(); } catch { } hotkeys = null; }
                if (settings.RestoreOnExit) RestoreOriginalsNow();
                Logger.Log("显示调节退出" + (settings.RestoreOnExit ? "，已还原原始伽马表" : "，保留当前伽马表"));
            }
            try { displays.Dispose(); } catch { }
            disposed = true;
        }

        public void Dispose()
        {
            Shutdown();
            try { if (saveTimer != null) saveTimer.Dispose(); } catch { }
            try { if (displayTimer != null) displayTimer.Dispose(); } catch { }
            saveTimer = null; displayTimer = null;
        }
    }
}

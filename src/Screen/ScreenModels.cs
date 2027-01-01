// 显示调节核心数据模型（集成自 GammaPal，适配 Pavise 的 .NET Framework 4 构建）
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Text;

namespace PaviseApp
{
    /// <summary>六项伽马参数的取值范围与默认值。</summary>
    internal static class ScreenLimits
    {
        public const int BrightnessMin = 0, BrightnessMax = 200;
        public const int ContrastMin = 0, ContrastMax = 200;
        public const int GammaMin = 30, GammaMax = 300;
        public const int ChannelMin = 0, ChannelMax = 200;
        public const int BrightStep = 5;
    }

    [DataContract]
    public sealed class ScreenAdjustment
    {
        [DataMember] public int Brightness { get; set; }
        [DataMember] public int Contrast { get; set; }
        [DataMember] public int GammaPercent { get; set; }
        [DataMember] public int Red { get; set; }
        [DataMember] public int Green { get; set; }
        [DataMember] public int Blue { get; set; }

        public ScreenAdjustment()
        {
            Brightness = 100; Contrast = 100; GammaPercent = 100;
            Red = 100; Green = 100; Blue = 100;
        }

        public static ScreenAdjustment Default { get { return new ScreenAdjustment(); } }

        public bool IsDefault
        {
            get
            {
                return Brightness == 100 && Contrast == 100 && GammaPercent == 100
                    && Red == 100 && Green == 100 && Blue == 100;
            }
        }

        public ScreenAdjustment Clone()
        {
            var a = new ScreenAdjustment();
            a.CopyFrom(this);
            return a;
        }

        public void CopyFrom(ScreenAdjustment other)
        {
            if (other == null) return;
            Brightness = other.Brightness; Contrast = other.Contrast;
            GammaPercent = other.GammaPercent; Red = other.Red; Green = other.Green; Blue = other.Blue;
            Normalize();
        }

        public void Normalize()
        {
            Brightness = Clamp(Brightness, ScreenLimits.BrightnessMin, ScreenLimits.BrightnessMax);
            Contrast = Clamp(Contrast, ScreenLimits.ContrastMin, ScreenLimits.ContrastMax);
            GammaPercent = Clamp(GammaPercent, ScreenLimits.GammaMin, ScreenLimits.GammaMax);
            Red = Clamp(Red, ScreenLimits.ChannelMin, ScreenLimits.ChannelMax);
            Green = Clamp(Green, ScreenLimits.ChannelMin, ScreenLimits.ChannelMax);
            Blue = Clamp(Blue, ScreenLimits.ChannelMin, ScreenLimits.ChannelMax);
        }

        public static int Clamp(int value, int min, int max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        public int Get(ScreenField field)
        {
            switch (field)
            {
                case ScreenField.Brightness: return Brightness;
                case ScreenField.Contrast: return Contrast;
                case ScreenField.Gamma: return GammaPercent;
                case ScreenField.Red: return Red;
                case ScreenField.Green: return Green;
                default: return Blue;
            }
        }

        public void Set(ScreenField field, int value)
        {
            switch (field)
            {
                case ScreenField.Brightness: Brightness = value; break;
                case ScreenField.Contrast: Contrast = value; break;
                case ScreenField.Gamma: GammaPercent = value; break;
                case ScreenField.Red: Red = value; break;
                case ScreenField.Green: Green = value; break;
                default: Blue = value; break;
            }
            Normalize();
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append("亮度 ").Append(Brightness).Append("% · 对比度 ").Append(Contrast).Append("%");
            sb.Append(" · 伽马 ").Append((GammaPercent / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(" · RGB ").Append(Red).Append('/').Append(Green).Append('/').Append(Blue);
            return sb.ToString();
        }
    }

    public enum ScreenField { Brightness = 0, Contrast = 1, Gamma = 2, Red = 3, Green = 4, Blue = 5 }

    [DataContract]
    public sealed class ScreenPreset
    {
        [DataMember] public string Name { get; set; }
        [DataMember] public ScreenAdjustment Adjust { get; set; }
        [DataMember] public uint HotkeyModifiers { get; set; }
        [DataMember] public uint HotkeyKey { get; set; }

        public ScreenPreset() { Name = ""; Adjust = new ScreenAdjustment(); }

        public bool HasHotkey
        {
            get { return HotkeyKey != 0 && ScreenHotkeyText.IsValid(HotkeyModifiers, HotkeyKey); }
        }

        public string HotkeyDisplay
        {
            get { return HasHotkey ? ScreenHotkeyText.Format(HotkeyModifiers, HotkeyKey) : ""; }
        }
    }

    [DataContract]
    public sealed class ScreenMonitorSetting
    {
        [DataMember] public string Device { get; set; }
        [DataMember] public ScreenAdjustment Adjust { get; set; }
        public ScreenMonitorSetting() { Device = ""; Adjust = new ScreenAdjustment(); }
    }

    [DataContract]
    public sealed class ScreenSettings
    {
        [DataMember] public int Version { get; set; }
        [DataMember] public bool ApplyOnStartup { get; set; }
        [DataMember] public bool RestoreOnExit { get; set; }
        [DataMember] public ScreenAdjustment LastAll { get; set; }
        [DataMember] public List<ScreenMonitorSetting> Monitors { get; set; }
        [DataMember] public List<ScreenPreset> Presets { get; set; }

        public ScreenSettings()
        {
            Version = 2;
            ApplyOnStartup = true; RestoreOnExit = true;
            LastAll = new ScreenAdjustment();
            Monitors = new List<ScreenMonitorSetting>();
            Presets = new List<ScreenPreset>();
        }

        public ScreenAdjustment GetMonitor(string device)
        {
            for (int i = 0; i < Monitors.Count; i++)
            {
                if (string.Equals(Monitors[i].Device, device, StringComparison.OrdinalIgnoreCase))
                    return Monitors[i].Adjust != null ? Monitors[i].Adjust : new ScreenAdjustment();
            }
            return new ScreenAdjustment();
        }

        public void SetMonitor(string device, ScreenAdjustment adjust)
        {
            for (int i = 0; i < Monitors.Count; i++)
            {
                if (string.Equals(Monitors[i].Device, device, StringComparison.OrdinalIgnoreCase))
                { Monitors[i].Adjust = adjust.Clone(); return; }
            }
            var m = new ScreenMonitorSetting();
            m.Device = device; m.Adjust = adjust.Clone();
            Monitors.Add(m);
        }

        public void Normalize()
        {
            if (LastAll == null) LastAll = new ScreenAdjustment();
            LastAll.Normalize();
            if (Monitors == null) Monitors = new List<ScreenMonitorSetting>();
            Monitors.RemoveAll(delegate(ScreenMonitorSetting m) { return m == null || string.IsNullOrEmpty(m.Device); });
            for (int i = 0; i < Monitors.Count; i++)
            {
                if (Monitors[i].Adjust == null) Monitors[i].Adjust = new ScreenAdjustment();
                Monitors[i].Adjust.Normalize();
            }
            if (Presets == null) Presets = new List<ScreenPreset>();
            Presets.RemoveAll(delegate(ScreenPreset p) { return p == null; });
            for (int i = 0; i < Presets.Count; i++)
            {
                ScreenPreset p = Presets[i];
                p.Name = (p.Name ?? "").Trim();
                if (p.Name.Length == 0) p.Name = "预设 " + (i + 1);
                if (p.Adjust == null) p.Adjust = new ScreenAdjustment();
                p.Adjust.Normalize();
                p.HotkeyModifiers &= ScreenHotkeyMasks.Mask;
                if (p.HotkeyKey == 0 || !ScreenHotkeyText.IsValid(p.HotkeyModifiers, p.HotkeyKey))
                { p.HotkeyKey = 0; p.HotkeyModifiers = 0; }
            }
            Version = 2;
        }
    }
}

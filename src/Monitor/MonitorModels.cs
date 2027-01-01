// 性能监视数据模型、指标目录与设置
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace PaviseApp
{
    public enum MetricField
    {
        Cpu = 0,
        Gpu = 1,
        CurrentFps = 2,
        AvgFps = 3,
        OnePercentLow = 4,
        PointOnePercentLow = 5,
        FrameTimeMs = 6,
        MemoryMb = 7
    }

    internal static class MonitorFieldCatalog
    {
        public static readonly MetricField[] All = new MetricField[]
        {
            MetricField.Cpu, MetricField.Gpu, MetricField.CurrentFps, MetricField.AvgFps,
            MetricField.OnePercentLow, MetricField.PointOnePercentLow, MetricField.FrameTimeMs, MetricField.MemoryMb
        };

        public static List<MetricField> DefaultFields()
        {
            return new List<MetricField> { MetricField.Cpu, MetricField.Gpu, MetricField.CurrentFps, MetricField.OnePercentLow };
        }

        public static string Name(MetricField field)
        {
            switch (field)
            {
                case MetricField.Cpu: return "CPU 使用率";
                case MetricField.Gpu: return "GPU 使用率";
                case MetricField.CurrentFps: return "当前帧率";
                case MetricField.AvgFps: return "平均帧率";
                case MetricField.OnePercentLow: return "1% Low 帧";
                case MetricField.PointOnePercentLow: return "0.1% Low 帧";
                case MetricField.FrameTimeMs: return "平均帧时间";
                case MetricField.MemoryMb: return "内存占用";
                default: return field.ToString();
            }
        }

        public static string CompactLabel(MetricField field)
        {
            switch (field)
            {
                case MetricField.Cpu: return "CPU";
                case MetricField.Gpu: return "GPU";
                case MetricField.CurrentFps: return "FPS";
                case MetricField.AvgFps: return "平均";
                case MetricField.OnePercentLow: return "1% Low";
                case MetricField.PointOnePercentLow: return "0.1% Low";
                case MetricField.FrameTimeMs: return "帧时间";
                case MetricField.MemoryMb: return "内存";
                default: return field.ToString();
            }
        }

        public static string Explain(MetricField field)
        {
            switch (field)
            {
                case MetricField.Cpu: return "该软件及其子进程的 CPU 时间增量，按整机逻辑处理器归一化，100% 等价于占满所有核心。";
                case MetricField.Gpu: return "该软件及其子进程的 GPU 引擎利用率汇总后截断到 100%；需系统提供 GPU Engine 计数器。";
                case MetricField.CurrentFps: return "按 PresentMon 的呈现时间戳，取最近 1 秒画面呈现窗口内的帧间隔换算；超过 5 秒没有新帧时显示 —。";
                case MetricField.AvgFps: return "本次运行以来已采集帧的平均帧率（1000 ÷ 平均帧时间）。";
                case MetricField.OnePercentLow: return "本次运行以来最慢的 1% 帧的平均帧时间换算为 FPS。";
                case MetricField.PointOnePercentLow: return "本次运行以来最慢的 0.1% 帧的平均帧时间换算为 FPS。";
                case MetricField.FrameTimeMs: return "本次运行以来的平均帧时间（毫秒）。";
                case MetricField.MemoryMb: return "该软件及子进程当前工作集合计。";
                default: return "";
            }
        }

        public static bool IsValid(int value)
        {
            return value >= (int)MetricField.Cpu && value <= (int)MetricField.MemoryMb;
        }

        public static bool IsAvailable(MetricField field, MonitorFrameSnapshot s)
        {
            if (s == null || !s.Running) return false;
            switch (field)
            {
                case MetricField.Cpu: return s.CpuPercent.HasValue;
                case MetricField.Gpu: return s.GpuPercent.HasValue;
                case MetricField.CurrentFps: return s.FpsAvailable && s.CurrentFps.HasValue;
                case MetricField.AvgFps: return s.FpsAvailable && s.AvgFps.HasValue;
                case MetricField.OnePercentLow: return s.FpsAvailable && s.OnePercentLow.HasValue;
                case MetricField.PointOnePercentLow: return s.FpsAvailable && s.PointOnePercentLow.HasValue;
                case MetricField.FrameTimeMs: return s.FpsAvailable && s.FrameTimeMs.HasValue;
                case MetricField.MemoryMb: return s.MemoryMb.HasValue;
                default: return false;
            }
        }

        public static double? Value(MetricField field, MonitorFrameSnapshot s)
        {
            if (s == null) return null;
            switch (field)
            {
                case MetricField.Cpu: return s.CpuPercent;
                case MetricField.Gpu: return s.GpuPercent;
                case MetricField.CurrentFps: return s.CurrentFps;
                case MetricField.AvgFps: return s.AvgFps;
                case MetricField.OnePercentLow: return s.OnePercentLow;
                case MetricField.PointOnePercentLow: return s.PointOnePercentLow;
                case MetricField.FrameTimeMs: return s.FrameTimeMs;
                case MetricField.MemoryMb: return s.MemoryMb;
                default: return null;
            }
        }

        public static string FormatValue(MetricField field, double? value)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return "—";
            double v = value.Value;
            switch (field)
            {
                case MetricField.Cpu:
                case MetricField.Gpu:
                    return v.ToString("0.0", CultureInfo.InvariantCulture) + "%";
                case MetricField.CurrentFps:
                    return v.ToString("0", CultureInfo.InvariantCulture);
                case MetricField.AvgFps:
                case MetricField.OnePercentLow:
                case MetricField.PointOnePercentLow:
                    return v.ToString("0.0", CultureInfo.InvariantCulture);
                case MetricField.FrameTimeMs:
                    return v.ToString("0.00", CultureInfo.InvariantCulture) + " ms";
                case MetricField.MemoryMb:
                    return v >= 1024.0
                        ? (v / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
                        : v.ToString("0", CultureInfo.InvariantCulture) + " MB";
                default:
                    return v.ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        public static string RowText(MetricField field, MonitorFrameSnapshot s)
        {
            string label = CompactLabel(field);
            if (!IsAvailable(field, s)) return label + " —";
            return label + " " + FormatValue(field, Value(field, s));
        }

        public static string BuildRowLine(IList<MetricField> fields, MonitorFrameSnapshot s)
        {
            if (fields == null || fields.Count == 0) return "";
            var parts = new List<string>();
            for (int i = 0; i < fields.Count; i++) parts.Add(RowText(fields[i], s));
            return string.Join("   ", parts.ToArray());
        }
    }

    [DataContract]
    public sealed class MonitorEntry
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public string Path { get; set; }
        [DataMember] public bool ExcludeChildren { get; set; }

        public MonitorEntry() { Id = ""; Name = ""; Path = ""; ExcludeChildren = false; }
        public bool IncludeChildren { get { return !ExcludeChildren; } }
    }

    [DataContract]
    public sealed class MonitorSettings
    {
        [DataMember] public int Version { get; set; }
        [DataMember] public List<MonitorEntry> Entries { get; set; }
        [DataMember] public List<int> Fields { get; set; }
        [DataMember] public bool ShowOnlyRunning { get; set; }
        [DataMember] public bool DisableHud { get; set; }
        [DataMember] public int HudCorner { get; set; }
        [DataMember] public int HudColumns { get; set; }
        [DataMember] public int HudFontSize { get; set; }
        [DataMember] public int HudOpacityPercent { get; set; }
        [DataMember] public int HudOffsetX { get; set; }
        [DataMember] public int HudOffsetY { get; set; }
        [DataMember] public int HudTextColor { get; set; }

        public const int DefaultHudTextColor = unchecked((int)0xFFF6F8FC);

        public static int NormalizeHudTextColor(int color)
        {
            if (color == 0) return DefaultHudTextColor;
            return color | unchecked((int)0xFF000000);
        }

        public MonitorSettings()
        {
            Version = 2;
            Entries = new List<MonitorEntry>();
            Fields = new List<int>();
            ShowOnlyRunning = true;
            DisableHud = false; HudCorner = 1; HudColumns = 2; HudFontSize = 1; HudOpacityPercent = 82; HudOffsetX = 18; HudOffsetY = 18;
            HudTextColor = DefaultHudTextColor;
            foreach (MetricField f in MonitorFieldCatalog.DefaultFields()) Fields.Add((int)f);
        }

        public List<MetricField> GetFields()
        {
            var list = new List<MetricField>();
            if (Fields == null) return list;
            var seen = new HashSet<int>();
            for (int i = 0; i < Fields.Count; i++)
            {
                int v = Fields[i];
                if (!MonitorFieldCatalog.IsValid(v) || !seen.Add(v)) continue;
                list.Add((MetricField)v);
            }
            return list;
        }

        public void SetFields(IEnumerable<MetricField> fields)
        {
            Fields = new List<int>();
            if (fields == null) return;
            var seen = new HashSet<int>();
            foreach (MetricField f in fields)
            {
                if (MonitorFieldCatalog.IsValid((int)f) && seen.Add((int)f)) Fields.Add((int)f);
            }
        }

        public void Normalize()
        {
            // v1 没有悬浮窗字段：升级时默认开启、右上角、两列、中等字号、82% 不透明度、18px 边距。
            if (Version < 2)
            {
                DisableHud = false; HudCorner = 1; HudColumns = 2; HudFontSize = 1;
                HudOpacityPercent = 82; HudOffsetX = 18; HudOffsetY = 18;
                HudTextColor = DefaultHudTextColor;
            }
            Version = 2;
            if (Entries == null) Entries = new List<MonitorEntry>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cleaned = new List<MonitorEntry>();
            for (int i = 0; i < Entries.Count; i++)
            {
                MonitorEntry e = Entries[i];
                if (e == null || string.IsNullOrEmpty(e.Path)) continue;
                string path;
                try { path = System.IO.Path.GetFullPath(e.Path.Trim()); } catch { continue; }
                if (seenPaths.Contains(path)) continue;
                if (string.IsNullOrEmpty(e.Id) || !seenIds.Add(e.Id))
                {
                    e.Id = Guid.NewGuid().ToString("N");
                    seenIds.Add(e.Id);
                }
                e.Path = path;
                if (string.IsNullOrEmpty(e.Name))
                {
                    try { e.Name = System.IO.Path.GetFileNameWithoutExtension(path); } catch { e.Name = path; }
                }
                e.Name = e.Name.Trim();
                seenPaths.Add(path);
                cleaned.Add(e);
                if (cleaned.Count >= 48) break;
            }
            Entries = cleaned;
            var fields = GetFields();
            if (fields.Count == 0) fields = MonitorFieldCatalog.DefaultFields();
            SetFields(fields);
            if (HudCorner < 0 || HudCorner > 3) HudCorner = 1;
            if (HudColumns != 1 && HudColumns != 2) HudColumns = 2;
            if (HudFontSize < 0 || HudFontSize > 2) HudFontSize = 1;
            if (HudOpacityPercent < 35) HudOpacityPercent = 35; else if (HudOpacityPercent > 100) HudOpacityPercent = 100;
            if (HudOffsetX < 0) HudOffsetX = 0; else if (HudOffsetX > 200) HudOffsetX = 200;
            if (HudOffsetY < 0) HudOffsetY = 0; else if (HudOffsetY > 200) HudOffsetY = 200;
            HudTextColor = NormalizeHudTextColor(HudTextColor);
        }
    }

    internal sealed class MonitorHudOptions
    {
        public bool Enabled;
        public int Corner, Columns, FontSize, OpacityPercent, OffsetX, OffsetY;
        public int TextColor;
        public MonitorHudOptions()
        {
            Enabled = true; Corner = 1; Columns = 2; FontSize = 1; OpacityPercent = 82; OffsetX = 18; OffsetY = 18;
            TextColor = MonitorSettings.DefaultHudTextColor;
        }
    }

    public sealed class MonitorFrameSnapshot
    {
        public string TargetId;
        public string DisplayName;
        public bool Running;
        public int ProcessCount;
        public double? CpuPercent;
        public double? GpuPercent;
        public double? MemoryMb;
        public bool FpsAvailable;
        public double? CurrentFps;
        public double? AvgFps;
        public double? OnePercentLow;
        public double? PointOnePercentLow;
        public double? FrameTimeMs;
        public long Frames;
        public string FrameSource;

        public MonitorFrameSnapshot()
        {
            TargetId = ""; DisplayName = ""; FrameSource = "";
        }
    }

    internal static class MonitorStore
    {
        public static MonitorSettings Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return new MonitorSettings();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var serializer = new DataContractJsonSerializer(typeof(MonitorSettings));
                    var settings = serializer.ReadObject(fs) as MonitorSettings;
                    if (settings == null) return new MonitorSettings();
                    settings.Normalize();
                    return settings;
                }
            }
            catch (Exception ex)
            {
                Logger.LogFailure("性能监视设置读取失败，已回退默认值", ex);
                return new MonitorSettings();
            }
        }

        public static bool Save(string path, MonitorSettings settings)
        {
            if (settings == null || string.IsNullOrEmpty(path)) return false;
            string tmp = path + ".tmp";
            try
            {
                settings.Normalize();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                byte[] bytes;
                using (var ms = new MemoryStream())
                {
                    var serializer = new DataContractJsonSerializer(typeof(MonitorSettings));
                    serializer.WriteObject(ms, settings);
                    bytes = ms.ToArray();
                }
                File.WriteAllBytes(tmp, bytes);
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                Logger.LogFailure("性能监视设置写入失败", ex);
                return false;
            }
        }
    }
}

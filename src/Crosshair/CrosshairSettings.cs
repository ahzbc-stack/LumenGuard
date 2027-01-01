// 准星设置、配置读写与绘制
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Forms;

namespace PaviseApp
{
    [DataContract]
    internal sealed class CrosshairSettings
    {
        [DataMember] public int Style { get; set; }
        [DataMember] public int CrosshairColor { get; set; }
        [DataMember] public int Size { get; set; }
        [DataMember] public int Thickness { get; set; }
        [DataMember] public int OpacityPercent { get; set; }
        [DataMember] public int OffsetX { get; set; }
        [DataMember] public int OffsetY { get; set; }
        [DataMember] public uint HotkeyModifiers { get; set; }
        [DataMember] public uint HotkeyKey { get; set; }

        public const int StyleCross = 0, StyleDot = 1;
        public const int DefaultCrosshairColor = unchecked((int)0xFF00FF66);
        public const int MaxOffset = 4000;
        public const uint DefaultHotkeyModifiers = ScreenHotkeyMasks.Control | ScreenHotkeyMasks.Alt;
        public const uint DefaultHotkeyKey = 0x58;

        public CrosshairSettings() { Reset(); }

        public void Reset()
        {
            Style = StyleCross;
            CrosshairColor = DefaultCrosshairColor;
            Size = 12;
            Thickness = 2;
            OpacityPercent = 85;
            OffsetX = 0; OffsetY = 0;
            HotkeyModifiers = DefaultHotkeyModifiers;
            HotkeyKey = DefaultHotkeyKey;
        }

        public void Normalize()
        {
            if (Style != StyleDot) Style = StyleCross;
            if (CrosshairColor == 0) CrosshairColor = DefaultCrosshairColor;
            CrosshairColor |= unchecked((int)0xFF000000);
            if (Size < 2) Size = 2; else if (Size > 200) Size = 200;
            if (Thickness < 1) Thickness = 1; else if (Thickness > 20) Thickness = 20;
            if (Thickness > Size) Thickness = Size;
            if (OpacityPercent < 10) OpacityPercent = 10; else if (OpacityPercent > 100) OpacityPercent = 100;
            if (OffsetX < -MaxOffset) OffsetX = -MaxOffset; else if (OffsetX > MaxOffset) OffsetX = MaxOffset;
            if (OffsetY < -MaxOffset) OffsetY = -MaxOffset; else if (OffsetY > MaxOffset) OffsetY = MaxOffset;
            uint mods = HotkeyModifiers & ScreenHotkeyMasks.Mask;
            if (!ScreenHotkeyText.IsValid(mods, HotkeyKey))
            {
                HotkeyModifiers = DefaultHotkeyModifiers;
                HotkeyKey = DefaultHotkeyKey;
            }
            else HotkeyModifiers = mods;
        }

        public CrosshairSettings Clone()
        {
            var copy = new CrosshairSettings();
            copy.Style = Style; copy.CrosshairColor = CrosshairColor;
            copy.Size = Size; copy.Thickness = Thickness; copy.OpacityPercent = OpacityPercent;
            copy.OffsetX = OffsetX; copy.OffsetY = OffsetY;
            copy.HotkeyModifiers = HotkeyModifiers; copy.HotkeyKey = HotkeyKey;
            return copy;
        }
    }

    internal static class CrosshairStore
    {
        public static CrosshairSettings Load(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new CrosshairSettings();
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var serializer = new DataContractJsonSerializer(typeof(CrosshairSettings));
                    CrosshairSettings settings = serializer.ReadObject(stream) as CrosshairSettings;
                    if (settings == null) return new CrosshairSettings();
                    settings.Normalize();
                    return settings;
                }
            }
            catch (Exception ex)
            {
                Logger.LogFailure("准星设置读取失败，已回退默认值", ex);
                return new CrosshairSettings();
            }
        }

        public static bool Save(string path, CrosshairSettings settings)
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
                    var serializer = new DataContractJsonSerializer(typeof(CrosshairSettings));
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
                Logger.LogFailure("准星设置写入失败", ex);
                return false;
            }
        }
    }

    internal static class CrosshairRenderer
    {
        public static Bitmap Render(CrosshairSettings source)
        {
            CrosshairSettings settings = source == null ? new CrosshairSettings() : source.Clone();
            settings.Normalize();
            int n = settings.Size;
            var bmp = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                Color baseColor = Color.FromArgb(settings.CrosshairColor);
                int alpha = settings.OpacityPercent * 255 / 100;
                Color ink = Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);
                if (settings.Style == CrosshairSettings.StyleDot)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var brush = new SolidBrush(ink))
                        g.FillEllipse(brush, 0, 0, n - 1, n - 1);
                }
                else
                {
                    int t = Math.Min(settings.Thickness, n);
                    int off = (n - t) / 2;
                    using (var brush = new SolidBrush(ink))
                    {
                        g.FillRectangle(brush, 0, off, n, t);
                        g.FillRectangle(brush, off, 0, t, n);
                    }
                }
            }
            return bmp;
        }
    }

    internal static class CrosshairGeometry
    {
        public static Rectangle ComputeBounds(CrosshairSettings settings, Rectangle primary, Rectangle virtualScreen)
        {
            CrosshairSettings s = settings == null ? new CrosshairSettings() : settings.Clone();
            s.Normalize();
            int size = s.Size;
            int cx = primary.Left + primary.Width / 2 + s.OffsetX;
            int cy = primary.Top + primary.Height / 2 + s.OffsetY;
            int x = Math.Max(virtualScreen.Left, Math.Min(cx - size / 2, virtualScreen.Right - size));
            int y = Math.Max(virtualScreen.Top, Math.Min(cy - size / 2, virtualScreen.Bottom - size));
            return new Rectangle(x, y, size, size);
        }

        public static Rectangle CurrentBounds(CrosshairSettings settings)
        {
            Rectangle primary = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.Bounds : new Rectangle(0, 0, 1920, 1080);
            return ComputeBounds(settings, primary, SystemInformation.VirtualScreen);
        }
    }
}

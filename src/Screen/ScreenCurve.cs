// 伽马曲线数学（与 GammaPal 相同的处理顺序）
using System;

namespace PaviseApp
{
    internal static class ScreenCurve
    {
        public const int RampSize = 256;
        public const int RampLength = RampSize * 3;

        public static ushort[] Identity()
        {
            var ramp = new ushort[RampLength];
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < RampSize; i++)
                    ramp[c * RampSize + i] = (ushort)(i * 257);
            return ramp;
        }

        public static ushort[] Build(ScreenAdjustment adjustment)
        {
            if (adjustment == null) return Identity();
            ScreenAdjustment adj = adjustment.Clone();
            adj.Normalize();
            double gamma = adj.GammaPercent / 100.0;
            double contrast = adj.Contrast / 100.0;
            double brightness = adj.Brightness / 100.0;
            double[] gains = new double[] { adj.Red / 100.0, adj.Green / 100.0, adj.Blue / 100.0 };
            var ramp = new ushort[RampLength];
            for (int c = 0; c < 3; c++)
            {
                for (int i = 0; i < RampSize; i++)
                {
                    double x = i / 255.0;
                    double y = Math.Pow(x, 1.0 / gamma);
                    y = (y - 0.5) * contrast + 0.5;
                    if (y < 0.0) y = 0.0; else if (y > 1.0) y = 1.0;
                    y = y * brightness * gains[c];
                    if (y < 0.0) y = 0.0; else if (y > 1.0) y = 1.0;
                    ramp[c * RampSize + i] = (ushort)Math.Round(y * 65535.0);
                }
            }
            return ramp;
        }
    }
}

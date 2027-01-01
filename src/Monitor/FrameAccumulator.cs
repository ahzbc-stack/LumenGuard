// 帧率、Low 帧与帧时间统计（按已添加软件聚合，不保存其他进程数据）
using System;
using System.Collections.Generic;

namespace PaviseApp
{
    internal sealed class FrameStats
    {
        public double? CurrentFps;
        public double? AvgFps;
        public double? OnePercentLow;
        public double? PointOnePercentLow;
        public double? FrameTimeMs;
        public long Frames;
        public bool HasData { get { return Frames > 0 && FrameTimeMs.HasValue; } }
    }

    internal sealed class FrameAccumulator
    {
        public const int MaxSessionSamples = 120000;
        private readonly object sync = new object();
        private List<float> session = new List<float>();
        private readonly List<double> recentTimes = new List<double>();
        private double firstFrameTime = -1.0;
        private double lastFrameTime = -1.0;
        private long totalFrames;

        public int SampleCount { get { lock (sync) return session.Count; } }

        public void Reset()
        {
            lock (sync)
            {
                session = new List<float>();
                recentTimes.Clear();
                firstFrameTime = -1.0;
                lastFrameTime = -1.0;
                totalFrames = 0;
            }
        }

        public void Add(double nowSeconds, double frameMs)
        {
            if (double.IsNaN(frameMs) || double.IsInfinity(frameMs) || frameMs <= 0.0 || frameMs > 60000.0) return;
            lock (sync)
            {
                if (session.Count >= MaxSessionSamples)
                {
                    int kept = (session.Count + 1) / 2;
                    for (int i = 0; i < kept; i++) session[i] = session[i * 2];
                    session.RemoveRange(kept, session.Count - kept);
                }
                session.Add((float)frameMs);
                totalFrames++;
                if (firstFrameTime < 0.0) firstFrameTime = nowSeconds;
                lastFrameTime = nowSeconds;
                recentTimes.Add(nowSeconds);
                int cut = 0;
                double cutoff = nowSeconds - 3.0;
                while (cut < recentTimes.Count && recentTimes[cut] < cutoff) cut++;
                if (cut > 0) recentTimes.RemoveRange(0, cut);
            }
        }

        /// <summary>计算当前帧率（最近 1 秒）、平均帧率、1% / 0.1% Low 与平均帧时间。</summary>
        public FrameStats Compute(double nowSeconds)
        {
            lock (sync)
            {
                var stats = new FrameStats();
                int n = session.Count;
                if (n == 0) return stats;
                double sum = 0.0;
                for (int i = 0; i < n; i++) sum += session[i];
                double avgMs = sum / n;
                stats.Frames = totalFrames;
                stats.FrameTimeMs = avgMs;
                stats.AvgFps = avgMs > 0.0 ? 1000.0 / avgMs : (double?)null;

                int recent = 0;
                double cutoff = nowSeconds - 1.0;
                for (int i = 0; i < recentTimes.Count; i++) if (recentTimes[i] >= cutoff) recent++;
                if (recent > 0 && lastFrameTime >= 0.0 && nowSeconds - lastFrameTime <= 1.2)
                {
                    double span = nowSeconds - firstFrameTime;
                    if (span < 0.25) span = 0.25; else if (span > 1.0) span = 1.0;
                    stats.CurrentFps = recent / span;
                }

                float[] sorted = session.ToArray();
                Array.Sort(sorted);
                int k1 = (int)Math.Ceiling(n * 0.01); if (k1 < 1) k1 = 1; if (k1 > n) k1 = n;
                int k01 = (int)Math.Ceiling(n * 0.001); if (k01 < 1) k01 = 1; if (k01 > k1) k01 = k1;
                double sum1 = 0.0, sum01 = 0.0;
                for (int i = n - k1; i < n; i++) sum1 += sorted[i];
                for (int i = n - k01; i < n; i++) sum01 += sorted[i];
                double low1 = sum1 / k1;
                double low01 = sum01 / k01;
                stats.OnePercentLow = low1 > 0.0 ? 1000.0 / low1 : (double?)null;
                stats.PointOnePercentLow = low01 > 0.0 ? 1000.0 / low01 : (double?)null;
                return stats;
            }
        }
    }
}

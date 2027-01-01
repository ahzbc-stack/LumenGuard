// PresentMon 1.10 控制台采集：只订阅已添加软件名的帧事件，并把帧时间交给监控服务
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PaviseApp
{
    internal static class PresentMonLocator
    {
        public static string Find()
        {
            var candidates = new List<string>();
            string env = Environment.GetEnvironmentVariable("LUMENGUARD_PRESENTMON");
            if (!string.IsNullOrEmpty(env)) candidates.Add(env);
            string exeDir = null;
            try { exeDir = Path.GetDirectoryName(Application.ExecutablePath); } catch { }
            if (!string.IsNullOrEmpty(exeDir))
            {
                candidates.Add(Path.Combine(exeDir, "tools", "PresentMon.exe"));
                candidates.Add(Path.Combine(exeDir, "tools", "PresentMon_x64.exe"));
                candidates.Add(Path.Combine(exeDir, "PresentMon.exe"));
                candidates.Add(Path.Combine(exeDir, "PresentMon_x64.exe"));
            }
            for (int i = 0; i < candidates.Count; i++)
            {
                try { if (File.Exists(candidates[i])) return Path.GetFullPath(candidates[i]); } catch { }
            }
            return null;
        }
    }

    internal sealed class PresentMonSource : IDisposable
    {
        private const string SessionName = "LumenGuardFrames";
        private readonly object parseSync = new object();
        private readonly Action<int, double, double> onFrame;
        private readonly Action<string> onDiagnostic;
        private readonly Dictionary<int, double> lastTimeByPid = new Dictionary<int, double>();
        private Process process;
        private Thread outThread, errThread;
        private string helperPath;
        private string signature = "";
        private volatile bool stopping;
        private bool headerParsed;
        private int pidIndex = -1, frameIndex = -1, displayIndex = -1, timeIndex = -1, droppedIndex = -1;
        private long frameCount;
        private string lastError = "";
        private int disposed;

        public PresentMonSource(Action<int, double, double> onFrame, Action<string> onDiagnostic)
        {
            this.onFrame = onFrame;
            this.onDiagnostic = onDiagnostic;
        }

        public bool HasHeader { get { lock (parseSync) return headerParsed; } }
        public long FrameCount { get { lock (parseSync) return frameCount; } }
        public string LastError { get { lock (parseSync) return lastError; } }
        public string Signature { get { return signature; } }
        public string HelperPath { get { return helperPath; } }
        public bool IsRunning
        {
            get
            {
                try { return process != null && !process.HasExited; } catch { return false; }
            }
        }

        public bool Start(string helper, IList<string> exeNames)
        {
            if (disposed != 0 || string.IsNullOrEmpty(helper) || exeNames == null || exeNames.Count == 0) return false;
            Stop(false);
            lock (parseSync)
            {
                headerParsed = false; pidIndex = frameIndex = displayIndex = timeIndex = droppedIndex = -1;
                frameCount = 0; lastError = ""; lastTimeByPid.Clear();
            }
            stopping = false;
            helperPath = helper;
            signature = MakeSignature(exeNames);
            try
            {
                var psi = new ProcessStartInfo(helper, BuildArguments(exeNames));
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.ASCII; psi.StandardErrorEncoding = Encoding.UTF8;
                var p = new Process(); p.StartInfo = psi; p.EnableRaisingEvents = true;
                p.Exited += OnExited;
                p.Start();
                process = p;
                Process started = p;
                var ot = new Thread(delegate() { try { string line; while ((line = started.StandardOutput.ReadLine()) != null) IngestLine(line); } catch { } });
                var et = new Thread(delegate() { try { string line; while ((line = started.StandardError.ReadLine()) != null) OnErrorLine(line); } catch { } });
                ot.IsBackground = true; et.IsBackground = true;
                outThread = ot; errThread = et; ot.Start(); et.Start();
                return true;
            }
            catch (Exception ex)
            {
                lock (parseSync) lastError = "PresentMon 启动失败：" + ex.Message;
                Notify(lastError);
                Stop(false);
                return false;
            }
        }

        private static string MakeSignature(IList<string> names)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < names.Count; i++)
            {
                string n = (names[i] ?? "").Trim();
                if (n.Length > 0 && seen.Add(n)) list.Add(n.ToLowerInvariant());
            }
            list.Sort(StringComparer.Ordinal);
            return string.Join("|", list.ToArray());
        }

        private static string BuildArguments(IList<string> exeNames)
        {
            var sb = new StringBuilder();
            sb.Append("-output_stdout -no_top -stop_existing_session -session_name \"");
            sb.Append(SessionName).Append("\"");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < exeNames.Count; i++)
            {
                string n = (exeNames[i] ?? "").Trim();
                if (n.Length == 0 || !seen.Add(n)) continue;
                sb.Append(" -process_name \"").Append(n.Replace("\"", "")).Append('"');
            }
            return sb.ToString();
        }

        private static string Quote(string value) { return "\"" + (value ?? "").Replace("\"", "") + "\""; }

        private void OnErrorLine(string data)
        {
            if (string.IsNullOrEmpty(data)) return;
            string line = data.Trim();
            if (line.Length == 0) return;
            string low = line.ToLowerInvariant();
            if (low.IndexOf("error") >= 0 || low.IndexOf("failed") >= 0 || low.IndexOf("denied") >= 0)
            {
                lock (parseSync) lastError = line.Length > 240 ? line.Substring(0, 240) : line;
                Notify(lastError);
            }
        }

        private void OnExited(object sender, EventArgs e)
        {
            if (stopping || disposed != 0) return;
            string error;
            lock (parseSync) error = lastError;
            if (error.Length == 0) error = "PresentMon 已退出";
            Notify(error);
        }

        private void Notify(string message)
        {
            Action<string> h = onDiagnostic;
            if (h != null) { try { h(message); } catch { } }
        }

        /// <summary>解析一行 PresentMon CSV；也供自测直接注入文本行。</summary>
        internal void IngestLine(string rawLine)
        {
            if (string.IsNullOrEmpty(rawLine)) return;
            string line = rawLine.TrimEnd('\r', '\n');
            if (line.Length == 0) return;
            lock (parseSync)
            {
                if (!headerParsed)
                {
                    if (TryParseHeader(line)) headerParsed = true;
                    return;
                }
                List<string> f = SplitCsv(line);
                if (pidIndex < 0 || f.Count <= pidIndex) return;
                int pid;
                if (!int.TryParse(f[pidIndex].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid) || pid <= 0) return;
                if (droppedIndex >= 0 && droppedIndex < f.Count)
                {
                    string d = f[droppedIndex].Trim();
                    if (d == "1" || string.Equals(d, "true", StringComparison.OrdinalIgnoreCase)) return;
                }
                double ms = 0.0, presentTime = double.NaN;
                if (timeIndex >= 0 && timeIndex < f.Count)
                    double.TryParse(f[timeIndex].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out presentTime);
                bool hasTs = !double.IsNaN(presentTime);
                if (!TryMs(f, frameIndex, out ms))
                {
                    if (!TryMs(f, displayIndex, out ms))
                    {
                        double prev;
                        if (hasTs && lastTimeByPid.TryGetValue(pid, out prev) && presentTime > prev)
                            ms = (presentTime - prev) * 1000.0;
                        else ms = 0.0;
                    }
                }
                if (hasTs)
                {
                    lastTimeByPid[pid] = presentTime;
                    if (lastTimeByPid.Count > 2048) lastTimeByPid.Clear();
                }
                if (ms <= 0.0 || ms > 60000.0 || double.IsNaN(ms) || double.IsInfinity(ms)) return;
                frameCount++;
                Action<int, double, double> h = onFrame;
                if (h != null) { try { h(pid, ms, hasTs ? presentTime : double.NaN); } catch { } }
            }
        }

        private static bool TryMs(List<string> fields, int index, out double ms)
        {
            ms = 0.0;
            if (index < 0 || index >= fields.Count) return false;
            if (!double.TryParse(fields[index].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ms)) return false;
            return ms > 0.0;
        }

        private bool TryParseHeader(string line)
        {
            List<string> cols = SplitCsv(line);
            if (cols.Count < 3) return false;
            int p = -1, f = -1, d = -1, t = -1, dr = -1;
            for (int i = 0; i < cols.Count; i++)
            {
                string n = NormalizeHeader(cols[i]);
                if (n == "processid") p = i;
                else if (n == "msbetweenpresents" || n == "frametime" || n == "frametimems") f = i;
                else if (n == "msbetweendisplaychange") d = i;
                else if (n == "timeinseconds" || n == "timeinsecond") t = i;
                else if (n == "dropped") dr = i;
            }
            if (p < 0 || (f < 0 && d < 0 && t < 0)) return false;
            pidIndex = p; frameIndex = f; displayIndex = d; timeIndex = t; droppedIndex = dr;
            return true;
        }

        private static string NormalizeHeader(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        internal static List<string> SplitCsv(string line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else quoted = false;
                    }
                    else sb.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { list.Add(sb.ToString()); sb.Length = 0; }
                else sb.Append(c);
            }
            list.Add(sb.ToString());
            return list;
        }

        public void Stop(bool terminateSession)
        {
            Process p = process; process = null;
            stopping = true;
            if (p != null)
            {
                try { if (!p.HasExited) { p.Kill(); p.WaitForExit(1500); } } catch { }
                try { p.Exited -= OnExited; } catch { }
                try { if (outThread != null) outThread.Join(600); if (errThread != null) errThread.Join(600); } catch { }
                outThread = null; errThread = null;
                try { p.Dispose(); } catch { }
            }
            if (terminateSession && !string.IsNullOrEmpty(helperPath)) TerminateExisting(helperPath);
        }

        private static void TerminateExisting(string helper)
        {
            try
            {
                var psi = new ProcessStartInfo(helper, "-terminate_existing -session_name \"" + SessionName + "\"");
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                using (var p = Process.Start(psi))
                {
                    if (p != null) { if (!p.WaitForExit(2000)) { try { p.Kill(); } catch { } } }
                }
            }
            catch { }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Stop(true);
        }
    }
}

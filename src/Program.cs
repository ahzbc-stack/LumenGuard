// 文件用途 启动程序并处理单实例 自愈和命令行入口

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PaviseApp
{
    internal static class App
    {
        public const string DisplayName = "LUMENGUARD";
        public const string Version = "1.11.6";
        public const string EditionName = "LumenGuard 集成版";
        public static string VersionTag { get { return "v" + Version; } }
    }

    internal static class Program
    {
        private const string PendingPanelKey = "ShowPanelOnNextStart";
        private const string MutexName = "Global\\LumenGuard_SingleInstance";
        private const string ShowEventName = "Global\\LumenGuard_ShowPanel";
        private const string ExitEventName = "Global\\LumenGuard_Exit";
        private const string LegacyExitEventName = "Global\\Pavise_Exit";
        internal const int TrayTipIdleMs = 1500;
        internal const int TrayTipInGameMs = 6000;

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length >= 2 && string.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
            {
                // 第三个参数仅用于自测时隔离更新工作目录，正常自动更新不会传入。
                if (args.Length >= 3) UpdateInstaller.OverrideWorkspaceForTests(args[2]);
                Environment.ExitCode = UpdateInstaller.RunApply(args[1]);
                return;
            }

#if PAVISE_SELFTEST
            if (SelfTests.TryHandleRuntimeMode(args)) return;
#endif

            if (args.Length > 0 && args[0] == "--update-selftest")
            {
                Environment.ExitCode = UpdateSelfTest.RunStandalone(args.Length > 1 ? args[1] : null);
                return;
            }

#if PAVISE_UPDATE_E2E
            if (args.Length >= 5 && args[0] == "--update-e2e-install")
            {
                UpdateInstaller.OverrideWorkspaceForTests(args[4]);
                var e2eInfo = new UpdateInfo();
                e2eInfo.Ok = true; e2eInfo.Newer = true; e2eInfo.Latest = args[3];
                e2eInfo.DownloadUrl = "https://github.com/OWNER/LumenGuard/releases/download/" + args[3] + "/LumenGuard-win64.zip";
                e2eInfo.Sha256 = new string('a', 64);
                string e2eError;
                if (!UpdatePackage.Stage(args[2], args[3], args[1], out e2eError)
                    || !UpdateInstaller.StartInstall(e2eInfo, args[2], args[1], out e2eError))
                {
                    try { Directory.CreateDirectory(args[4]); File.WriteAllText(Path.Combine(args[4], "e2e-error.txt"), e2eError ?? "unknown"); } catch { }
                    Environment.ExitCode = 1;
                }
                return;
            }
#endif

            if (args.Length > 0 && args[0] == "--screen-selftest")
            {
                Environment.ExitCode = ScreenSelfTest.Run(args.Length > 1 ? args[1] : null);
                return;
            }

            if (args.Length > 0 && args[0] == "--genicon")
            {
                try { IcoWriter.Save(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "LumenGuard.ico"), new[] { 16, 20, 24, 32, 48, 64, 128, 256 }); }
                catch { }
                return;
            }

            if (args.Length >= 2 && args[0] == "--geniconpng")
            {
                PerformancePreset mode = args.Length >= 3 && args[2] == "competitive" ? PerformancePreset.Competitive
                    : (args.Length >= 3 && args[2] == "extreme" ? PerformancePreset.Extreme
                    : (args.Length >= 3 && args[2] == "custom" ? PerformancePreset.Custom : PerformancePreset.Standard));
                try { using (Bitmap bitmap = IconArt.Render(256, mode, true)) bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png); }
                catch { Environment.ExitCode = 1; }
                return;
            }

            try { CpuTopology.ApplyDomainPreference(Settings.Load("GmCoreDomainAlt", false)); } catch { }

            if (args.Length >= 2 && args[0] == "--screenshot")
            {
                Dpi.Init();
                Paths.Init();
                Lang.Init();
                if (args.Length >= 4) Lang.Cur = args[3] == "en" ? 1 : (args[3] == "ja" ? 2 : 0);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string sdir = Path.Combine(Path.GetTempPath(), "LumenGuardShot_" + Process.GetCurrentProcess().Id);
                Directory.CreateDirectory(sdir);
                Logger.LogPath = Path.Combine(sdir, "LumenGuard.log");
                int idx = args.Length >= 3 ? int.Parse(args[2]) : 0;
                var scCore = new SuppressionCore();
                var scTamer = new Tamer(scCore);
                try
                {
                    var scMode = new GameMode(sdir, scCore);
                    if (idx == (int)PageId.Library)
                    {
                        string demoDir = Path.Combine(sdir, "NebulaStrike", "Binaries", "Win64");
                        Directory.CreateDirectory(demoDir);
                        string demoExe = Path.Combine(demoDir, "NebulaStrike-Win64-Shipping.exe");
                        File.Copy(Application.ExecutablePath, demoExe, true);
                        scMode.AddGameExecutable("NEBULA STRIKE", demoExe);
                    }
                    using (var scScreen = new ScreenService(Path.Combine(sdir, "screen.json"), true, false))
                    using (var scMonitor = new MonitorService(Path.Combine(sdir, "monitor.json"), scMode, true))
                    {
                        scScreen.PreparePreview();
                        scMonitor.PreparePreview();
                        using (var f = new PanelForm(scTamer, scMode, scScreen, scMonitor, IconArt.MakeIcon(Dpi.S(24)), true))
                        {
                            IntPtr hShot = f.Handle;
                            GC.KeepAlive(hShot);
                            f.RenderTo(args[1], idx,
                                args.Length >= 5 && args[4] == "anticheat",
                                args.Length >= 5 && args[4] == "mode",
                                args.Length >= 5 ? args[4] : null);
                        }
                    }
                }
                finally { try { Directory.Delete(sdir, true); } catch { } }
                return;
            }

            if (args.Length >= 2 && args[0] == "--shot-contact")
            {
                Dpi.Init(); Paths.Init(); Lang.Init();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using (var dlg = new ContactDialog())
                {
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.ShowInTaskbar = false;
                    dlg.Location = new Point(-20000, -20000);
                    dlg.Show();
                    Application.DoEvents();
                    using (var bmp = new Bitmap(dlg.ClientSize.Width, dlg.ClientSize.Height))
                    {
                        dlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return;
            }

            if (args.Length >= 2 && args[0] == "--shot-update")
            {
                Dpi.Init(); Paths.Init(); Lang.Init();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                var demo = new UpdateInfo();
                demo.Ok = true; demo.Newer = true; demo.Latest = "v1.11.0";
                demo.DownloadUrl = "https://github.com/OWNER/LumenGuard/releases/download/v1.11.0/LumenGuard-win64.zip";
                demo.Sha256 = new string('a', 64);
                demo.Size = 1361583;
                demo.Notes = string.Join(Environment.NewLine, new[]
                {
                    "新增软件内自动更新", "",
                    "• 启动后自动检查 LumenGuard 的 GitHub Releases",
                    "• 软件内下载、校验 SHA-256 并自动替换旧版",
                    "• 更新失败自动还原旧版并重新启动"
                });
                demo.ReleasePageUrl = "https://github.com/OWNER/LumenGuard/releases/tag/v1.11.0";
                using (var dlg = new UpdateDialog(demo))
                {
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.ShowInTaskbar = false;
                    dlg.Location = new Point(-20000, -20000);
                    dlg.Show();
                    Application.DoEvents();
                    using (var bmp = new Bitmap(dlg.ClientSize.Width, dlg.ClientSize.Height))
                    {
                        dlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return;
            }

            if (args.Length >= 2 && args[0] == "--shot-hud")
            {
                Dpi.Init(); Paths.Init(); Lang.Init();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                var hudDemo = new MonitorHudOptions();
                hudDemo.TextColor = unchecked((int)0xFFFFD166);
                using (var dlg = new MonitorHudDialog(hudDemo, delegate(bool en, int c, int cols, int fs, int op, int ox, int oy, int color) { }))
                {
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.ShowInTaskbar = false;
                    dlg.Location = new Point(-20000, -20000);
                    dlg.Show();
                    Application.DoEvents();
                    using (var bmp = new Bitmap(dlg.ClientSize.Width, dlg.ClientSize.Height))
                    {
                        dlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return;
            }

            if (args.Length >= 2 && args[0] == "--shot-crosshair")
            {
                Dpi.Init(); Paths.Init(); Lang.Init();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                var crosshairDemo = new CrosshairSettings();
                crosshairDemo.Size = 18; crosshairDemo.Thickness = 3; crosshairDemo.OpacityPercent = 88;
                crosshairDemo.OffsetX = 0; crosshairDemo.OffsetY = 0;
                using (var dlg = new CrosshairDialog(crosshairDemo, delegate(CrosshairSettings next) { return null; }))
                {
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.ShowInTaskbar = false;
                    dlg.Location = new Point(-20000, -20000);
                    dlg.Show();
                    Application.DoEvents();
                    using (var bmp = new Bitmap(dlg.ClientSize.Width, dlg.ClientSize.Height))
                    {
                        dlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return;
            }

            if (args.Length >= 2 && args[0] == "--shot-notes")
            {
                Dpi.Init(); Paths.Init(); Lang.Init();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using (var notesDlg = new ReleaseNotesDialog())
                {
                    notesDlg.StartPosition = FormStartPosition.Manual;
                    notesDlg.ShowInTaskbar = false;
                    notesDlg.Location = new Point(-20000, -20000);
                    notesDlg.Show();
                    int waitMs = 2500;
                    if (args.Length > 2) int.TryParse(args[2], out waitMs);
                    if (waitMs < 0) waitMs = 0; else if (waitMs > 15000) waitMs = 15000;
                    DateTime until = DateTime.UtcNow.AddMilliseconds(waitMs);
                    while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(20); }
                    using (var bmp = new Bitmap(notesDlg.ClientSize.Width, notesDlg.ClientSize.Height))
                    {
                        notesDlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0] == "--ui-preview")
            {
                Dpi.Init(); Paths.Init(); Lang.Init();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Logger.LogPath = Path.Combine(Paths.Data, "LumenGuard.preview.log");
                var previewCore = new SuppressionCore();
                var previewTamer = new Tamer(previewCore);
                var previewMode = new GameMode(Paths.Data, previewCore);
                previewMode.Enabled = Settings.Load("GameModeOn", true);
                using (var previewScreen = new ScreenService(Path.Combine(Paths.Data, "screen.json"), false, true))
                using (var previewMonitor = new MonitorService(Path.Combine(Paths.Data, "monitor.json"), previewMode, false))
                using (Icon previewIcon = IconArt.MakeMultiIcon(previewMode.ActivePreset, previewMode.Enabled))
                using (var preview = new PanelForm(previewTamer, previewMode, previewScreen, previewMonitor, previewIcon, true))
                {
                    previewScreen.Start();
                    previewMonitor.Start();
                    preview.RealExit = true;
                    preview.ShowPanel();
                    Application.Run(preview);
                }
                return;
            }

            Dpi.Init();
            try { Native.SetPreferredAppMode(1); } catch { }

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try
                {
                    string cdir = Paths.Data ?? Path.GetDirectoryName(Application.ExecutablePath);
                    File.AppendAllText(
                        Path.Combine(cdir, "crash.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + e.ExceptionObject + Environment.NewLine);
                }
                catch { }
            };

            bool created = false;
            Mutex mtx = null;
            // 集成版使用独立实例名，与原版 Pavise 互斥量隔离；启动时再优雅地请求原版实例退出。
            try { mtx = new Mutex(true, MutexName, out created); }
            catch { created = false; }
            if (!created)
            {
                if (TryReplaceOlderInstance(new[] { "LumenGuard" }, ExitEventName))
                {
                    for (int attempt = 0; attempt < 30 && !created; attempt++)
                    {
                        try { mtx = new Mutex(true, MutexName, out created); }
                        catch { created = false; }
                        if (!created) Thread.Sleep(100);
                    }
                }
                if (!created)
                {
                    try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                    return;
                }
            }
            else
            {
                try { TryReplaceOlderInstance(new[] { "Pavise" }, LegacyExitEventName); } catch { }
            }

            bool autoStarted = false;
            if (args != null)
                foreach (string a in args)
                    if (string.Equals(a, TaskHelper.AutostartArgument, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                        autoStarted = true;

            bool elevated = IsElevated();

            if (!elevated && TaskHelper.TaskExists())
            {
                mtx.ReleaseMutex();
                mtx.Close();
                Settings.Save(PendingPanelKey, true);
                if (TaskHelper.Run("/Run /TN " + TaskHelper.TaskName) == 0) return;
                Settings.Save(PendingPanelKey, false);
                try { mtx = new Mutex(true, MutexName, out created); }
                catch { created = false; }
                if (!created)
                {
                    try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                    return;
                }
            }

            var showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            EventWaitHandle exitEvt;
            try
            {
                var exitSec = new EventWaitHandleSecurity();
                exitSec.AddAccessRule(new EventWaitHandleAccessRule(
                    WindowsIdentity.GetCurrent().User,
                    EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize,
                    AccessControlType.Allow));
                bool exitCreated;
                exitEvt = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName,
                    out exitCreated, exitSec);
            }
            catch
            {
                exitEvt = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
            }

            Paths.Init();
            Lang.Init();
            try { Theme.SetLight(Settings.Load("UiLight", false)); } catch { }
            string dir = Paths.Data;
            Logger.LogPath = Path.Combine(dir, "LumenGuard.log");
            UpdateApplyStatus previousUpdate = null;
            try
            {
                UpdateInstaller.CleanupWorkspace();
                previousUpdate = UpdateInstaller.ConsumeResult();
            }
            catch { }
            try { VersionMigrations.ClearLogsOnUpgrade(dir); } catch { }
            Settings.Remove("EvidenceMode");
            int healedSuppression = SuppressionCore.HealFromCrash(Path.Combine(dir, SuppressionCore.StateFileName));
            if (healedSuppression > 0) Logger.Log("检测到上次未还原的分级后台控制 已恢复 " + healedSuppression + " 个进程");
            PowerPlan.HealFromCrash();
            try { UpdatePause.HealFromCrash(); } catch { }
            try { UploadYield.HealFromCrash(); } catch { }
            GameDvr.HealFromCrash();
            try { VersionMigrations.PurgeRetired(); } catch { }
            Notif.HealFromCrash();
            VisualFx.HealFromCrash();
            try { PresenceQos.HealFromCrash(); } catch { }
            try { PowerOverlay.HealFromCrash(); } catch { }
            RenderLane.HealFromCrash();
            CrashGuard.HealFromCrash();
            try { UsbInterruptAffinityTweak.HealStaleMask(); } catch { }
            try { InterruptAffinityTweak.HealStaleMask(); } catch { }
            try { NetworkAffinityTweak.HealStaleMask(); } catch { }

            try { VersionMigrations.ResetDataOnUpgrade(dir); } catch { }
            try { LegacyPurge.RunOnce(dir); } catch { }
            // 首次运行在清理旧版数据之后复制旧 Pavise 的本地游戏库 / 白名单 / 规则，不改动旧目录。
            try { Paths.ImportLegacyPaviseData(); } catch { }

            if (Settings.Load("GmIfeoBoost", false))
                try
                {
                    int preArmed = IfeoBoost.PreArmAll();
                    if (preArmed > 0)
                        Logger.Log("后备提优 已预置 " + preArmed + " 个游戏");
                }
                catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                try
                {
                    File.AppendAllText(Path.Combine(dir, "crash.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  [UI] " + e.Exception + Environment.NewLine);
                }
                catch { }
            };

            var core = new SuppressionCore(Path.Combine(dir, SuppressionCore.StateFileName));
            var tamer = new Tamer(core);
            tamer.Paused = !Settings.Load("TameOn", true);

            var gameMode = new GameMode(dir, core);
            gameMode.Enabled = Settings.Load("GameModeOn", true);

            // 显示调节与游戏资源调度共用数据目录、托盘和退出链；GammaPal 旧配置在首次启动时自动导入。
            var screen = new ScreenService(Path.Combine(dir, "screen.json"), false, true);
            try { screen.Start(); }
            catch (Exception ex) { Logger.LogFailure("显示调节启动异常", ex); }

            // 性能监视只跟踪已添加软件和游戏库游戏；没有添加软件运行时 PresentMon 保持停止。
            var monitor = new MonitorService(Path.Combine(dir, "monitor.json"), gameMode, false);
            try { monitor.Start(); }
            catch (Exception ex) { Logger.LogFailure("性能监视启动异常", ex); }

            // 独立置顶、鼠标穿透的指标悬浮窗；只在已添加软件窗口位于前台时显示。
            MonitorOverlay monitorOverlay = null;
            try { monitorOverlay = new MonitorOverlay(monitor); }
            catch (Exception ex) { Logger.LogFailure("悬浮窗初始化失败", ex); }

            // 准星是独立的置顶透明窗口，由全局热键切换显示；启动时默认隐藏。
            var crosshair = new CrosshairService(Path.Combine(dir, "crosshair.json"));
            try { crosshair.Start(); }
            catch (Exception ex) { Logger.LogFailure("准星启动异常", ex); }

            var startGate = new object();
            bool exiting = false;
            var bootThread = new Thread(() =>
            {
                try { SvcPause.HealFromCrash(); } catch { }
                try { SvcYield.HealFromCrash(); } catch { }
                try { DoTweak.HealFromCrash(); } catch { }
                lock (startGate)
                {
                    if (exiting) return;
                    tamer.Start();
                    gameMode.Start();
                }
            });
            bootThread.IsBackground = true;
            bootThread.Start();

            var procNotify = new ProcNotify();
            procNotify.CaptureStartIdentity = delegate(string name, int session)
            {
                return gameMode.NeedsWhitelistParentIdentity(session)
                    || gameMode.NeedsGameProcessIdentity(name, session)
                    ;
            };
            procNotify.CaptureParentIdentity =
                delegate(int parentPid, string name, int session)
                {
                    return gameMode.NeedsWhitelistParentIdentity(session)
                        || gameMode.NeedsLauncherChildParentIdentity(
                            parentPid, name, session);
                };
            procNotify.BatchChanged += batch =>
            {
                gameMode.NotifyProcessChanges(batch);
                tamer.NotifyProcessChanges(batch);
            };
            procNotify.Start();
            gameMode.ProcessEventsAvailable = procNotify.IsActive;
            tamer.ProcessEventsAvailable = procNotify.IsActive;

            if (elevated)
                ThreadPool.QueueUserWorkItem(_ => TaskHelper.RefreshStartupTask());

            PerformancePreset runtimeIconMode = gameMode.ActivePreset;
            bool runtimeIconEnabled = gameMode.Enabled;
            Icon appIcon = IconArt.MakeMultiIcon(runtimeIconMode, runtimeIconEnabled);
            var panel = new PanelForm(tamer, gameMode, screen, monitor, appIcon, elevated, crosshair);
            GC.KeepAlive(panel.Handle);

            bool pendingPanel = Settings.Load(PendingPanelKey, false);
            if (pendingPanel) Settings.Save(PendingPanelKey, false);
            bool showingPanel = !autoStarted || pendingPanel;
            if (showingPanel) panel.ShowPanel();

            var evtThread = new Thread(() =>
            {
                while (true)
                {
                    showEvt.WaitOne();
                    try { panel.ShowPanel(); } catch { }
                }
            });
            evtThread.IsBackground = true;
            evtThread.Start();

            var icon = new NotifyIcon();
            icon.Icon = (Icon)appIcon.Clone();
            appIcon.Dispose();
            icon.Text = elevated ? Lang.T("tray.idle") : Lang.T("tray.noelev");

            System.Windows.Forms.Timer trayTip = null;
            Action doExit = () =>
            {

                try { trayTip.Stop(); trayTip.Dispose(); } catch { }
                icon.Visible = false;
                icon.Dispose();
                lock (startGate) exiting = true;
                try { procNotify.Stop(); } catch { }
                tamer.Stop();
                gameMode.Stop();
                try { screen.Shutdown(); } catch { }
                try { if (monitorOverlay != null) monitorOverlay.Dispose(); } catch { }
                try { crosshair.Dispose(); } catch { }
                try { monitor.Shutdown(); } catch { }
                panel.RealExit = true;
                Application.Exit();
            };

            panel.ExitApp = doExit;
            UpdateState.RequestExitApp = delegate
            {
                if (panel.InvokeRequired)
                {
                    try { panel.BeginInvoke((MethodInvoker)delegate { try { doExit(); } catch { } }); }
                    catch { }
                }
                else
                {
                    doExit();
                }
            };

            var trayMenu = new TrayMenu(tamer, gameMode, screen,
                () => panel.ShowPanel(),
                () => panel.ShowScreenPage(),
                doExit,
                () => panel.SyncAllToggles());

            var exitThread = new Thread(() =>
            {
                exitEvt.WaitOne();
                try { panel.BeginInvoke(doExit); } catch { }
            });
            exitThread.IsBackground = true;
            exitThread.Start();
            icon.ContextMenuStrip = trayMenu.Strip;
            icon.Visible = true;
            SystemEvents.SessionEnded += (s, e) =>
            {
                try { gameMode.Enabled = false; } catch { }
                try { PowerPlan.Restore(); } catch { }
                try { GameDvr.Restore(); } catch { }
                try { Notif.Restore(); } catch { }
                try { VersionMigrations.RestoreAll(); } catch { }
                try { VisualFx.Restore(); } catch { }
                try { NvGlobalTweaks.Restore(); } catch { }
                try { screen.RestoreOriginalsNow(); } catch { }
                try { if (monitorOverlay != null) monitorOverlay.Dispose(); } catch { }
                try { crosshair.Dispose(); } catch { }
                try { monitor.Shutdown(); } catch { }
                try { PresenceQos.Restore(); } catch { }
                try { PowerOverlay.Restore(); } catch { }
            };
            gameMode.SessionEnded += msg =>
            {
                try
                {
                    panel.BeginInvoke((MethodInvoker)(() =>
                    {
                        try { icon.ShowBalloonTip(10000, App.DisplayName, msg, ToolTipIcon.Info); } catch { }
                    }));
                }
                catch { }
            };
            gameMode.LibraryChanged += () =>
            {
                try { panel.NotifyLibraryChanged(); } catch { }
                try { monitor.RequestImmediateSample(); } catch { }
            };

            trayTip = new System.Windows.Forms.Timer();
            trayTip.Interval = TrayTipIdleMs;
            trayTip.Tick += (s, e) =>
            {
                int wanted = gameMode.IsActive ? TrayTipInGameMs : TrayTipIdleMs;
                if (trayTip.Interval != wanted) trayTip.Interval = wanted;
                PerformancePreset nextIconMode = gameMode.ActivePreset;
                bool nextIconEnabled = gameMode.Enabled;
                if (nextIconMode != runtimeIconMode || nextIconEnabled != runtimeIconEnabled)
                {
                    runtimeIconMode = nextIconMode; runtimeIconEnabled = nextIconEnabled;
                    using (Icon next = IconArt.MakeMultiIcon(nextIconMode, nextIconEnabled))
                    {
                        Icon old = icon.Icon;
                        icon.Icon = (Icon)next.Clone();
                        panel.SetRuntimeIcon(next);
                        if (old != null) old.Dispose();
                    }
                }
                string txt;
                if (!elevated) txt = Lang.T("tray.noelev");
                else
                {
                    string g = gameMode.ActiveGame;
                    string a = g == null ? gameMode.ArmedGame : null;
                    txt = g != null ? Lang.F("tray.active", g)
                        : (a != null ? Lang.F("tray.armed", a) : Lang.T("tray.idle"));
                }
                if (txt.Length > 63) txt = txt.Substring(0, 62) + " ";
                if (icon.Text != txt) icon.Text = txt;
            };
            trayTip.Start();

            const int updateCheckIntervalMs = 6 * 60 * 60 * 1000;
            var updTimer = new System.Windows.Forms.Timer();
            updTimer.Interval = 6000;
            string lastBalloonedVersion = null;
            updTimer.Tick += (s, e) =>
            {
                if (updTimer.Interval != updateCheckIntervalMs)
                    updTimer.Interval = updateCheckIntervalMs;
                UpdateService.CheckAsync(delegate(UpdateInfo r)
                {
                    if (r.Ok)
                    {
                        // 每次成功联网检查都把当前最新版本的 GitHub 说明写入缓存，
                        // 这样更新后首次启动即使离线，也有新版本的说明。
                        try { ReleaseNotesCache.MergeLatest(r); }
                        catch (Exception ex) { Logger.LogFailure("更新版本说明缓存失败", ex); }
                    }
                    if (r.Ok && r.Newer)
                    {
                        UpdateState.Remember(r);
                        Logger.Log("检查更新 发现新版本 " + r.Latest + " 当前 " + App.VersionTag + " ");
                        bool notify = false;
                        lock (updTimer)
                        {
                            if (lastBalloonedVersion != r.Latest)
                            {
                                lastBalloonedVersion = r.Latest;
                                notify = true;
                            }
                        }
                        if (!notify) return;
                        try
                        {
                            panel.BeginInvoke((MethodInvoker)delegate
                            {
                                try { icon.ShowBalloonTip(10000, App.DisplayName, Lang.F("bal.update", r.Latest), ToolTipIcon.Info); } catch { }
                            });
                        }
                        catch { }
                    }
                    else if (r.Ok) Logger.Log("检查更新 已是最新版本 " + App.VersionTag + " ");
                    else Logger.Log("检查更新失败 " + r.Error);
                });
            };
            updTimer.Start();

            icon.BalloonTipClicked += delegate
            {
                UpdateInfo latest = UpdateState.Latest;
                if (latest == null || !latest.Newer) return;
                try
                {
                    panel.BeginInvoke((MethodInvoker)delegate
                    {
                        using (var dlg = new UpdateDialog(latest)) dlg.ShowDialog(panel);
                    });
                }
                catch { }
            };

            if (previousUpdate != null)
            {
                string resultText = previousUpdate.Ok
                    ? Lang.F("upd.installed", previousUpdate.Version, App.VersionTag)
                    : Lang.F("upd.failed", previousUpdate.Message);
                Logger.Log(previousUpdate.Ok
                    ? "自动更新成功 当前 " + App.VersionTag
                    : "自动更新失败 " + previousUpdate.Message);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(1800);
                    try
                    {
                        panel.BeginInvoke((MethodInvoker)delegate
                        {
                            try
                            {
                                icon.ShowBalloonTip(10000, App.DisplayName, resultText,
                                    previousUpdate.Ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
                            }
                            catch { }
                        });
                    }
                    catch { }
                });
            }

            if (!elevated)
                icon.ShowBalloonTip(8000, App.DisplayName, Lang.T("bal.noelev"), ToolTipIcon.Warning);

            icon.DoubleClick += (s, e) => panel.ShowPanel();

            Application.Run();
            GC.KeepAlive(mtx);
        }

        internal static int CompareVersions(string left, string right)
        {
            Version a, b;
            if (!Version.TryParse(NormalizeVersion(left), out a)) a = new Version(0, 0);
            if (!Version.TryParse(NormalizeVersion(right), out b)) b = new Version(0, 0);
            return a.CompareTo(b);
        }

        private static string NormalizeVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "0.0.0.0";
            string text = raw.Trim();
            if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text.Substring(1);
            int parts = text.Split('.').Length;
            for (int i = parts; i < 4; i++) text += ".0";
            return text;
        }

        private static bool TryReplaceOlderInstance(string[] names, string exitEventName)
        {
            Process older = null;
            try
            {
                int self = Process.GetCurrentProcess().Id;
                var seenPids = new HashSet<int>();
                // 只接管版本更旧的目标进程，并只向该进程所属程序族的退出事件发信号。
                for (int ni = 0; names != null && ni < names.Length; ni++)
                {
                    if (string.IsNullOrEmpty(names[ni])) continue;
                    foreach (Process p in Process.GetProcessesByName(names[ni]))
                    {
                        if (p.Id == self || !seenPids.Add(p.Id)) { p.Dispose(); continue; }
                        string version = null;
                        try { version = p.MainModule.FileVersionInfo.FileVersion; }
                        catch { }
                        if (version != null && CompareVersions(App.Version, version) > 0 && older == null) older = p;
                        else p.Dispose();
                    }
                }
                if (older == null) return false;

                try { EventWaitHandle.OpenExisting(exitEventName).Set(); }
                catch { return false; }
                if (!older.WaitForExit(20000)) return false;
                return true;
            }
            catch { return false; }
            finally { if (older != null) older.Dispose(); }
        }

        private static bool IsElevated()
        {
            try
            {
                using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
                    return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

    }

}

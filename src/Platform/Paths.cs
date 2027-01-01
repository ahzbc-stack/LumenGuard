// 文件用途 提供程序数据 日志和配置文件路径

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PaviseApp
{
    internal static class Paths
    {
        public static string Data;

        private static readonly string[] DataFiles =
        {
            "LumenGuard.games.txt", GameProfileStore.FileName, "LumenGuard.whitelist.txt", "LumenGuard.targets.txt",
            "LumenGuard.log", "crash.log", "screen.json", "monitor.json", "crosshair.json", "release-notes.json",
            "LumenGuard.freeze.state", SuppressionCore.StateFileName
        };

        public static void Init()
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);

            if (IsPortable(exeDir)) { Data = exeDir; return; }

            try
            {
                string appData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LumenGuard");
                Directory.CreateDirectory(appData);
                Migrate(exeDir, appData);
                Data = appData;
            }
            catch
            {
                Data = exeDir;
            }
        }

        /// <summary>首次运行时把旧 Pavise 数据目录里的游戏库、白名单、规则和档案复制到 LumenGuard 数据目录。
        /// 只复制目标中不存在的文件，不改动旧目录；注册表开关与界面偏好不迁移。</summary>
        public static void ImportLegacyPaviseData()
        {
            try
            {
                string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pavise");
                int n = ImportLegacyPaviseDataFrom(legacy, Data);
                if (n > 0) Logger.Log("已从 Pavise 数据目录复制 " + n + " 个本地数据文件（游戏库 / 白名单 / 规则 / 档案）");
            }
            catch (Exception ex) { Logger.LogFailure("Pavise 本地数据导入失败", ex); }
        }

        internal static int ImportLegacyPaviseDataFrom(string sourceDir, string targetDir)
        {
            if (string.IsNullOrEmpty(sourceDir) || string.IsNullOrEmpty(targetDir)) return 0;
            string srcRoot = Path.GetFullPath(sourceDir).TrimEnd('\\');
            string dstRoot = Path.GetFullPath(targetDir).TrimEnd('\\');
            if (string.Equals(srcRoot, dstRoot, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(srcRoot)) return 0;
            string[,] map =
            {
                { "Pavise.games.txt", "LumenGuard.games.txt" },
                { "Pavise.whitelist.txt", "LumenGuard.whitelist.txt" },
                { "Pavise.profiles.dat", "LumenGuard.profiles.dat" },
                { "Pavise.targets.txt", "LumenGuard.targets.txt" }
            };
            int copied = 0;
            for (int i = 0; i < map.GetLength(0); i++)
            {
                string src = Path.Combine(srcRoot, map[i, 0]);
                string dst = Path.Combine(dstRoot, map[i, 1]);
                if (!File.Exists(src) || File.Exists(dst)) continue;
                File.Copy(src, dst, false);
                copied++;
            }
            return copied;
        }

        private static bool IsPortable(string exeDir)
        {
            try
            {
                if (!File.Exists(Path.Combine(exeDir, "LumenGuard.portable"))) return false;
                string probe = Path.Combine(exeDir, ".w" + Process.GetCurrentProcess().Id);
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        private static void Migrate(string exeDir, string appData)
        {
            if (string.Equals(exeDir.TrimEnd('\\'), appData.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                return;
            foreach (string name in DataFiles)
            {
                try
                {
                    string src = Path.Combine(exeDir, name);
                    if (!File.Exists(src)) continue;
                    string dst = Path.Combine(appData, name);
                    if (!File.Exists(dst)) { File.Move(src, dst); continue; }
                    if (File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(dst))
                        File.Copy(src, dst, true);
                    File.Delete(src);
                }
                catch { }
            }
        }
    }

}

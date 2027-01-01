// 文件用途 维护内置版本说明并记录已读版本

using System;
using System.Collections.Generic;

namespace PaviseApp
{
    internal sealed class ReleaseNote
    {
        public readonly string Version;
        public readonly string Date;
        private readonly string[][] items;
        private readonly string tagText;

        public ReleaseNote(string version, string date, string[][] entries)
            : this(version, date, entries, null)
        {
        }

        public ReleaseNote(string version, string date, string[][] entries, string tag)
        {
            Version = version; Date = date; items = entries; tagText = tag;
        }

        public string Tag { get { return string.IsNullOrEmpty(tagText) ? "v" + Version : tagText; } }

        public int Count { get { return items == null ? 0 : items.Length; } }

        public string Item(int index)
        {
            if (items == null || index < 0 || index >= items.Length) return "";
            string[] row = items[index];
            if (row == null || row.Length == 0) return "";
            int lang = Lang.Cur;
            if (lang < 0 || lang >= row.Length || string.IsNullOrEmpty(row[lang])) return row[0];
            return row[lang];
        }
    }

    internal static class ReleaseNotes
    {
        private const string SeenKey = "LastSeenNotesVersion";

        public static readonly ReleaseNote[] All = new[]
        {
            new ReleaseNote("1.11.6", "2027-01-02", new[]
            {
                new[]{ "联网成功取得的 GitHub 版本说明会完整保存到 release-notes.json 以后优先显示这份缓存" },
                new[]{ "离线 限流或读取失败时先显示上次成功缓存的 GitHub 版本说明 只有从未联网取得过才显示内置说明" },
                new[]{ "每次检查更新成功以及开始安装更新前 都会把最新版本的 GitHub 说明写入缓存 升级后离线启动也能看到新版本说明" },
                new[]{ "同一个版本的说明再次从 GitHub 获取时会覆盖旧内容 清除全部配置时一并清除版本说明缓存" },
            }),
            new ReleaseNote("1.11.5", "2027-01-02", new[]
            {
                new[]{ "版本说明改为打开时从 GitHub Releases 实时读取 每个已发布版本一张卡片" },
                new[]{ "直接编辑 GitHub 上的 Release 版本说明后 重新打开版本说明窗口即可看到更新" },
                new[]{ "离线 限流或读取失败时自动回退到内置版本说明 更新弹窗读取最新版本的说明不变" },
                new[]{ "Release 正文中的标题 列表 粗体与链接会转换为纯文本 自动生成的安装包和校验文件提示不显示" },
            }),
            new ReleaseNote("1.11.4", "2027-01-02", new[]
            {
                new[]{ "新增屏幕准星 在性能监视页工具栏点击准星进行设置" },
                new[]{ "准星支持十字与圆点 颜色 大小 十字粗细 透明度 水平与垂直位置均可自定义" },
                new[]{ "全局热键控制准星显示与隐藏 按一下显示 再按一下隐藏 默认 Ctrl+Alt+X 可重新录制" },
                new[]{ "准星始终置顶 鼠标穿透 不抢焦点 启动时默认隐藏 配置保存到 crosshair.json" },
            }),
            new ReleaseNote("1.11.3", "2027-01-02", new[]
            {
                new[]{ "悬浮窗新增文字颜色设置 可任选颜色 默认浅色" },
                new[]{ "悬浮窗设置新增实时颜色预览 调整文字透明度时预览同步更新" },
                new[]{ "悬浮窗文字阴影按颜色明暗自动选择深色或浅色 深色文字在亮背景上更清晰" },
                new[]{ "文字颜色保存到 monitor.json 旧配置自动使用默认浅色" },
            }),
            new ReleaseNote("1.11.2", "2027-01-02", new[]
            {
                new[]{ "修复当前帧率在画面稳定时偶尔跳到 200 多 掉到几十 并短暂显示 — 的问题" },
                new[]{ "当前帧率改为按 PresentMon 的呈现时间戳统计最近 1 秒窗口 不再按控制台输出到达时间计算 批量送达不再造成虚假波动" },
                new[]{ "当前帧率在超过 5 秒没有新帧时才显示 — 数据稍晚送达但画面仍在正常呈现时保留最近窗口数值" },
                new[]{ "平均帧率 1% Low 0.1% Low 与平均帧时间的统计方式不变" },
            }),
            new ReleaseNote("1.11.1", "2027-01-02", new[]
            {
                new[]{ "版本说明只保留 LumenGuard 自己的更新记录 不再显示旧版软件的历史版本说明" },
                new[]{ "关于页与帮助弹窗改为 LumenGuard 项目仓库 问题反馈和版本入口 不再显示原项目作者联系方式" },
                new[]{ "清理源码 构建脚本与界面中重复的个人标识 许可要求的版权与来源声明仍完整保留在 LICENSE 与 NOTICE 中" },
                new[]{ "帮助与支持弹窗可直接打开项目仓库 GitHub Issues 和全部版本发布页" },
            }),
            new ReleaseNote("1.11.0", "2027-01-02", new[]
            {
                new[]{ "新增软件内自动更新 从 LumenGuard 自己的 GitHub Releases 检查新版本 启动后和每隔 6 小时检查一次并推送托盘提醒" },
                new[]{ "点击更新后在软件内下载更新包 校验 SHA-256 并解压 自动退出旧版 替换程序文件并重启 不再需要手动覆盖" },
                new[]{ "替换前先备份当前程序 任意步骤失败会自动还原旧版并重新启动 更新成功或失败都会在托盘提示" },
                new[]{ "更新地址由程序目录的 update-source.json 配置" },
            }),
        };

        public static ReleaseNote Current
        {
            get
            {
                foreach (ReleaseNote n in All)
                    if (string.Equals(n.Version, App.Version, StringComparison.OrdinalIgnoreCase)) return n;
                return null;
            }
        }

        public static bool HasUnseen
        {
            get { return !string.Equals(Settings.LoadStr(SeenKey, ""), App.Version, StringComparison.OrdinalIgnoreCase); }
        }

        public static void MarkSeen() { Settings.SaveStr(SeenKey, App.Version); }

#if PAVISE_SELFTEST
        internal static List<string> MissingTranslations()
        {
            var bad = new List<string>();
            foreach (ReleaseNote n in All)
                for (int i = 0; i < n.Count; i++)
                {
                    int prev = Lang.Cur;
                    try
                    {
                        for (int lang = 0; lang < 3; lang++)
                        {
                            Lang.Cur = lang;
                            if (string.IsNullOrEmpty(n.Item(i))) bad.Add(n.Version + " #" + i + " lang" + lang);
                        }
                    }
                    finally { Lang.Cur = prev; }
                }
            return bad;
        }
#endif
    }
}

# 修改声明 / Modification Notice

## 上游来源

- **Pavise 1.7.1**：作者 bdth（2074055628@qq.com，微信 Ssssssstyle），来源为项目工作区的 `Pavise-Game-main` 源码副本；许可协议见 [LICENSE](LICENSE)。
- **GammaPal 屏幕调节**：来源为用户工作区的 `dshwork/GammaPal` 源码；本修改版把其中的伽马曲线算法、显示器伽马表读写、多显示器 / 预设 / 全局热键交互与选项能力移植为 LumenGuard 的 `src/Screen` 模块，并重写到 LumenGuard 的界面主题和 Pavise 风格页面中。
- **PresentMon 1.10.0 控制台**：Copyright (C) 2017-2023 Intel Corporation，MIT 许可，来源于官方 GitHub Release 的未修改 x64 二进制；随包放在 `tools/PresentMon.exe`，许可文本见 `tools/LICENSE-PresentMon.txt`。

## 修改者

LumenGuard 重制项目（由委托用户发起，具体修改由 DSH 的 AI 编码代理实施）。该修改版使用独立名称和图标发布，不代表原作者 bdth 或 GammaPal 作者发布、背书或提供支持。

## 修改内容

1. 基于 Pavise 1.7.1 的全部源码重制为独立 C# WinForms 程序 **LumenGuard**，1.8.0 集成显示调节，1.9.0 新增性能监视，1.9.1 修复显示调节预设右键删除导致的 ContextMenuStrip 释放异常，1.10.0 新增仅跟随已添加软件前台窗口的指标悬浮显示，1.10.1 将该悬浮显示改为纯文字、透明无背景。
2. 新增「显示调节」页面：亮度、对比度、伽马、红 / 绿 / 蓝六项实时调节；所有显示器 / 单台显示器目标；预设芯片、右键管理菜单、保存 / 编辑预设对话框与可录制全局热键。
3. 新增 `src/Screen` 业务与平台模块：伽马表生成、显示器枚举与 HDC 管理、原始伽马表缓存与还原、设置持久化、GammaPal 旧配置导入、预设 / 热键校验、显示器变化防抖与重放、退出还原、清除配置前的资源释放。
4. 在托盘菜单加入「显示调节」子菜单；显示调节热键使用独立消息窗口与主窗体解耦；退出链加入显示设置保存与原始伽马表还原；开机自启使用独立计划任务 `LumenGuard`，并在设置页 / 显示页保持同步。
5. 首次运行发现仍在运行的旧版 Pavise 时，先通过旧版退出事件请求其优雅退出，再启动 LumenGuard，避免资源调度与全局热键冲突。
6. LumenGuard 使用独立的数据目录 `%AppData%\LumenGuard`、独立注册表 `HKCU\Software\LumenGuard`、独立启动任务 `LumenGuard` 和独立实例事件。首次运行时把旧 Pavise 数据目录中的游戏库、白名单、规则与游戏档案复制到新目录（不覆盖已有文件、不改动旧目录）；旧版的注册表开关、界面偏好与系统设置不迁移。
7. 1.11.0 起将自动更新改为 LumenGuard 自己的可配置更新源（`update-source.json` 指向自己的 GitHub 仓库），不再连接上游 Pavise 版本源，避免覆盖为不含屏幕调节功能的原版；支持在软件内下载、SHA-256 校验、备份替换、失败回滚和自动重启。
8. 按 Pavise 许可协议对修改版的要求，改用独立名称 **LumenGuard** 与全新的光源刻度图标；移除上游图标、宣传图和旧版 README 翻译副本。
9. 增加 `--screen-selftest` 与 `--update-selftest` 自测模式；原有 161 项功能检查（[docs/selftest-screen.txt](docs/selftest-screen.txt)）与 1.11.0 新增的 46 项自动更新检查（[docs/selftest-update.txt](docs/selftest-update.txt)）均通过。`--screen-selftest` 也已纳入自动更新检查。
10. 1.9.0 新增「性能监视」页与 `src/Monitor` 模块：只采集并显示「性能监视」页已添加软件（及游戏库游戏）及其子进程的 CPU、GPU、当前 / 平均 FPS、1% Low、0.1% Low、帧时间、内存和进程数；支持显示字段勾选与排序、只显示运行中、从运行中程序或 EXE 添加、最多 48 个监控条目。
11. 性能监视的归属过滤规则：按可执行文件完整路径解析当前 PID，并只把已添加软件的 PID 及其子进程纳入 CPU / GPU / 内存统计；PresentMon 只订阅已添加软件的可执行文件名，输出再按 PID 过滤。其它程序不进入监控列表、不进入游戏库指标、也不会写入监控设置或历史数据；已添加软件全部退出后自动停止 PresentMon，移除最后一个监控条目或退出程序时终止 PresentMon 的 ETW 会话。
12. 性能监视配置文件为 `%AppData%\LumenGuard\monitor.json`，并纳入「清除全部配置」清理范围；不保存历史性能数据库，不提供注入式游戏内覆盖层。
13. 1.9.1 修复：显示调节页的预设右键菜单不再在自身 Closed 事件中立即释放。此前点击「删除」时确认对话框会让菜单提前关闭，菜单对象被释放后 ToolStripDropDown.OnItemClicked 仍访问它，产生 ObjectDisposedException 并导致界面异常退出；现改为仅在下一次打开菜单或页面重建 / 关闭时释放旧菜单。
14. 1.10.0 新增 `MonitorOverlay` 与 `MonitorHudDialog`：为已添加软件（「性能监视」页条目及游戏库游戏）在目标窗口客户区内显示置顶、点击穿透、不抢焦点的悬浮指标条。悬浮窗仅在已添加软件位于前台时显示，切换到其它程序或桌面即隐藏；可配置四角位置、水平 / 垂直边距、文字透明度、字号、单列 / 两列以及显示字段与顺序；数据仍只来自 MonitorService 对已添加软件的统计。该功能不注入目标程序、不修改目标窗口；独占全屏或受保护窗口可能无法显示外部悬浮窗。
15. 1.10.1 修改：悬浮窗改为纯文字显示，通过 `UpdateLayeredWindow` 推送逐像素透明的 32 位位图，只绘制指标文字及轻微文字阴影；移除面板背景、边框、标题、图标 / Logo 与其它装饰。文字透明度（35–100%）直接作用于文字像素，未变化时不再重绘，窗口更新失败会在下一刷新周期重试。
16. 1.11.0 修改：新增自动更新模块 `src/Platform/UpdateChecker.cs`、`src/Platform/UpdateInstaller.cs`、`src/Platform/UpdateSelfTest.cs` 与 `src/Ui/UpdateDialog.cs`。客户端读取程序目录的 `update-source.json`，优先请求自己 GitHub 仓库的 Releases API（不可用时回退到 Releases 页面重定向），下载前核对 SHA-256 并限制更新包路径与体积；更新时由当前程序复制出的临时更新器等待旧进程退出，备份被覆盖文件后替换并重启，任一步失败会还原旧版并重新启动。托盘气泡、关于页与反馈弹窗提供发现新版本、下载进度、安装与结果提示；版本号、更新说明、打包脚本与 README 同步更新。
17. 1.11.1 修改：版本说明仅保留 LumenGuard 自己的版本记录，移除旧版历史说明；关于页与帮助弹窗改为 LumenGuard 项目仓库、问题反馈与版本入口，不再展示原项目作者联系方式；清理源码、构建脚本和界面中重复的个人标识。本许可要求的版权声明、作者信息与上游来源仍完整保留在 `LICENSE`、本文件及程序集版权字段中。
18. 1.11.2 修改：修复当前帧率受 PresentMon 控制台输出攒批送达影响而出现虚假尖峰、低谷和短暂显示 `—` 的问题；`FrameAccumulator` 改用 PresentMon 的 `TimeInSeconds` 呈现时间戳统计最近 1 秒窗口，控制台数据到达时间仅用于判断超过 5 秒没有新帧。`MonitorService` 与 `PresentMonSource` 的帧回调同步传递呈现时间，自测新增呈现时间戳、攒批送达和过期窗口用例；平均 FPS、Low 帧与帧时间的计算没有改变。
19. 1.11.3 修改：悬浮窗新增可自定义文字颜色，`monitor.json` 增加 `HudTextColor` 字段，旧配置和非法值回退为默认浅色；悬浮窗设置对话框增加颜色选择按钮、实时预览和透明度联动，文字阴影根据颜色明暗自动选择深色或浅色。悬浮窗渲染、配置读写、设置页回调与自测同步更新。
20. 1.11.4 修改：新增屏幕准星功能，新增 `src/Crosshair` 模块与 `src/Ui/CrosshairDialog.cs`。设置保存到 `%AppData%\LumenGuard\crosshair.json`，支持十字 / 圆点、颜色、大小、粗细、透明度、相对主显示器中心的位置偏移与全局开关热键；准星窗口置顶透明、鼠标穿透、不抢焦点，热键按一次显示、再按一次隐藏。性能监视页工具栏加入「准星」设置入口，`monitor.json` 与 `crosshair.json` 的清除配置路径同步，自测新增准星绘制、位置、配置、对话框和热键切换用例。
21. 1.11.5 修改：软件内「版本说明」窗口改为打开时异步读取 GitHub Releases API 的已发布版本正文并动态排版为版本卡片，离线、限流或读取失败时回退内置版本说明。新增 `src/Core/ReleaseNotesFeed.cs` 处理发布列表、Markdown 转纯文本与回退；更新弹窗读取最新 Release 说明的逻辑不变；自测新增发布列表、草稿过滤、Markdown 清理与空数据回退用例。
22. 1.11.6 修改：新增 `src/Core/ReleaseNotesCache.cs`，联网成功取得 GitHub 版本说明后写入 `%AppData%\LumenGuard\release-notes.json`，版本说明窗口优先显示缓存，没有缓存才回退内置说明。检查更新成功与开始安装前都会把最新版本的 GitHub 说明写入缓存，同一版本再次获取时原地覆盖；成功取得整份发布列表时整体替换缓存，失败或空结果不会清空已有缓存。清除全部配置与清理列表同步包含该文件，自测新增缓存读写、覆盖优先级、失败保护、合并去重和损坏文件回退用例。

## 分发与许可义务

- 本软件及其修改版按 [Pavise 许可协议](LICENSE) 提供：可免费使用、修改与分发，**禁止销售**，包括出售拷贝、激活码、下载权限，作为收费商品 / 订阅服务的一部分，设置付费墙或付费解锁，以及预装于收费设备或镜像等。
- 分发时必须完整保留 `LICENSE`、本 `NOTICE.md`、版权声明与作者信息，并明确告知接收者本软件禁止销售、接收者同样受该协议约束。
- 若随包分发 `tools/PresentMon.exe`，还必须保留 `tools/LICENSE-PresentMon.txt` 中的 PresentMon MIT 许可与版权声明。PresentMon 是独立第三方工具，不在 Pavise 许可协议范围内。
- 本软件按「现状」提供，不附带明示或暗示担保；修改系统调度、电源、显示与驱动设置可能有副作用，使用风险由使用者自行承担。

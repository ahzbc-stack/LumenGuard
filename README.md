# LumenGuard（光域守护）

Windows 游戏资源调度、屏幕伽马调节与进程性能监视工具：把 Pavise 的游戏守护能力、GammaPal 的屏幕调节能力，以及只针对已添加软件、可在软件窗口内悬浮显示的性能监视合并到一套 C# WinForms 界面、一个托盘图标和一个后台进程中。当前版本 **1.11.6**。

> **下载安装包**：[LumenGuard-win64.zip](https://github.com/ahzbc-stack/LumenGuard/releases/latest/download/LumenGuard-win64.zip) · [SHA-256 校验文件](https://github.com/ahzbc-stack/LumenGuard/releases/latest/download/LumenGuard-win64.zip.sha256)  
> 这是编译好的程序压缩包，不是源码。不要使用仓库页的 **Code → Download ZIP** 或 Release 里的 **Source code (zip)**，那些是 GitHub 自动打包的源代码。

> **修改版声明**：LumenGuard 是基于 **Pavise 1.7.1** 源码的独立修改版，并集成了 **GammaPal** 的屏幕调节功能。本版使用全新的名称和图标，不代表原项目发布。按许可要求，完整的来源、版权与作者信息以及修改记录见 [NOTICE.md](NOTICE.md) 与 [LICENSE](LICENSE)。Pavise 许可协议**禁止销售**本软件及其修改版。

![LumenGuard 显示调节页](docs/guide-screen.png)

## 功能

### 一、游戏资源守护（继承自 Pavise）

- 目标游戏库与扫描导入：EXE、快捷方式、Steam / Epic / GOG / 育碧 / Riot / WeGame / 战网 / Xbox 游戏；支持强制接管。
- 三种全局模式：常规、竞技、极限，以及可逐项自定义的策略页。
- 对局期间将游戏进程提升为高优先级、提高磁盘 IO 与显卡调度优先级，并按 CPU 拓扑（混合架构、X3D、多处理器组）划分核心；后台进程按模式降级、迁移或压制。
- 智能保帧、后备提优（IFEO）、服务让路、后台 GPU 让位、双显卡核显分配、NVIDIA 驱动调优、Game DVR / 通知 / 电源计划切换与退出还原。
- 键鼠与中断：辅助功能按键关闭、HID 设备省电禁止、输入队列修复、指针精度增强关闭、鼠标 / 硬盘 / USB 中断亲和。
- 三项默认关闭的内存清理、系统体检、实时会话报告、白名单与反作弊专项。
- 游戏退出后按记录还原系统改动；程序异常退出时下次启动继续还原。
- 游戏库条目在游戏运行时显示所选性能指标（见下一节），未运行时只显示「未运行」。

![LumenGuard 游戏库页](docs/guide-library.png)

### 二、显示调节（集成自 GammaPal）

![LumenGuard 概览页](docs/guide-overview.png)

- **六项实时调节**：亮度 0–200%、对比度 0–200%、伽马 0.30–3.00、红 / 绿 / 蓝三通道各 0–200%。拖动即时写入当前目标的显卡输出伽马表。
- **多显示器**：默认作用于「所有显示器」，也可以从右上角目标菜单只调某一台；每台显示器分别记住参数。
- **预设与全局热键**：保存当前参数为命名预设；每个预设可录制任意键盘按键或组合（如 `F9`、`Ctrl+Alt+B`、`Ctrl+Alt+Shift+F12`）。点击预设应用，右键可应用、用当前参数覆盖、编辑或删除。
- **热键录制校验**：录制时自动注销本程序热键，检测重复分配与被其它程序占用的组合（Win32 1409），纯修饰键、鼠标键和不合法按键会被拒绝。
- **固定亮度热键**：`Ctrl+Alt+↑` / `Ctrl+Alt+↓` 微调当前目标亮度 ±5%；如果预设占用了相同组合，预设优先。
- **系统托盘**：托盘菜单新增「显示调节」子菜单，可打开页面、应用预设（作用于全部显示器）或恢复全部显示器默认。关闭主窗口仍然收进托盘继续生效。
- **显示设备变化自动重放**：收到显示器热插拔 / 分辨率变化消息后重新枚举显示器，并回放仍有效的非默认参数。
- **启动与退出策略**：可选项「启动时应用上次设置」「退出时还原原始伽马表」「开机自启」。程序启动时读取每台显示器的原始伽马表，退出时按选项写回。
- **旧配置自动导入**：首次运行时，如果数据目录中没有 `screen.json`，会自动读取 `%LocalAppData%\GammaPal\settings.json`，导入其中的选项、各显示器参数以及预设和热键。
- **不依赖 DDC/CI**：只调整显卡输出伽马表，因此不需要显示器支持 DDC/CI，也不会更改硬件背光。

![LumenGuard 关于页](docs/guide-about.png)

### 三、性能监视（只针对已添加的软件）

![LumenGuard 性能监视页](docs/guide-monitor.png)

- **白名单式监控**：只有「性能监视」页中添加的软件，以及游戏库中添加的游戏，会被采集和显示指标；其它程序不会出现在监控列表，也不会保存其性能数据。
- **运行才显示**：添加的软件运行时显示所选字段；未运行时保留条目并显示「未运行」，指标显示 `—`。打开软件后自动开始采集，不打开不统计。
- **实时指标**：CPU 使用率（整机归一化）、GPU Engine 利用率汇总、当前 FPS、平均 FPS、1% Low、0.1% Low、平均帧时间、内存占用与进程数。
- **自定义字段与顺序**：在「性能监视」页点「显示字段」，勾选要显示的指标并用上移 / 下移调整顺序；该配置同时用于「游戏库」中正在运行的游戏条目。默认显示 CPU、GPU、FPS、1% Low。
- **只显示运行中**：默认只列出正在运行的已添加软件；取消勾选后可查看和管理全部已添加条目（最多 48 个）。
- **添加方式**：从正在运行且有窗口的用户程序中选择（可多选），或直接选择 EXE 文件。
- **帧率来源**：随程序附带 PresentMon 1.10.0 控制台组件（`tools\PresentMon.exe`）。PresentMon 只订阅已添加软件的可执行文件名，监视服务再按可执行文件完整路径与 PID 做二次过滤，其它进程的帧事件直接丢弃。
- **窗口内悬浮显示**：点工具栏「悬浮窗」开启后，在已添加软件位于前台时，把所选字段以**纯文字**显示在该软件窗口的客户区内；默认位于右上角，两列、中等字号、82% 文字透明度、18 px 边距、浅色文字。
- **纯文字、无底框**：悬浮窗不再绘制面板背景、边框、图标、Logo、标题或其它装饰，只绘制指标文字；文字颜色可自定义，阴影按文字明暗自动选择深色或浅色，以提高在明暗画面上的可读性。没有按键或鼠标交互，点击直接穿透到下方软件。
- **悬浮窗自定义**：可设置左上 / 右上 / 左下 / 右下四个角、0–200 px 水平 / 垂直边距、35–100% 文字透明度、小 / 中 / 大三档字号、单列 / 两列排列以及任意文字颜色；设置窗口内提供实时颜色预览；悬浮窗显示的字段和顺序与「显示字段」一致。
- **悬浮窗边界**：只跟随已添加软件（含游戏库游戏）的前台窗口，切换到其它程序、桌面或 LumenGuard 自身时自动隐藏；不向目标程序注入 DLL、不修改目标窗口、不抢占焦点，鼠标可穿透。独占全屏（Exclusive Fullscreen）游戏通常无法显示外部置顶悬浮窗，请改用无边框窗口或窗口化模式。

![LumenGuard 悬浮窗设置](docs/hud-dialog-preview.png)

### 四、自动更新

- **独立的 LumenGuard 更新源**：程序读取同目录 `update-source.json` 中的 `github_repo`，从 LumenGuard 自己的 GitHub Releases 获取最新正式版；不再连接上游 Pavise 版本源。
- **自动提醒**：启动约 6 秒后检查一次，之后每 6 小时检查；发现新版本会显示托盘气泡，点击气泡即可打开更新弹窗。关于页和「帮助与支持」弹窗中也可以手动检查。
- **软件内自动安装**：点击「立即更新」后依次显示下载进度、SHA-256 校验、解压和安装状态。旧进程退出后由独立更新器替换文件并重新启动，不需要手动下载或覆盖。
- **校验与回滚**：更新包的 SHA-256 必须与 GitHub Release 附件的 `digest` 或 `LumenGuard-win64.zip.sha256` 一致；解压时拒绝越界路径并限制条目数与体积，解压后核对 `LumenGuard.exe` 文件版本。替换前备份被覆盖文件，任一步失败都会还原旧版并重新启动。
- **结果反馈与数据保留**：更新成功或失败会在重新启动后通过托盘气泡提示；用户数据仍在 `%AppData%\LumenGuard`，更新工作目录与被覆盖文件备份位于 `%LocalAppData%\LumenGuard\Updates`。
- **版本说明读取与缓存**：点击「查看版本说明」时异步读取 GitHub Releases 中已发布版本的正文并按新到旧显示；直接编辑 GitHub 上的 Release 说明后，重新打开版本说明窗口即可看到。联网成功后完整写入 `%AppData%\LumenGuard\release-notes.json`，之后优先显示这份 GitHub 缓存；离线、限流或读取失败时也先显示上次成功的缓存，只有从未成功取得过才回退到内置版本说明。每次检查更新成功及开始安装前，都会把最新版本的 GitHub 说明写入缓存，因此升级后离线启动也能看到新版本说明；清除全部配置会同步清除缓存。

![LumenGuard 软件更新弹窗](docs/update-dialog-preview.png)

### 五、准星

- **屏幕准星**：在「性能监视」页工具栏点击「准星」进行设置；支持**十字**与**圆点**两种形状，颜色可任选，大小 2–200 px、十字粗细 1–20 px、透明度 10–100%。
- **位置可调**：水平 / 垂直位置是相对主显示器中心的偏移（-4000～+4000 px），准星会被限制在当前桌面范围内，多显示器偏移到副屏时不会跑出桌面。
- **热键开关**：默认热键 `Ctrl+Alt+X`，按一次显示准星，再按一次隐藏；可在准星设置里重新录制热键。准星始终置顶、鼠标穿透、不抢焦点，启动时默认隐藏。
- **配置保存**：颜色、形状、大小、粗细、透明度、位置偏移和热键保存到 `%AppData%\LumenGuard\crosshair.json`；恢复默认或清除全部配置时同步清除。

![LumenGuard 准星设置](docs/crosshair-dialog-preview.png)

## 快速开始

1. 运行 `LumenGuard.exe`。程序以管理员权限启动（用于进程调度、系统设置与 PresentMon 帧采集）；关闭按钮只隐藏到系统托盘，可在托盘右键菜单中真正退出。
2. 在左侧「显示调节」页调好画面；预设可点「＋ 保存当前」并直接按下想用的按键完成绑定。
3. 在「性能监视」页点「添加软件」或「选择 EXE」，把要监视的软件加入列表；点「显示字段」自定义显示项与顺序；点「悬浮窗」设置窗口内悬浮显示（默认已开启）。
4. 启动已添加的软件并让它位于前台，悬浮条会跟随其窗口显示；切换到其它软件时悬浮条自动隐藏。
5. 在「游戏库」添加游戏，或在「设置」中打开开机自启；右上角可切换全局资源模式。
6. 真正退出程序时，默认会将显示器还原为 LumenGuard 启动前读到的原始伽马表，并停止 PresentMon 采集与悬浮窗。

### 命令行参数

| 参数 | 说明 |
|---|---|
| `--minimized` / `--autostart` | 启动后直接隐藏到托盘（开机自启使用） |
| `--screen-selftest [报告路径]` | 无界面运行显示调节、性能监视、自动更新、启动任务与界面自测，写出文本报告 |
| `--update-selftest [报告路径]` | 无界面运行自动更新自测（配置解析、下载校验、解压安全、替换回滚、独立更新器进程），写出文本报告 |
| `--shot-update <png>` | 离屏渲染软件更新弹窗，用于文档截图 |
| `--shot-hud <png>` | 离屏渲染悬浮窗设置对话框，用于文档截图 |
| `--shot-crosshair <png>` | 离屏渲染准星设置对话框，用于文档截图 |
| `--apply-update <计划文件> [工作目录]` | 更新器内部入口，由自动更新启动；第三个参数仅供自测隔离工作目录，不建议手动调用 |
| `--screenshot <png> <pageIndex> [zh] [preview]` | 离屏渲染指定页面，用于文档截图；显示调节为 `11`，性能监视为 `12`，游戏库为 `1` |
| `--genicon` / `--geniconpng <png> [mode]` | 生成图标文件 |

## 与上游及旧版 GammaPal 的关系

| 项目 | 说明 |
|---|---|
| 修改来源 | 以 Pavise 1.7.1 的全部源码与功能为基础 |
| 屏幕调节来源 | 用户工作目录中的 GammaPal 源码（伽马曲线、显示器管理、预设 / 热键逻辑与界面交互） |
| 程序名称 / 图标 | 改为 LumenGuard 与新的光源刻度图标，不再使用 Pavise 的名称、图标或 UI 标识发布 |
| 数据目录 | `%AppData%\LumenGuard`（原先 Pavise 为 `%AppData%\Pavise`） |
| 注册表 | `HKCU\Software\LumenGuard`（与上游分开） |
| 单实例与退出事件 | 独立的 `LumenGuard_*` 事件；首次启动时如检测到仍在运行的旧版 Pavise，会先请求其正常退出，避免争抢热键和资源 |
| 开机自启任务 | 计划任务名改为 `LumenGuard`；替换旧版后需在新设置中重新开启自启 |
| 旧 Pavise 配置 | 首次运行时将旧版数据目录中的游戏库、白名单、规则和游戏档案**复制**到 LumenGuard 数据目录（不覆盖已有文件、不改动旧目录）；注册表开关、界面偏好与系统设置不迁移，需要在新设置中重新确认 |
| GammaPal 配置 | 首次运行且没有 `screen.json` 时自动导入一次；之后只使用 `screen.json` |
| 自动更新 | 改为 LumenGuard 自己的可配置更新源（`update-source.json`），不再检查上游 Pavise 版本；1.11.0 起支持软件内下载、校验、替换和回滚 |
| 性能监视 | 从 1.9.0 开始新增；仅覆盖「性能监视」页已添加软件和游戏库游戏及其子进程，其它程序不采集、不显示、不保存 |
| 帧采集组件 | PresentMon 1.10.0 控制台（Intel，MIT 许可），位于 `tools\PresentMon.exe`；许可文本见 `tools\LICENSE-PresentMon.txt` |

## 数据位置

- 默认数据目录：`%AppData%\LumenGuard`。
  - `screen.json`：显示调节选项、各显示器参数、预设与热键。
- `monitor.json`：已添加的软件列表（名称、EXE 路径、是否包含子进程）、显示字段及顺序、是否只显示运行中，以及悬浮窗开关、位置、边距、文字颜色、文字透明度、字号与列数。旧版设置首次加载时会自动补齐默认悬浮窗选项（文字颜色默认浅色）。 
  - `LumenGuard.log`、游戏库、白名单、策略规则等。
- 在 `LumenGuard.exe` 同目录放置空文件 `LumenGuard.portable` 可切换为便携模式（数据保存在程序目录）。
- 界面与功能开关：`HKCU\Software\LumenGuard`。
- 自动更新工作目录：`%LocalAppData%\LumenGuard\Updates`。`backups\` 保存被更新覆盖的旧文件（保留最近 3 份）；`update.log` 为更新器日志；`result.json` 为更新结果，重启后读取并删除；`downloads\`、`staging\`、`plans\`、`runner\` 为下载包、临时解压、更新计划和更新器副本，一天前的临时项会在启动时清理。
- 准星设置：`%AppData%\LumenGuard\crosshair.json`，保存准星形状、颜色、大小、粗细、透明度、位置偏移与显示 / 隐藏热键。
- 版本说明缓存：`%AppData%\LumenGuard\release-notes.json`，保存最近一次从 GitHub Releases 成功取得的版本说明；没有缓存时使用程序内置说明。
- 显示调节设置写入是先在临时文件写完，再替换目标文件，避免写到一半损坏。
- 「恢复全部显示器默认」会把目标显示器写回 LumenGuard 启动时保存的原始伽马表；「设置 → 清除全部配置」会在删除配置前停止显示热键、还原显示设置，并停止性能监视与 PresentMon。
- 性能监视不会建立历史数据库：除 `monitor.json` 中的添加列表、字段偏好与悬浮窗设置外，运行指标只保存在内存中；应用退出或移除软件后不保留该次运行的帧统计。
- 悬浮窗是独立于目标程序的置顶透明窗口，不是游戏内覆盖层：它只依据命中已添加软件前台窗口的屏幕矩形定位，不会读取或绘制目标程序内部界面。窗口最小化、被其它程序切到前台或处于独占全屏时，悬浮窗不会显示。

## 热键与边界说明

- 预设热键是全局热键，热键或托盘点按应用预设时作用于**全部显示器**；在「显示调节」页直接点击预设则作用于当前目标（所有显示器或选中的那一台）。
- 单键（如 `F9`、`J`）为全局独占热键，按下时不会输入到其它程序。若从旧 GammaPal 配置导入了无修饰单键，例如示例中的 `J` / `O`，它们会被保留并注册；如不希望占用，请在「显示调节」页右键该预设 →「编辑名称 / 热键…」修改或清除。
- 打开保存 / 编辑预设对话框期间会临时注销本程序全部全局热键，因此可以在名称框正常输入。
- 伽马表是显卡输出设置，不是显示器硬件背光，也不省电；开启 HDR 时 Windows 或显卡驱动可能拒绝写入，此时页面状态栏会显示失败原因和 Win32 错误码。
- 锁屏、切换用户、驱动重置或部分全屏独占游戏可能重置伽马表；本程序会在显示设置变化消息后重新应用已保存的非默认参数。
- 继承自 Pavise 的限制同样存在：部分反作弊、VBS、缓存清理与驱动项修改可能有副作用，请只在自己的电脑上使用并先了解风险。
- 性能监视边界：只有游戏库游戏和「性能监视」页已添加的软件会进入统计；其它程序即使正在运行或全屏显示，也不会出现在监控列表、游戏库指标或本程序的任何性能数据中。
- FPS 统计口径：当前 FPS 按 PresentMon 的呈现时间戳，取最近 1 秒画面呈现窗口内的帧间隔换算；ETW / 控制台 stdout 攒批送达不会改变统计窗口。平均 FPS、1% Low、0.1% Low 与平均帧时间基于本次运行已采集的帧；1% Low / 0.1% Low 分别为最慢 1% / 0.1% 帧的平均帧时间换算成 FPS。超过 5 秒没有新帧时当前 FPS 显示 `—` 而不是 0。会话样本超过 12 万帧时会隔帧抽样以控制内存，极长对局的 Low 帧为近似值。
- 悬浮窗仅在目标软件处于前台且已通过路径 / PID 归属校验时出现；受保护内容（DRM 视频、部分独占全屏或反作弊保护窗口）可能挡住或无法显示外部悬浮窗，这是外部悬浮方案的边界，不会通过注入绕过。
- FPS 依赖 PresentMon 的 ETW 呈现事件：需要管理员权限，且受 Windows、驱动与游戏呈现方式影响。开启帧生成（DLSS FG / FSR FG）时记录的是实际呈现给桌面的帧率；部分反作弊或保护进程可能限制采集。若 PresentMon 不可用，CPU / GPU / 内存仍可显示，FPS 与 Low 帧显示 `—`。
- GPU 百分比按进程汇总各 GPU 引擎利用率并截断到 100%；不同显卡驱动的 GPU Engine 计数器可用性可能不同。CPU 百分比按整机逻辑处理器归一化，多进程软件合计可超过 100%。

## 自动更新与发布

### 1. 配置更新源

编辑 [update-source.json](update-source.json)，把 `github_repo` 改成发布 LumenGuard 的 GitHub **公开**仓库，格式为 `用户名/仓库名`（也接受完整 `https://github.com/...` 地址或带 `.git` 的地址）；其余两项保持默认：

```json
{
  "github_repo": "你的GitHub用户名/LumenGuard",
  "asset_name": "LumenGuard-win64.zip",
  "checksum_asset_name": "LumenGuard-win64.zip.sha256"
}
```

`_comment` 字段仅用于说明，程序会忽略。`update-source.json` 必须与 `LumenGuard.exe` 放在同一目录；`dotnet build` 和发布打包都会把它复制到输出目录。本仓库当前已配置为 `ahzbc-stack/LumenGuard`，可直接发布；如果你 fork 后改用别的仓库，只需把 `github_repo` 改成自己的。若仍是占位地址 `OWNER/LumenGuard`，更新弹窗会提示“更新源尚未配置”，不会发起更新。仓库和 Release 必须公开，当前版本不保存 GitHub 访问令牌。

### 2. 发布步骤

1. 同步版本号：`src\Program.cs` 的 `App.Version`、`src\AssemblyInfo.cs` 的 `AssemblyVersion` / `AssemblyFileVersion` / `AssemblyInformationalVersion`、`version.json`，并把本次改动写入 `src\Core\ReleaseNotes.cs`。
2. 在项目根目录运行：

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 -Build
   ```

   已安装 PowerShell 7 时也可用 `pwsh -File scripts\package-release.ps1 -Build`。脚本会检查版本号一致、编译、按发布结构打包，生成：
   - `dist\LumenGuard-win64.zip`：GitHub Release 附件，固定名称；
   - `dist\LumenGuard-win64.zip.sha256`：校验附件，固定名称；
   - 同时在项目上一级目录（本机为 `D:\dshwork\`）生成 `LumenGuard-<版本>-win64.zip` 便于手动分发。
3. 在 GitHub 创建 Release，Tag 使用 `v<版本>`（例如 `v1.12.0`），把上述两个 `dist\` 文件作为附件上传，更新说明写在 Release body 中。不要勾选 prerelease 或 draft；自动更新只读取最新正式版。程序优先使用 GitHub Release API 返回的附件 `digest`，没有时再读取 `.sha256` 附件，所以两份都应上传。
4. 已安装 1.11.0 的用户在启动后（或手动点击“检查并安装更新”）会收到提醒，点击“立即更新”即可自动完成下载、校验、替换和重启。

> **1.10.1 用户必须先手动安装一次 1.11.0。** 1.10.1 没有内置自动更新器，且当时更新检查被禁用；从 1.11.0 起才会自动发现后续版本。

### 3. 更新流程与安全边界

- **检查**：优先请求 `https://api.github.com/repos/<repo>/releases/latest`；API 不可用时回退到 `https://github.com/<repo>/releases/latest` 的重定向，再按 tag 构造附件地址。
- **下载**：只接受 HTTPS，只信任 `github.com` / `githubusercontent.com` / `githubassets.com` 和内置的 GitHub 代理镜像；直连失败时依次尝试 `ghproxy.net`、`gh-proxy.com`、`ghfast.top`，每条线路下载的内容都必须与 SHA-256 匹配才会采用。
- **安装**：当前 `LumenGuard.exe` 会复制自身为临时更新器，把安装目录、解压目录、备份目录和等待 PID 写入更新计划后启动；旧进程正常退出后，更新器等待其退出（最多 60 秒），逐个备份被覆盖文件再替换，最后再次核对安装后的主程序 SHA-256 并启动新版本。
- **回滚**：备份失败、文件占用、复制失败或主程序校验失败都会还原已替换文件并删除本次新增文件，然后重新启动旧版本；失败原因写入 `update.log`，并通过 `result.json` 在重启后提示。
- **安全边界**：当前没有代码签名与增量更新，依赖 HTTPS、GitHub 发布的 SHA-256 和可执行文件版本匹配；能写入安装目录的人也能修改 `update-source.json`。需要更强的来源认证时，建议给发布 exe 做 Authenticode 签名，并在后续版本加入签名校验。
- **自测**：`LumenGuard.exe --update-selftest report.txt` 运行更新模块自测；`--screen-selftest` 也已包含更新模块测试。

## 构建

### 方式一：Visual Studio 解决方案

用 Visual Studio 打开 [LumenGuard.sln](LumenGuard.sln)，选择 `Debug` 或 `Release`、`Any CPU`，按 F5 或「生成解决方案」。工程文件是 [LumenGuard.csproj](LumenGuard.csproj)，目标框架为 `.NET Framework 4.7.2`，不依赖 NuGet 包；需要安装 Visual Studio 的「.NET 桌面开发」工作负载与 .NET Framework 4.7.2 目标包。也可以直接用命令行构建：

```powershell
dotnet build LumenGuard.sln -c Release
```

生成的 `LumenGuard.exe` 位于 `bin\Release\net472\`（Debug 为 `bin\Debug\net472\`）。`tools\PresentMon.exe` 与 PresentMon 许可、`LICENSE`、`NOTICE.md`、`version.json`、`update-source.json` 会自动复制到输出目录，可直接在 Visual Studio 中调试运行。管理员权限与 PerMonitorV2 DPI 清单位于 [app.manifest](app.manifest)，程序图标使用项目根目录的 `LumenGuard.ico`。

本机已用 `dotnet build`（.NET SDK 11.0.101）验证解决方案构建：**0 警告、0 错误**。自动更新测试与完整自测结果见下方「验证」一节。

### 方式二：无需 Visual Studio 的脚本构建

只使用 Windows 自带的 .NET Framework 4.x C# 编译器（`csc.exe`），同样不需要 NuGet 包：

```cmd
build.cmd
```

输出为项目目录下的 `LumenGuard.exe` 与 `LumenGuard.ico`。发布或搬运时请同时保留 `tools` 目录（PresentMon 与许可）和 `update-source.json`（更新源配置）；正式发布包请用 `scripts\package-release.ps1 -Build` 生成。`dev.cmd` 可结束旧实例、构建并启动；`dev.cmd test` 会构建并运行下面的 `--screen-selftest` 自测（会短暂创建并删除 `LumenGuard` 计划任务、短暂写入并还原显示器伽马表，并短暂启动 PresentMon）。

解决方案、工程与源码入口：

```text
LumenGuard.sln                    Visual Studio 解决方案
LumenGuard.csproj                 .NET Framework 4.7.2 WinForms 工程（SDK 风格）
app.manifest                      管理员权限与 PerMonitorV2 DPI 清单
LumenGuard.ico                    程序图标
src/
├─ Program.cs                    启动、单实例、托盘与退出链
├─ Screen/                       屏幕调节核心模块
│  ├─ ScreenModels.cs            参数、预设、设置与限额
│  ├─ ScreenCurve.cs             3×256 伽马表生成（与 GammaPal 相同公式）
│  ├─ ScreenDisplayManager.cs    显示器枚举、HDC、读写与原始值缓存
│  ├─ ScreenStore.cs             screen.json 持久化与 GammaPal 旧配置导入
│  ├─ ScreenService.cs           应用、预设、热键分发、热插拔、退出还原
│  ├─ ScreenHotkeys.cs           热键格式校验、注册与探测
│  ├─ ScreenControls.cs          自绘滑块、预设列表、热键录制框
│  ├─ ScreenDialogs.cs           保存 / 编辑预设对话框
│  └─ ScreenSelfTest.cs          --screen-selftest 总入口（显示调节、热键、启动任务等）
├─ Monitor/                      性能监视核心模块（仅已添加软件）
│  ├─ MonitorModels.cs           指标目录、字段设置、已添加软件列表与 monitor.json
│  ├─ FrameAccumulator.cs        当前 / 平均 FPS、1% Low、0.1% Low、帧时间
│  ├─ PdhGpuSampler.cs           GPU Engine 计数器按 PID 汇总
│  ├─ PresentMonSource.cs        PresentMon 启动、CSV 解析与输出线程
│  ├─ MonitorService.cs          只按已添加软件 / 游戏库路径解析 PID、采样、清理与热插拔
│  ├─ MonitorOverlay.cs          置顶、鼠标穿透、只跟随已添加软件前台窗口的指标悬浮窗
│  ├─ MonitorHudDialog.cs        悬浮窗位置 / 边距 / 文字透明度 / 字号 / 列数设置
│  ├─ MonitorControls.cs         性能监视列表与字段排序列表控件
│  ├─ MonitorDialogs.cs          显示字段选择对话框
│  ├─ MonitorSelfTest.cs         性能监视自测
│  └─ ...
├─ Ui/Pages/PanelForm.ScreenPage.cs   显示调节页面
├─ Ui/Pages/PanelForm.MonitorPage.cs  性能监视页面
├─ Crosshair/
│  ├─ CrosshairSettings.cs       准星设置、配置读写、绘制与位置计算
│  ├─ CrosshairService.cs        准星置顶透明窗口与全局热键开关
│  └─ CrosshairSelfTest.cs       准星自测
├─ Ui/CrosshairDialog.cs         准星设置弹窗
├─ Platform/UpdateChecker.cs     自动更新源、版本比较、GitHub 下载与 SHA-256 校验
├─ Platform/UpdateInstaller.cs   更新解压、替换、备份、回滚与重启
├─ Platform/UpdateSelfTest.cs    自动更新自测
├─ Ui/UpdateDialog.cs            软件内更新弹窗
├─ Core/ReleaseNotesFeed.cs      GitHub Releases 版本说明读取、Markdown 清理与内置回退
├─ Core/ReleaseNotesCache.cs     GitHub 版本说明本地缓存（release-notes.json）
├─ scripts/package-release.ps1   发版打包脚本
├─ update-source.json            更新源配置（github_repo 等）
tools/
├─ PresentMon.exe                PresentMon 1.10.0 控制台（官方 MIT 发布二进制）
└─ LICENSE-PresentMon.txt        PresentMon 许可文本
└─ ...                           其余为 Pavise 原有功能模块
```

## 验证

1.10.1 的完整测试结果：**161 项通过，0 项失败**（以管理员身份运行，报告见 [docs/selftest-screen.txt](docs/selftest-screen.txt)）。

当前版本的自动更新与回归验证：

- 运行 `LumenGuard.exe --update-selftest docs\selftest-update.txt`：**60 项通过，0 项失败**，报告见 [docs/selftest-update.txt](docs/selftest-update.txt)。
- 以非管理员测试构建运行完整 `--screen-selftest`：**240 项通过，2 项失败**；两项失败为 `startupTask.create`（创建计划任务被拒绝）和 `monitorReal.helperStarted`（PresentMon 启动 trace session 被拒绝），均由当前会话未提权导致，全部自动更新测试通过。以管理员身份运行时完整套件预期为 242 项通过，需在提权会话中复验。
- 单独的本地端到端验证：测试进程调用真实 `StartInstall` 后退出，独立更新器完成备份、替换、清理并重新启动新程序，新程序写出启动标记；文件哈希、备份、结果文件与清理状态均核对通过。

1.10.1 完整自测的覆盖内容：

```powershell
.\LumenGuard.exe --screen-selftest docs\selftest-screen.txt
```

结果：**161 项通过，0 项失败**（退出码 0）。报告见 [docs/selftest-screen.txt](docs/selftest-screen.txt)。覆盖内容：

- 伽马曲线：恒等曲线、默认参数、公式逐点对照、上下界截断、8 组参数下逐通道单调性；
- 热键：格式、合法性、保留键、键名；真实注册、消息分发与注销；
- 设置：DataContract JSON 保存 / 重载、损坏文件回退、旧 GammaPal 配置（对象与数组两种显示器写法、预设热键、坏热键清理、已导入后不重复导入）、旧 Pavise 数据文件复制（不覆盖已有目标）；
- 业务：实时字段、预设应用、全部 / 单台目标、恢复默认、亮度微调、预设增删改、重复热键拒绝；
- 真实显示器：枚举、读取原始伽马表、写入、回读比对、刷新后缓存保留、还原并回读；
- 真实显示服务：用临时配置启动 `ScreenService`，验证启动时应用非默认参数、实时字段写入，以及正常关闭后完整还原原始伽马表；
- 界面集成：页面构建、滑块事件、选项开关、预设应用后的滑块同步、单台 / 全部目标切换、恢复默认按钮、预设对话框录制单键与空名称校验、热键录制框、托盘子菜单及应用预设；
- 显示预设右键菜单：关闭菜单时不释放对象、下次打开时安全替换；并在自动化测试中真实执行「删除 → 确认对话框 → 删除预设 → 原生 OnItemClicked 收尾」路径（对应 1.9.1 修复的「点击删除后软件退出」问题）；
- 开机自启：真实创建并删除 `LumenGuard` 计划任务；
- 性能监视数学：当前 / 平均 FPS、1% Low、0.1% Low、帧时间、无新帧不显示 0、12 万帧后的抽样与重置；
- 字段与设置：字段格式、默认字段、字段顺序与勾选保存、`monitor.json` 保存 / 重载 / 损坏回退、重复条目与无效字段清洗；
- PresentMon CSV：真实 1.10 表头、Dropped 过滤、`msBetweenPresents` 缺失时回退显示间隔、带逗号的带引号字段；
- 性能监视服务：无已添加软件运行时 PresentMon 不启动；添加正在运行的本程序后开始采样；按 PID 归属把帧时间送入聚合器并得到合理的平均帧率、帧时间与 Low 帧；移除后快照清空、PresentMon 停止、设置落盘；
- 性能监视界面：仅显示运行中的已添加软件、详情数值、切换「只显示运行中」、自定义字段后刷新、字段选择对话框的重排 / 勾选 / 保存；
- 悬浮窗：旧版 monitor.json 自动补齐默认值、设置读写与范围截断、四角定位与边距、小窗口内边界限制、悬浮窗设置对话框取值，以及用真实测试窗口验证已添加进程窗口上的悬浮窗显示、原生窗口边界与 `UpdateLayeredWindow` 结果、未添加 PID 不显示；逐像素检查悬浮窗四角与空白处完全透明、仅文字区域有不透明像素（对应 1.10.1 的纯文字要求）。
- 自动更新（1.11.0 新增，见单独报告）：更新源配置解析与占位提示、版本比较、Release JSON 解析（附件 digest / `.sha256`）、更新包根目录与版本校验、zip-slip 路径拒绝、SHA-256 不匹配拒绝、本地 HTTP 下载、替换与备份、锁定文件触发回滚、独立更新器进程与重启结果。
- 版本说明（1.11.5 新增）：GitHub Releases 列表读取、草稿与空正文过滤、Markdown 标题 / 列表 / 粗体 / 链接转纯文本、发布日期格式化、空数据回退内置说明。
- 版本说明缓存（1.11.6 新增）：GitHub 版本说明写入 `release-notes.json` 并重载、无缓存回退内置说明、缓存优先覆盖内置说明、成功整份替换、空结果保留旧缓存、更新检查合并最新版本、同版本重新编辑后覆盖去重、失败结果不污染缓存与损坏 JSON 安全回退。
- 准星（1.11.4 新增）：默认值、非法值归一化与 crosshair.json 读写，十字 / 圆点绘制与透明度，主屏中心 / 偏移 / 边缘限制 / 副屏位置计算，设置对话框字段与热键必填校验，以及通过真实窗口消息触发显示 / 隐藏切换。

说明：本机测试环境中的 PresentMon 进程启动、命令行参数和文件清除已验证；由于自动化会话的桌面合成不产生可捕获的 PresentMon 帧，帧时间进入监视服务的完整链路使用自测注入帧验证，PresentMon 真实字节流格式与解析使用自测 CSV 验证。

另已使用 `--screenshot` 生成显示调节页、概览页、显卡页、关于页、游戏库页与性能监视页的 PNG，核对新名称、新图标、字体、布局与 DPI 缩放；更新弹窗、悬浮窗设置与准星设置截图分别由 `--shot-update`、`--shot-hud`、`--shot-crosshair` 生成，见 [docs/update-dialog-preview.png](docs/update-dialog-preview.png)、[docs/hud-dialog-preview.png](docs/hud-dialog-preview.png)、[docs/crosshair-dialog-preview.png](docs/crosshair-dialog-preview.png)。

## 许可与声明

- 许可协议：[LICENSE](LICENSE)（Pavise 许可协议）。允许免费使用、修改与分发；**禁止任何形式的销售、付费墙、付费下载或以此换取对价**。
- 分发本软件或其修改版时，必须完整保留 `LICENSE`、`NOTICE.md`、版权与作者信息，并明确告知接收者禁止销售。
- 完整的上游来源、版权与作者信息以及修改记录见 [NOTICE.md](NOTICE.md) 与 [LICENSE](LICENSE)。
- PresentMon：Copyright (C) 2017-2023 Intel Corporation，MIT 许可；本程序仅随包附带未修改的 1.10.0 x64 控制台二进制及其许可文本（`tools\LICENSE-PresentMon.txt`）。PresentMon 是独立第三方工具，不在 Pavise 许可协议范围内，按自身 MIT 许可分发。

# 开发与构建

## 环境

- Windows 11 22H2（22621）及以上，x64
- .NET 10 SDK
- PowerShell 7（`pwsh`），构建时生成第三方许可文本与运行仓库脚本使用
- 可选：Inkscape 命令行（`inkscape` 在 PATH 中），仅在修改 `assets/icon.svg` 后重建图标与横幅时需要
- 可选：Inno Setup 6（CI 固定 6.7.1），用于本地生成安装器
- `winapp` CLI 0.8.0+，用于 Windows Sandbox UI 自动化检查

技术栈为 .NET 10、WinUI 3（Windows App SDK）、xunit 和 Inno Setup。项目不使用 MVVM，页面保持 code-behind。

## 构建与测试

```powershell
dotnet build WithWindows.sln -p:Platform=x64
dotnet format WithWindows.sln --verify-no-changes --no-restore
dotnet test tests/WithWindows.Core.Tests/WithWindows.Core.Tests.csproj -p:Platform=x64
```

格式校验依赖前一条构建完成还原。常驻实例会锁住可执行文件，构建前先退出应用。

CI 与发布工作流先显式还原，再以 `--no-restore` 构建与发布，避免工具链在构建阶段隐式改变依赖图。仓库不提交 `packages.lock.json`：普通构建与单文件发布使用不同的 NuGet 还原图（发布会加入运行时与链接任务包），同一锁文件会相互覆盖。依赖可复现性由 `Directory.Packages.props` 的精确版本、`actions/setup-dotnet` 读取 `global.json`、固定 Action SHA 与 Inno Setup 版本保证；Dependabot 按 NuGet 与 GitHub Actions 分组更新。

单文件发布需要 `SelfContained=true` 与 `PublishSingleFile=true` 的专用还原；CI 会在发布前单独执行该还原，避免复用普通构建还原而缺少 Windows App SDK 原生运行库。

`WithWindows.App.csproj` 会在 `CreateWinRTRegistration` 前重置旧的 WinRT 合并清单，避免普通构建后单文件发布复用不含 `loadFrom` 重定向的 `app.manifest`；发布流程仍以 `scripts/test-published-exe.ps1` 运行 `--smoke` 作为最终可启动校验。

CI 与发布工作流在单文件发布后运行 `pwsh scripts/test-published-exe.ps1 -ExePath <exe>`：脚本执行 `WithWindows.exe --smoke`，校验退出码为 `0` 且日志出现“冒烟完成”，避免只检查文件存在而放行不可启动的产物。

构建会把第三方许可原文从 NuGet 包缓存复制到输出目录的 `Assets\Notices\Licenses`，供设置页离线查看；便携包和安装器随包分发这些文件。许可脚本会从 `src/WithWindows.App/obj/project.assets.json` 读取实际还原出的依赖版本，并校验 `src/WithWindows.App/Assets/Notices/third-party-notices.json` 中的应用版本、全部组件的 `packageId` 与版本，以及 `THIRD_PARTY_NOTICES.txt` 对应的组件版本行；修改组件版本或许可证时，同步更新这些文件。

## 运行

```powershell
dotnet run --project src/WithWindows.App/WithWindows.App.csproj -p:Platform=x64
```

也可以直接运行：

```powershell
& "src/WithWindows.App/bin/x64/Debug/net10.0-windows10.0.22621.0/win-x64/WithWindows.exe"
```

应用支持 `WithWindows.exe --exit`：它向已运行实例发送优雅退出请求，等待实例完成数据收尾并释放单实例互斥体后返回。安装器升级前使用该通道，避免直接结束进程造成草稿或会话状态丢失。

界面自检：

```powershell
winapp ui inspect -a WithWindows -i
winapp ui screenshot -a WithWindows
```

自动化 UI 回归默认在 Windows Sandbox 中运行，不移动宿主机鼠标，也不关闭宿主机实例：

```powershell
# 默认自动发布当前源码并测试
pwsh scripts/test-ui-sandbox.ps1

# 测试已有发布目录
pwsh scripts/test-ui-sandbox.ps1 -AppDir dist-sandbox
```

脚本会把应用和探针复制到访客，验证常规启动、`--tray` 隐藏启动、七个导航页面、定时页确认已完成行标题、“已于”执行时间与状态、连续两次触发重复执行仍只生成一条新待执行任务并取消、手动删除历史记录并清理同名残留系统任务、添加任务与 Windows 计划任务注册、外部修改同步、取消清理、退出后计划任务保留、关闭到托盘，以及托盘一级与「切换」「定时」二级菜单连续两次展开与行高，结束后销毁本次创建的 Sandbox。脚本会监听本次创建的 Sandbox 宿主窗口，在窗口首次可见时立即最小化，避免后台回归抢占前台；不会最小化或关闭宿主机上已有窗口，也不操作宿主机鼠标。旧的 `scripts/test-tray-menu-sandbox.ps1` 仅作为兼容入口，会转发到完整 UI 冒烟。

## 项目结构

```text
src/WithWindows.App/            WinUI 3 界面、托盘、窗口与页面
src/WithWindows.Core/           可测试的纯逻辑、存储、协议与平台封装
tests/WithWindows.Core.Tests/   xunit 测试
installer/                      Inno Setup 安装器
docs/                           用户、开发与设计文档
```

`WithWindows.Core` 不得引用 `Microsoft.UI.Xaml`。

## 数据与配置

运行时数据保存在 `%APPDATA%\WithWindows\`：

- `config.json`：应用配置，示例见 [config/config.json](../config/config.json)
- `notepad.txt`：记事草稿
- `todos.json`：待办与提醒
- `timers.json`：定时任务与最近完成、失败或已错过的记录（v2，包含 `registered` 状态；取消待执行、已停用或外部修改任务时同时删除对应系统任务与本地记录；重复已完成预设任务会新建待执行记录并保留原历史；完成、失败与已错过记录可手动删除）
- `sample-content.json`：示例内容初始化的标记
- `scheduled-tasks/tasks.json`：C# 脚本定义
- `scheduled-tasks/runs.json`：最近执行历史
- `scheduled-tasks/scripts/`：内联 C# 脚本的运行副本
- `scheduled-tasks/logs/`：每次运行的 stdout 与 stderr 日志，逐行保存时间戳、顺序和输出流类型
- `scheduled-tasks/runner/`：隐藏 script helper 的短生命周期运行规格
- `chat/current.json`：当前 AI 会话
- `chat/attachments/`：AI 对话图片附件
- `chat/credential.bin`：DPAPI 保护的 API Key
- `wallpapers/`：主题壁纸副本，文件名以 `light-` 或 `dark-` 开头
- `log.txt`：运行日志
- `log.1.txt`：上一份运行日志；当前日志超过 1 MB 时轮转生成
- `*.bak`：配置、待办、定时任务、脚本定义、运行历史和 AI 会话保存时保留的上一份内容，用于主文件损坏时回退
- `*.corrupt-*`：加载损坏的待办、定时任务、脚本、运行历史或 AI 会话主文件时隔离出的原文件

定时任务的实际调度位于 Windows 任务计划程序的 `\WithWindows\Timers` 文件夹，每个由定时页创建的任务对应一个以本地记录 ID（32 位 GUID）命名的单次计划任务；应用启动、进入定时页、主窗口重新激活、打开托盘「定时」子菜单或前台定时页临近计划时间时请求后台合并对账。外部直接新增到该文件夹的无关任务不会自动导入。

`config/config.json` 是精简示例，`chat.systemPrompt` 留空表示不附加系统提示；应用首次创建的默认配置会写入内置中文系统提示词。

应用首次执行示例初始化时（全新安装与升级后的首次启动均可能触发），会按类别检查待办与脚本数据：对应主文件或备份尚不存在时，写入三条示例待办和三个示例脚本（手动环境巡检、每日摘要、每周发布检查）。已有数据不会被覆盖；初始化完成后写入 `sample-content.json`，因此用户在界面中删空列表后不会再次出现示例。

「定时」页参考脚本页，以列表展示任务，并在「添加定时」打开的对话框中完成新建：关机、重启与锁屏使用单选快捷按钮，延迟使用 5、10、15、30 分钟、1、2 小时及「自定义…」按钮，自定义值支持 1 至 1440 分钟；对话框提示任务会注册到 Windows 任务计划程序。任务保存到 `%APPDATA%\WithWindows\timers.json`（v2），并在 Windows 任务计划程序 `\WithWindows\Timers` 中注册为 32 位 GUID 命名的单次任务，以当前用户交互令牌与普通权限运行；应用完全退出后仍由任务计划程序执行，其他应用也可在任务计划程序中查看、修改、停用或删除。关机、重启分别执行 `shutdown.exe /s /t 0` 与 `/r /t 0`，锁屏执行 `rundll32.exe user32.dll,LockWorkStation`；计划任务不启用 `StartWhenAvailable`，不会在错过触发时间后延迟启动。定时页与托盘只把单个无重复的时间触发器和单个可执行动作视为可跟踪任务；外部改成循环 / 多触发、多个动作或非可执行动作时列表显示「外部修改」及原因，不自动完成或清理该任务。列表行标题显示配置延迟与执行动作（如「30 分钟后执行关机」）；副标题对待执行、已停用与外部修改显示「预计今天 23:45 执行」，对已完成显示「已于今天 23:50 执行」，对执行中、失败与错过显示「原定今天 23:45 执行」，并后接状态文字；状态文字使用系统语义色（待执行 / 已停用为次级色，执行中为强调色，已完成为成功色，失败为错误色，已错过 / 外部修改为警告色），并在主题变化后重新解析主题画刷；已完成且动作为关机、重启或锁屏的任务还提供「按原延迟重复执行」按钮，按 `scheduledAt - createdAt` 还原并以 1 至 1440 分钟为限，从当前时间创建新待执行任务并注册到任务计划程序，原历史记录保留；自定义动作不能重复，同一任务在操作完成后 2 秒内基于单调时钟的连续触发只处理一次。

应用启动、进入定时页、主窗口重新激活、打开托盘「定时」子菜单及前台定时页临近计划时间时会请求后台合并对账，不阻塞 UI 线程：同步外部修改的时间、动作与启停状态（外部停用显示「已停用」，外部改成其他命令显示「自定义」，其他触发 / 动作结构显示「外部修改」），外部删除时移除未结束的本地记录；根据 `LastRunTime` 与 `LastTaskResult` 写入完成 / 失败历史并清理对应系统任务，终态写入前同步平台最新动作与计划时间，以 `LastRunTime` 作为实际执行时间；排队或运行中的任务保持执行中且不可取消；超过计划时间 60 秒仍未运行的任务先同步平台最新动作与计划时间，再标记「已错过」并清理。旧 v1 定时数据按未注册任务迁移，本应用之外新增到该文件夹的无关任务不自动纳入列表。取消待执行、已停用或外部修改任务会同时删除 Windows 计划任务与本地记录；待执行任务不参与历史裁剪，完成、失败与已错过记录最多保留最近 20 条。已完成、失败与已错过历史行提供带对象名称的删除按钮，点击后只移除本地历史，并在记录已注册时尝试清理对应 Windows 计划任务；待执行、执行中、已停用与外部修改任务不能通过该入口删除。前台定时页按最近的计划时间安排一次性刷新，任务到点后自动更新状态。托盘「定时」子菜单打开时短暂等待后台对账结果（最多 150 ms），超时则使用最近快照且后台继续更新；按最近添加顺序展示最多 3 条待执行任务及动作、时间文案，并提供进入定时页的「管理定时…」入口；点击任务项只跳转到定时页，不直接执行动作。

亮暗主题切换会同时写入当前用户的 `AppsUseLightTheme` 与 `SystemUsesLightTheme`，并依次广播 `WM_SETTINGCHANGE`（`ImmersiveColorSet`）与 `WM_THEMECHANGED`；主窗口使用系统标题栏，并通过 DWM 的 `DWMWA_USE_IMMERSIVE_DARK_MODE` 同步非客户区亮暗，不调用 `AppWindowTitleBar.PreferredTheme` 或手写 caption 按钮颜色。主题广播在后台线程等待顶层窗口处理，不使用异步指针广播。应用壁纸时只通过 `SystemParametersInfo` 替换图片，不覆写 `WallpaperStyle` / `TileWallpaper`，保留用户当前选择的契合度和平铺位置。自动切换按最近一次成功获取的经纬度计算日出日落；位置权限不可用、定位超时或没有有效坐标时，开关保持开启并退回每天 `07:00` 切换到亮色、`19:00` 切换到暗色。关闭主窗口驻留托盘时继续，应用完全退出后停止；应用启动时按当前时刻对账，定时器因睡眠或系统繁忙迟到后也会在触发时重新对账，但不重放退出期间错过的每一次切换。拨动自动切换开关只重新布防，当前主题已匹配时不会重复应用主题和壁纸；布防、启动对账与定时应用均在后台线程执行，不得阻塞 UI 线程。

配置模型当前为 v7。`tools` 只保存当前可配置热键的工具，切换页的显示模式与主题动作不计入其中。`displayMode.modes` 保存切换页勾选的显示模式候选，至少两项；加载时过滤未知值、去重，不足两项时按固定顺序自动补足。`themeSwitch` 保存 `scheduleEnabled`、最近一次有效坐标 `latitude` / `longitude`、`locationUpdatedAt` 以及亮色和暗色壁纸路径；v1 至 v6 加载时自动迁移，旧手动时间字段不再读取。坐标不完整或越界、空白壁纸路径会在加载时自愈清理。`tray.iconStyle` 保存托盘图标样式：默认 `lightning-thin` 使用预生成细线闪电 ICO；`default` 使用 `Assets/with-windows.ico` 黄色图标。旧标准、粗线或实验闪电值加载时统一迁移为细线。设置页修改后立即生效，无需重启。

修改闪电托盘图标后运行 `pwsh scripts/generate-tray-icons.ps1`。脚本使用 `Segoe Fluent Icons` 的 `E945`，裁掉字形透明边界后按长边铺满画布，不额外保留安全边距，生成 16 至 256 px 多尺寸 ICO。闪电资源缺失时会自动回退黄色应用图标，不增加第三方依赖。

修改应用图标后运行 `pwsh scripts/generate-icons.ps1`。脚本要求 Inkscape 命令行与 .NET 10，先通过临时 PNG 重建 `src/WithWindows.App/Assets/with-windows.ico`，再把 `assets/icon.svg` 的图形同步写入 `assets/banner-light.svg` 与 `assets/banner-dark.svg` 的标记区，不生成未被引用的页面图片。`scripts/IconGen` 随解决方案构建，使用 `System.Drawing.Common` 生成 16 至 256 px 多尺寸 ICO。

脚本使用应用内置的 Roslyn 编译器执行 C# 代码，不需要目标机器安装 .NET SDK，也不向脚本暴露应用私有 API。脚本通过 .NET 10 的公开 API 访问网络、文件和本地程序。脚本可仅手动运行，也可设置单次、每天、每周或每月执行；应用完全退出后不再执行计划，关闭主窗口并驻留托盘时继续执行。脚本不是沙箱，以当前用户权限运行。停止或超时会终止脚本 helper，脚本主动启动的程序可以继续运行。

## 发布

发布由 `src/WithWindows.App/WithWindows.App.csproj` 的版本号驱动。更新版本并同步 `CHANGELOG.md` 后，GitHub Actions 会生成安装器、便携包和校验文件。

Release 工作流会在生成 `SHA256SUMS.txt` 后立即逐项校验，并生成 GitHub 构建来源证明；安装器和便携包仍未做代码签名，校验方式见 [installer/README.md](../installer/README.md)。

本地发布与安装器编译步骤见 [installer/README.md](../installer/README.md)，维护流程见 [development-workflow.md](agents/development-workflow.md)。

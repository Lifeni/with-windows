# AGENTS.md — With Windows 开发指南

Windows 常驻托盘的工具箱应用：配置驱动的全局热键 → 动作框架。左侧 `NavigationView` 导航，每个工具一页；单进程常驻后台，关闭主窗口只是隐藏到托盘。

## 项目卡

- **产品名**：With Windows。
- **定位**：面向 Windows 11 的轻量托盘工具箱。
- **平台**：Windows 11 22H2（22621）及以上，仅 x64；未打包 WinUI 3，提供安装器与便携包。
- **许可证与可见性**：MIT；公开仓库。
- **发布通道**：应用版本使用 `vX.Y.Z` tag，由 Release workflow 产出安装器、便携包和 `SHA256SUMS.txt`。
- **数据边界**：运行时数据保存在 `%APPDATA%\WithWindows\`；AI Key 使用 DPAPI 保护；AI 对话内容会发送到用户配置的 OpenAI 兼容端点；C# 脚本由以当前用户权限运行的隐藏 helper 子进程执行，不是沙箱。
- **文档入口**：`docs/README.md`、`CHANGELOG.md`、`SECURITY.md`、`docs/agents/development-workflow.md`。
- **最低验证**：x64 构建与单元测试；界面自动化追加 Windows Sandbox UI 冒烟（常规启动、`--tray` 隐藏启动、七页导航、关闭到托盘、托盘一级/二级菜单），发布前再执行真实启动与截图检查。
- **分支与发布**：功能分支合入 `main`；PR 跑 CI，版本变化或 `v*` tag 触发发布工作流。

## 技术栈（锁定，不得更换）

- .NET 10 + WinUI 3（Windows App SDK），目标框架 `net10.0-windows10.0.22621.0`
- 仅 x64：构建与测试必须带 `-p:Platform=x64`，RID 固定 `win-x64`
- 未打包（`WindowsPackageType=None`）；分发用 Inno Setup 安装器
- C# `latest` + nullable + implicit usings；测试用 xunit
- 应用第三方依赖白名单：WindowsAppSDK、Microsoft.Windows.SDK.BuildTools、WinUIEx、Microsoft.Windows.CsWin32、Markdig、Microsoft.CodeAnalysis.CSharp.Scripting；图标辅助脚本 `scripts/IconGen` 单独使用 `System.Drawing.Common`。白名单外一律先问
- 明确禁止：WPF、Windows Forms、UWP `Windows.UI.*`、WinUI 2、.NET MAUI、Reactor

## 硬性约束

- `PublishTrimmed` 必须为 `false`（WinUI 3 不支持裁剪）
- `WithWindows.Core` 中禁止出现任何 `Microsoft.UI.Xaml` 类型
- 运行时数据全在 `%APPDATA%\WithWindows\`，程序目录只放程序与资源
- `Logger` 与单实例互斥体必须由 `App` 字段持有到进程退出，禁止写成局部 `using`
- 每次改动后复查 README 与 CHANGELOG；文档与代码不一致视为缺陷
- **自动化 UI 回归默认在 Windows Sandbox 中运行**：使用 `scripts/test-ui-sandbox.ps1`，脚本在新出现的 Sandbox 宿主窗口可见时自动最小化，避免抢占前台；只操作隔离访客，不关闭或重启宿主机上的 `WithWindows` 实例；宿主机上的 `winapp ui click`、`hover`、`drag` 只用于手工诊断
- **界面改动做完后直接启动应用并保持运行**，让用户立刻看到效果；不要验证完就关掉，也不要等用户自己启动（用户明确要求）
- **每次发布并确认 Release 资产可用后，必须安装到本机并保持运行**：下载与版本标签对应的安装器，校验 `SHA256SUMS.txt`，关闭当前安装版进程，使用静默安装参数升级，然后重新启动；保留 `%APPDATA%\WithWindows\` 下的用户数据。不要创建自动更新任务或常驻升级程序

## MVVM（当前不引入）

页面保持 code-behind，第三方白名单里也没有 MVVM 库。出现下面任一情形，再考虑引入 ViewModel（`CommunityToolkit.Mvvm`），并先在本文件记下决定：

- 页面主体成了「一份状态 ↔ 一组控件」的映射（设置页 / 切换页这类配置型页面），手工回写配置已经开始漏 bug；
- 多个页面共享同一份可变状态；
- 派生显示文本或列表多到手工刷新写不过来。

记事页这类**编辑器内部机制**（RichEdit 适配、IME、焦点与光标）不要改成 MVVM。

## 文案规范

- 中文内容必须使用中文标点：，。；：""''（）——・；禁止混用英文标点
- 中英文之间、中文与数字之间加空格（如 `Win11 风格`、`config.json 文件`）
- 代码标识符保持原样，仅在与中文相邻处加空格
- 适用于代码注释、README、CHANGELOG、日志、气泡提示、git 提交信息

## 常用命令

```powershell
dotnet build src/WithWindows.App/WithWindows.App.csproj -p:Platform=x64
dotnet test tests/WithWindows.Core.Tests/WithWindows.Core.Tests.csproj -p:Platform=x64
dotnet format WithWindows.sln --verify-no-changes --no-restore
dotnet run --project src/WithWindows.App/WithWindows.App.csproj -p:Platform=x64
# 隔离 UI 回归（winapp 0.8.0+，默认自动发布当前源码）
pwsh scripts/test-ui-sandbox.ps1
# 修改 assets/icon.svg 后重建应用 ICO 与 README 深 / 浅色横幅（需 Inkscape）
pwsh scripts/generate-icons.ps1
# 修改闪电托盘图标后重建深色 / 白色多尺寸 ICO
pwsh scripts/generate-tray-icons.ps1
# 界面自检（应用需先处于运行状态）
winapp ui inspect
winapp ui screenshot
# 发布：见 docs/agents/development-workflow.md
```

常驻实例会锁住 exe，构建前先关闭应用。

## 目录地图

```text
src/WithWindows.App/          未打包 WinUI 3 可执行项目（Views/ Controls/ Services/ Tools/ 与 Assets/）
src/WithWindows.Core/         纯逻辑类库（Actions/ App/ Chat/ Config/ Diagnostics/ Hotkeys/ Interop/ Samples/ Scheduling/ Storage/ Text/ Theme/ Timers/ Todos/）
tests/WithWindows.Core.Tests/ 纯 xunit，只引用 Core
installer/                    Inno Setup 脚本
docs/agents/                  项目约定分册（见下）
docs/design/                  历史设计记录
docs/development.md           开发、构建、配置与发布
```

## 分册索引（按需读取）

| 你要改什么 | 先读 |
|---|---|
| 任何 WinUI 3 / XAML 代码 | `docs/agents/winui3-hard-rules.md` |
| 构建、运行、验证界面 | `docs/agents/development-workflow.md` |
| 检查代码、文档与发布配置是否一致 | `docs/agents/consistency-checklist.md` |
| 界面结构与视觉约定 | `docs/agents/ui-conventions.md` |
| **设计新页面 / 复查视觉与无障碍** | `docs/agents/ui-design-reference.md` |
| **写界面代码前**：参考库与图标名表（WinUI Gallery / PowerToys） | `docs/agents/ui-conventions.md` 第六节 |
| P/Invoke、托盘、注册表、显示拓扑 | `docs/agents/interop-and-platform.md` |
| 遇到奇怪的失败 | `docs/agents/known-pitfalls.md` |
| 用户文档入口 | `docs/README.md` |

## 提交规范

Conventional Commits，中文描述，祈使句，一次提交只做一件事：

> 换行符：仓库规定 `*.cs` / `*.xaml` / `*.csproj` / `*.props` / `*.md` 用 CRLF，但 AI 写文件默认输出 LF，
> 于是 `git add` 会反复提示「LF will be replaced by CRLF」。跑 `powershell -ExecutionPolicy Bypass -File scripts/normalize-eol.ps1` 对齐即可（索引里始终是 LF，不影响 diff）。

`feat` 新功能 / `fix` 修复 / `docs` 文档 / `refactor` 重构 / `perf` 性能 / `test` 测试 / `chore` 杂务 / `ci` CI

示例：`feat(记事本): 支持字体缩放`、`fix(设置): DisplayArea 校验失败不阻塞窗口打开`

提交信息中**不得出现任何 AI 署名**（`Co-Authored-By`、"Generated with" 等）。本项目不装 git hook，靠本文件约束。

## 完成定义（DoD）

- [ ] `dotnet build -p:Platform=x64` 零错误
- [ ] `dotnet test -p:Platform=x64` 全绿
- [ ] `dotnet format WithWindows.sln --verify-no-changes --no-restore` 零差异
- [ ] 涉及界面时：已实际启动，`winapp ui inspect` 能看到新增控件
- [ ] 涉及界面时：`winapp ui screenshot` 目视无错乱
- [ ] 涉及界面自动化时：已运行 `pwsh scripts/test-ui-sandbox.ps1`
- [ ] 新增可交互控件均有 `AutomationProperties.AutomationId`
- [ ] 新增逻辑有对应单元测试
- [ ] README 与 CHANGELOG 已同步

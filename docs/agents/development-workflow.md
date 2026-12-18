# 开发工作流

## 一、每轮改动的固定闭环

顺序不可跳步。**没有跑通全部七步之前，不允许声称任务完成。**

```
1. dotnet build              → 零错误
2. dotnet format --verify-no-changes → 零差异
3. dotnet run                → 必须真的启动起来
4. winapp ui inspect         → 确认新控件出现在无障碍树里
5. winapp ui screenshot      → 目视确认布局没错乱
6. 对照需求自检
7. 才允许声称完成
```

第 3 步的 `dotnet run` 会前台阻塞。自动化场景下必须**非阻塞启动**，不要让命令挂住。只用于临时探测的实例可以在检查后关闭；最终交付实例必须按 `AGENTS.md` 的要求保持运行。

## 一之二、每批改动后的独立代码审查（硬性）

七步闭环由**实现者**自己跑，缺少独立性。因此**每完成一批改动（一个计划里的多个任务，或一次会话量级的改动）后，必须再跑一次独立审查**：

```powershell
# 审查本批新增的全部提交（<base> 取本批之前的那个提交）
# 注意带上范围限定，否则会花大量时间在历史文档与 DPI 记录上
codex exec review --base <base-commit> "只审 src/** 的代码改动；docs/** 只做显而易见的一致性检查，不要逐条读长文档；不要执行构建，也不要结束正在运行的 WithWindows.exe 进程"

# 只审查尚未提交的改动
codex exec review --uncommitted

# 审查单个提交
codex exec review --commit <sha>
```

**当前 CLI 的限制（2026-10-09 实测）**：本机 `codex exec review` 的 `--base` 与 `[PROMPT]` **互斥**（报 `the argument '--base <BRANCH>' cannot be used with '[PROMPT]'`），无法一边按范围审一边带限定指令。此时改用等价的独立审查：

```powershell
$prompt = @'
你是独立代码审查者。审查范围：<base>..HEAD。只审 src/**；docs/** 仅在明显矛盾时提一句，不要读长文档历史条目；
不要执行构建/测试，也不要结束 WithWindows.exe 进程。按 P1/P2/P3 输出发现（文件:行、问题、依据、建议）。
'@
$prompt | codex exec -C <worktree> -s read-only -
```

规则：

- **默认就执行，不要就「要不要跑审查」征求用户意见**——这是每批改动的固定收尾步骤，和构建、测试同级。
- **顺序：先把应用打开给用户看，再并行跑审查**（用户明确要求）；不要等审查结束才交付界面。
- **给审查限定范围**：明确「只审 `src/**`；`docs/**` 只做显而易见的一致性检查；不要执行构建、不要结束 `WithWindows.exe` 进程」。不加限定会一直纠缠 `ui-baseline.md` 的历史 DPI 记录。
- **给审查设时间上限**：正常一轮约 10–20 分钟。若进程 20 分钟以上无任何输出（`Get-Process` 里 CPU 几乎不涨），说明卡在模型/网络侧，直接结束该进程并重跑，不要无限等（实测遇到过一次卡住近 30 分钟）。
- `codex exec review` 是**独立进程、独立上下文**，不共享本会话的判断，因此能发现「自己审自己」漏掉的问题。
- 审查发现的问题按优先级处理：**先修 Critical / Important，再提交**；确属误判或有意取舍的，在提交信息或文档里写明理由，不要静默忽略。
- 审查结论（发现项与处置）记录到对应提交说明；涉及界面基线时同步更新 `docs/agents/ui-baseline.md`。
- 子代理通道若恢复，优先用 `superpowers:subagent-driven-development`（每任务一个实现者 + 审查者）；通道不可用时，`codex exec review` 是**替代方案而非可选项**。

## 二、界面自检与隔离回归

前置条件：应用正在运行，且处于有图形会话的环境。

| 命令 | 作用 |
|---|---|
| `winapp ui inspect` | 导出无障碍树（相当于"看"到控件层级） |
| `winapp ui screenshot` | 截取应用窗口 |
| `winapp ui click <selector>` | 点击按钮或选择项 |
| `winapp ui invoke <selector>` | 触发控件默认动作 |
| `winapp ui search <text>` | 按名称或 AutomationId 查找元素 |
| `winapp ui set-value <selector> <value>` | 给输入框赋值 |

### 隔离 UI 回归（默认）

**自动化 UI 测试默认在 Windows Sandbox 中运行，宿主机的鼠标不参与。** 本机上的 `winapp ui click`、`hover`、`drag`、`touch` 只用于人工诊断；自动化回归统一使用脚本。

脚本启动后会在本次创建的 Sandbox 宿主窗口首次可见时自动将其最小化，避免后台回归窗口弹出并抢占前台；只处理本次测试新出现的 Sandbox 窗口，不触碰宿主机已有窗口或鼠标。

前置条件：

- Windows 11 24H2 及以上，Windows Sandbox 已启用；
- `winapp` 0.8.0 及以上；
- 当前没有其他 Windows Sandbox 实例（脚本会拒绝复用，避免影响别人的会话）。

```powershell
# 默认自动发布当前源码并测试
pwsh scripts/test-ui-sandbox.ps1

# 测试已有的发布目录
pwsh scripts/test-ui-sandbox.ps1 -AppDir dist-sandbox

# winapp 不在 PATH 时显式指定，不写死机器路径
pwsh scripts/test-ui-sandbox.ps1 -WinAppPath C:\Tools\winapp\winapp.exe
```

脚本会执行：

1. 用 `winapp target push` 把应用和访客探针复制到 Sandbox；
2. 在 Sandbox 内正常启动应用，等待主窗口出现，不触碰宿主机进程；
3. 依次选择七个导航项，并确认每个页面的稳定 UI Automation 标识出现；在定时页确认预置完成历史行的标题、“已于”执行时间与状态，连续两次触发重复执行确认防连点保护下只按原延迟创建一条新待执行任务并注册 Windows 计划任务、原历史保留，新任务行显示“预计”执行时间与待执行状态，取消新任务后为完成记录预置同名残留系统任务并删除历史记录，确认列表行、本地数据与残留系统任务均被移除，再添加任务并确认 Windows 计划任务已注册，外部修改动作并停用后重新进入页面确认列表同步，取消后确认列表行与系统计划任务均被移除，再重新添加一条任务；
4. 关闭主窗口，确认进程继续运行、主窗口已最小化并出现托盘入口；
5. 连续两次打开托盘菜单，展开“切换”与“定时”二级菜单，读取一级与二级项的行高；
6. 逐项断言 UIA 包围盒换算后的行高位于 `24` 至 `30 DIP`，稳定在约 `26.67` 至 `27.33 DIP`；超出范围或波动超过 `2 DIP` 都失败；
7. 强制结束应用并确认系统计划任务仍保留，再以 `--tray` 冷启动，确认隐藏主窗口存在、持续不可见、能响应窗口消息且托盘图标已注册；
8. 结束后只停止本次创建的 Sandbox，不操作宿主机实例。

旧入口 `pwsh scripts/test-tray-menu-sandbox.ps1` 保留为兼容包装，会转发到 `test-ui-sandbox.ps1`，不维护第二套探针。

调用 `-KeepSandbox` 可保留 Sandbox 供排查，使用 `wsb list` / `wsb stop --id <id>` 结束。

隐藏启动回归（需先关闭现有实例；脚本读取真实 `%APPDATA%\WithWindows\log.txt`，检查后会用 `Stop-Process -Force` 终止本次启动的实例）：

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/test-tray-startup.ps1 -ExePath <WithWindows.exe 路径>
```

该启动回归是本机专用诊断脚本，会读取真实用户日志与数据，不是自动化 UI 回归的默认入口；需要隔离时使用上面的 Sandbox 脚本。

选择器依赖 `AutomationProperties.AutomationId`，所以**新增可交互控件必须同时加 AutomationId**。

`winapp` CLI 目前是公共预览版，命令语法可能变动。执行前用 `winapp --help` 核对其「选择目标窗口」的参数，不要凭记忆拼参数。

## 三、构建失败的处理

最多尝试 3 次。每次必须：

1. 完整读错误信息，不要只看第一行；
2. XAML 相关错误先检查命名空间是不是 `Microsoft.UI.Xaml.*`；
3. 启动期崩溃先检查 `Platform` 是否为 x64、`app.manifest` 是否有效。

3 次仍未解决，停下并报告：

- 卡在哪一步（build / run / inspect）
- 完整错误文本
- 已排除的可能
- 建议的下一步

**不允许**为了绕过问题更换框架、更换 UI 库或大范围重写。

## 四、发布

发布由**版本号驱动**，日常不需要手动打 tag：

1. 改 `src/WithWindows.App/WithWindows.App.csproj` 的 `<Version>`，并在 `CHANGELOG.md` 顶部加同版本号的 `## [vX.Y.Z] - 日期` 章节；
2. push 到 `main`：`release.yml` 始终校验格式、构建完整解决方案并跑测试；发现该版本还没有对应的 `vX.Y.Z` tag 时，再发布自包含单文件 → 编译安装器 → 产出安装器、便携 zip 与 `SHA256SUMS.txt` → 打 tag 并创建 Release。版本号没变时只跳过发布产物；`ci.yml` 只负责 PR 上的构建 + 格式 + 测试 + 发布链路校验，两者触发条件不重叠。
3. Release 成功后下载与标签对应的安装器并校验 `SHA256SUMS.txt`，可用 `gh attestation verify .\with-windows-vX.Y.Z-x64-setup.exe --repo Lifeni/with-windows` 核验 GitHub 构建来源证明；关闭当前安装版进程，使用 `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-` 静默升级，再启动安装版并确认版本号和进程路径。安装器会在升级前通过 `--exit` 请求 `0.13.0` 及更新版本优雅退出；更早版本运行中会安全中止安装并提示先从托盘退出。不要创建自动更新任务或常驻升级程序。

单文件发布前，`WithWindows.App.csproj` 的 `ResetWinRTRegistrationManifest` 会删除普通构建留下的旧 WinRT 合并清单，强制按当前 `PublishSingleFile=true` 重新生成带 `loadFrom` 重定向的清单；工作流随后运行 `scripts/test-published-exe.ps1` 的 `--smoke`，缺任一环都会阻断发布。

本地手动出产物（Inno Setup 6；本机是**用户级安装**，不在 `C:\Program Files (x86)`）：

```powershell
dotnet publish src/WithWindows.App/WithWindows.App.csproj -c Release -o dist -p:Platform=x64 -p:SelfContained=true -p:PublishSingleFile=true

$ver = [regex]::Match((Get-Content src/WithWindows.App/WithWindows.App.csproj -Raw), '<Version>([^<]+)</Version>').Groups[1].Value
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=$ver installer\WithWindows.iss
```

已知约束：

- 常驻实例会锁住 exe，构建前必须关闭应用（否则报 MSB3021 / MSB3027，那是文件被占用而不是代码错误）；
- 未签名安装器首次运行会有 SmartScreen「未知发布者」提示，属预期行为。

产物清单与安装器行为见 `installer/README.md`。

## 五、完成定义（DoD）

- [ ] `dotnet build -p:Platform=x64` 零错误
- [ ] `dotnet test -p:Platform=x64` 全绿
- [ ] `dotnet format WithWindows.sln --verify-no-changes --no-restore` 零差异
- [ ] 涉及界面时已实际启动，且 `winapp ui inspect` 能看到新增控件
- [ ] 涉及界面时截图目视无错乱
- [ ] 涉及界面自动化时已运行 `scripts/test-ui-sandbox.ps1`，宿主机实例未被关闭
- [ ] 新增可交互控件均有 `AutomationProperties.AutomationId`
- [ ] 新增逻辑有对应单元测试
- [ ] README 与 CHANGELOG 已同步

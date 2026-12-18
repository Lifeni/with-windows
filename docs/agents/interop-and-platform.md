# 互操作与平台约定

## 一、P/Invoke 一律走 CsWin32

- 新代码**禁止手写 `DllImport`**。需要新的 Win32 API 时，在 `NativeMethods.txt` 里声明，由 `Microsoft.Windows.CsWin32` 源生成。
- **禁止编辑 CsWin32 生成的代码**，只改声明文件。
- 已封装的调用集中在 `WithWindows.Core/Interop`，禁止散落到各处。
- 例外：若某个 API 无法用 CsWin32 干净表达（例如需要函数指针的窗口类注册），允许保留一处最小手写互操作，但必须在代码注释里写明原因。

## 二、全局热键：必须用独立隐藏消息窗口

**禁止**子类化 WinUI 窗口来接收 `WM_HOTKEY`（`SetWindowSubclass` / 自定义 `WndProc` 挂到 WinUI 窗口句柄上）。本项目已验证两次：这样做会与 WinUI 3 的消息泵冲突，导致原生崩溃 `0xc000027b`。

正确做法：自己注册一个窗口类并 `CreateWindowEx` 出一个**隐藏消息窗口**，只用于接收 `WM_HOTKEY`；窗口过程委托必须由实例字段持有以防 GC 回收。

其他要点：

- `RegisterHotKey` 失败**不抛异常**，返回 `false` 并设置 Win32 错误码。必须把原因回传给界面（`1409` = 已被占用），否则用户只会觉得「按了没反应」。
- 不设默认热键。默认值必然与部分用户的既有快捷键冲突。
- 工具被禁用或热键被清空时，必须先 `UnregisterHotKey` 再刷新，避免残留绑定继续占用按键。

## 三、显示拓扑

- 切换模式用 `SetDisplayConfig` + `SDC_APPLY` 直接应用拓扑，比 `DisplaySwitch.exe` 可靠且可验证结果。
- **判定当前模式**必须用 `QueryDisplayConfig(QDC_DATABASE_CURRENT)` 返回的权威 `DISPLAYCONFIG_TOPOLOGY_ID`，不要用路径数量之类启发式去猜。
- `DISPLAYCONFIG_PATH_INFO` / `DISPLAYCONFIG_MODE_INFO` 的字段布局必须与 `wingdi.h` 完全一致——系统会往这些缓冲区里写入，尺寸不符会越界。用 CsWin32 生成而非手工拼字节数组。
- 目标模式与当前模式相同时返回「无变化」，宿主不重复提示成功。

## 四、托盘图标

- 用 WinUIEx 的 `TrayIcon`。
- **必须由字段持有引用**，否则会被 GC 回收，图标消失且没有任何报错。
- 托盘图标默认使用细线闪电 `Assets/tray-lightning-thin-light.ico` / `-dark.ico`，分别用于亮色主题的深色闪电与暗色主题的白色闪电；黄色应用图标 `Assets/with-windows.ico` 保留为可选项。
- 运行时用 `TrayIcon.SetIcon(string)` 替换图标，路径未变化时不要重复调用 Shell。闪电资源缺失时必须回退默认图标，不能让托盘入口消失。
- 闪电 ICO 由 `scripts/generate-tray-icons.ps1` 从 `Segoe Fluent Icons` 的 `E945` 字形生成。字形先裁掉透明边界，再按长边铺满画布，不额外保留安全边距，覆盖 16 至 256 px。

## 五、注册表与开机自启

- 开机自启写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，用户级、无需管理员权限。
- 写入的值必须是 exe 全路径**并加引号**，否则路径含空格时启动失败。
- `--tray` 首次启动保留新窗口的初始未显示状态，不要提前调用 `ShowWindow` 最小化、隐藏或恢复窗口状态；这些操作会在 WinUI 启动栈内触发 XAML 原生崩溃。窗口尺寸在用户首次唤出并激活后恢复。
- 读注册表只做只读判断；测试里不得写入真实注册表。

## 六、单实例

- 用命名 Mutex（`Local\WithWindows.SingleInstance`）。
- 互斥体必须由 `App` 的字段持有到进程退出。**禁止**写成 `OnLaunched` 里的局部 `using var`——方法返回即释放，常驻期间第二个实例照样能起来。
- 生产 `AbandonedMutexException`（前一个实例异常退出）时应当接管，而不是拒绝启动。

## 七、未打包应用的能力边界

本项目是未打包应用，**没有包身份**，因此以下能力不可用或需要额外处理：`startupTask` 清单扩展、某些依赖包身份的通知与文件关联。开机自启因此走注册表 Run 键。

反之，未打包**不受** MSIX 的完整性级别限制，需要管理员权限的操作可以按需提权。

## 八、定时任务与 Windows 任务计划程序

- `QuickTimerHost` 通过 `TaskSchedulerQuickTimerScheduler` 使用 `Schedule.Service` COM 接口管理任务计划程序，不新增第三方依赖，也不手写 `DllImport`。
- 定时任务放在 `\WithWindows\Timers` 文件夹，以本地 32 位 GUID 记录 ID 命名；以当前用户交互令牌（`LogonType = 3`）与普通权限运行，注册单次时间触发器（`Type = 1`），`StartWhenAvailable = false`，允许电池供电运行。
- 关机与重启分别通过计划任务动作执行 `shutdown.exe /s /t 0` 与 `/r /t 0`；锁屏执行 `rundll32.exe user32.dll,LockWorkStation`。应用不是这些命令的执行宿主，不得在进程内直接触发系统动作。
- `QuickTimerHost` 将启动、定时页、窗口激活、托盘菜单与前台到期刷新合并到后台串行循环对账，UI 线程不直接等待 COM；托盘构建菜单最多等待 150 ms，超时使用最近快照。对账同步外部修改的时间、动作与启停状态，外部删除时移除未结束记录；`LastRunTime` 与 `LastTaskResult` 决定完成或失败，超过计划时间 60 秒仍未运行记为错过；写入完成、失败或错过前必须同步平台中的最新动作与计划时间，完成与失败记录以 `LastRunTime` 作为实际结束 / 执行时间；成功、失败与错过后删除对应系统任务。应用退出时不得删除仍有待执行任务的系统计划任务。
- 仅将单个无重复的时间触发器与单个可执行动作视为可跟踪形态；外部改成循环 / 多触发或非单一可执行动作时本地显示“外部修改”且不自动完成或清理，避免误报已停用或误删仍在运行的系统任务。
- 已完成、失败与已错过历史记录可在定时页手动删除；删除只移除本地历史，并在记录标记为已注册时尝试通过任务计划程序适配器清理可能残留的系统任务，不能用于移除待执行、执行中、已停用或外部修改任务。
- 已完成且动作为关机、重启或锁屏的记录可按原延迟重复执行：从 `scheduledAt - createdAt` 还原并限制在 1 至 1440 分钟内，以当前时间加该延迟作为新计划时间，创建新的本地记录并通过适配器注册为新的 Windows 计划任务，原历史记录保持不变；重复不直接执行系统命令，也不改写原系统任务。自定义动作、失败、错过、待执行、执行中与外部修改记录不能重复。
- 外部应用直接新增到 `\WithWindows\Timers` 且本地 `timers.json` 中不存在的任务不自动纳入列表；托盘菜单与页面点击只做导航或取消，不直接触发系统动作。

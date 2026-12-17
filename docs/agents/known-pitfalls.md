# 已知坑清单

每条都是实际踩过并付出代价的，按原文保留。遇到相似现象先查这里。

## 窗口与 XAML

**不要恢复自定义标题栏（2026-12-04 结构决策）**：主窗口现在使用系统标题栏。`ExtendsContentIntoTitleBar` + `SetTitleBar` + `AppWindowTitleBar.PreferredTheme` / 手写 caption 颜色曾在空闲、主题切换和窗口移动链路中反复触发 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`（WER 内层 `0x80070578`），转储栈包含 `CWindowChrome::UpdateBridgeWindowSizePosition`、`InputNonClientPointerSourceWinRT::RunMoveSizeLoop` 和 `uxtheme`。不要再为了标题栏视觉把这条路径加回来；页面内容和 Mica 背景继续保留。

以下涉及自定义 `TitleBar`、`PreferredTheme` 或 caption 颜色的条目是历史上的排查记录，只用于理解旧实现；当前系统标题栏方案不得据此恢复这些调用。

**系统标题栏不会自动跟随 XAML 实际主题**：暗色模式下页面内容变暗而标题栏仍为亮色，是因为 `FrameworkElement.ActualTheme` 不控制 DWM 绘制的非客户区。当前实现由低优先级 UI 队列调用 `WindowInterop.SetTitleBarDarkMode`，设置 `DWMWA_USE_IMMERSIVE_DARK_MODE`，并按上次已应用值做幂等判断。只能使用 DWM 属性；不要恢复 `AppWindowTitleBar.PreferredTheme`、caption 按钮颜色或 `ExtendsContentIntoTitleBar`。

**只广播 `WM_SETTINGCHANGE` 不能覆盖所有应用**：系统亮暗模式变化需要同时广播 `WM_SETTINGCHANGE`（`ImmersiveColorSet`）和 `WM_THEMECHANGED`，并使用同步广播保证字符串指针在接收方处理期间有效。即使如此，任务管理器等仍可能只更新内容区而保留自己的浅色命令栏，Chromium / Electron 应用也可能使用独立主题设置；这是应用自身不响应系统消息，不能通过跨进程改窗口属性解决。

**托盘收起不要隐藏顶层 WinUI 窗口**：`AppWindow.Hide()` / `AppWindow.Show()` 和 `SW_HIDE` 都可能让当前页面触发 `Unloaded`，再次显示时只恢复顶层窗口，不会把整棵 XAML 内容重新挂载；切换、AI 对话等页面会黑屏，随后伴随 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`。本机还实测到 `OverlappedPresenter.Minimize()` 与 `Restore()` 会直接破坏 XAML 内容树，即使用按钮事件排队执行也无效。当前正常路径是：收起前先用 `WindowInterop.IsWindow` 确认句柄有效，在窗口仍处于还原状态时设 `AppWindow.IsShownInSwitchers = false`，再用 CsWin32 `ShowWindow(SW_MINIMIZE)`；唤回时先检查句柄，再设回 `true`，调用 `ShowWindow(SW_SHOWNOACTIVATE)`，最后 `Activate()` 和 `BringToFront()`。2026-11-18 实测反序执行（先最小化、再移除切换器）会让 `AppWindow` 偶发以 `E_INVALIDARG`（`0x80070578`）触发 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`，且异常发生在原生层、`try/catch` 外部也兜不住；因此顺序不能颠倒，两个切换器操作仍要各自包在 `try/catch` 里。不要移动窗口到屏幕外，也不要用 `SW_HIDE`。

**首次 `--tray` 启动不要主动最小化或隐藏窗口**：新创建的 WinUI 窗口本来就是未显示状态；在首次显示前调用 `_windowState.Restore()`、`SW_MINIMIZE` 或 `SW_SHOWMINNOACTIVE` 都可能触发 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`（WER 前置异常为 `E_INVALIDARG`）。`--tray` 启动只标记托盘状态并保留窗口初始隐藏状态；尺寸在用户首次唤出、窗口激活后恢复。只有窗口已经正常显示后，关闭按钮和显示 / 隐藏热键才能走 `SW_MINIMIZE`。

**系统关闭按钮会留下 caption 悬停状态**：窗口使用内置 `TitleBar` 时，点击系统关闭按钮会结束非客户区鼠标跟踪；若在 `AppWindow.Closing` 中取消关闭并立即收起，窗口可能收不到 pointer-exited，唤回后关闭按钮仍是红色。收起仍走 `SW_MINIMIZE`，唤回前先调用 `WindowInterop.ClearCaptionButtonHover` 发送 `WM_NCMOUSEMOVE` / `HTNOWHERE`。该清理对标准标题栏无副作用。

**失焦时切换主题会让标题栏按钮保留旧字形颜色**：`AppWindowTitleBar.PreferredTheme` 会刷新 caption 背景，但窗口不在前台时，系统不会按新主题重算最小化 / 最大化 / 关闭按钮的字形；重新激活也不会自动补一次。必须显式设置 `ButtonForegroundColor`、`ButtonHoverForegroundColor`、`ButtonPressedForegroundColor` 与 `ButtonInactiveForegroundColor`，并在 `Activated` 的重新激活分支通过 `QueueWindowThemeRefresh()` 排队刷新。回归路径是让窗口失焦后切换主题、再激活，分别检查正常与最大化状态。

**关闭回调不要直接切换 presenter**：`AppWindow.Closing` 中先设置 `Cancel = true`，再用 `DispatcherQueue.TryEnqueue` 执行收起；事件回调栈内直接改变窗口状态会与 WinUI 消息处理重入。真正退出只由托盘菜单触发。

**托盘退出不要从菜单 `Click` 回调直接销毁托盘**：2026-11-19 实测，点击“退出”后在 `MenuFlyoutItem.Click` 栈内直接等待 `ExitApplicationAsync()`、释放菜单所属 `TrayHost` 并调用 `Application.Exit()`，会出现“点了没退出”，并留下 `Microsoft.UI.Xaml.dll` 的 `0xC000027B` / WER `0x80070578`（无效窗口句柄）。退出项只能先记录请求并让菜单关闭；等 `MenuFlyout.Closed` 后再排一轮 UI 队列进入退出流程，确保 Click / Closed 输入回调先返回。退出流程必须分阶段 `try/catch` 停止后台任务、保存窗口状态、释放托盘和 `AppHost`，某步失败也继续收尾，最后用 `Environment.Exit(cleanupFailed ? 1 : 0)` 结束；确认退出后禁止把 `_exitRequested` / `_exiting` 重置回 false，也不能在可能已损坏的 XAML 树中调用 `Application.Exit()`。

**标题栏主题与托盘图标不要在 `Activated` 回调内同步刷新**：2026-11-19 的崩溃转储显示 `uxtheme → user32!SendMessageW → Microsoft.UI.Xaml → Microsoft_UI_Input → Microsoft_UI_Windowing_Core → uxtheme` 反复重入，最终以 `0x80070578`（无效窗口句柄）触发 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`。不要在 `Window.Activated` 或 `FrameworkElement.ActualThemeChanged` 回调栈内直接写 `AppWindowTitleBar` 并调用 `TrayIcon.SetIcon`；应通过 `DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ...)` 排到下一轮消息循环，并用一个 bool 合并同一轮内的多次请求。回归路径是切换托盘图标后关闭到托盘，再真实左键唤回并等待至少 2 秒，进程必须持续响应且无新增 dump。

`PreferredTheme` 会再次驱动 caption 主题切换，只应在构造窗口和 `ActualThemeChanged` 时设置；普通窗口重新激活时只重刷四个按钮前景色，不要重复写 `PreferredTheme`，否则会把激活路径重新带回 `uxtheme` 重入。

2026-12-04 又从 1.5 小时运行后的 WER 转储复现了同一路径：`ActualThemeChanged → QueueWindowThemeRefresh → PreferredTheme` 可能再次驱动主题变化，即使已经排到低优先级队列，仍会形成多次 `uxtheme → SendMessageW → XAML` 重入。仅合并排队请求不够，必须按“上次已应用的 caption 主题”和“上次已应用的按钮主题”做幂等判断：主题未变化时 `ApplyTitleBarTheme` 直接返回，不重复写 `PreferredTheme` 或按钮颜色。回归时临时切换系统亮暗主题 3 次并恢复，进程必须持续存活且没有新的 `0xC000027B` 转储。

**UI Automation `InvokePattern` 不适合关闭按钮生命周期回归**：对未激活窗口直接 invoke 导航或关闭按钮，可能产生真实鼠标不会触发的 `Unloaded`。回归黑屏时必须先切换到目标窗口，再用 `winapp ui click` 执行鼠标路径；不要用截图黑屏反推生产用户操作必然失败。

**`ContentDialog` 内部滚动器默认禁用垂直滚动**：WinUI 默认模板的 `ContentScrollViewer` 是 `VerticalScrollBarVisibility="Disabled"`，高表单在矮窗口里会被直接裁切。业务 `Content` 必须再包一层 `ScrollViewer`，按 `XamlRoot.Size.Height` 设置 `MaxHeight`，并订阅 `XamlRoot.Changed` 处理对话框打开期间的窗口缩放。错误提示应放在滚动区外，否则用户停留在表单顶部提交时看不到校验结果。

**托盘 `MenuFlyout` 的行高会跟随最后一次输入设备**：WinUI 默认模板通过 `PaddingSizeStates` 在鼠标 / 键盘间距（约 32 DIP）与触摸间距（约 40 DIP）之间切换，程序化弹出时如果输入设备仍是 `None`，会回退到触摸间距（官方 issue `microsoft/microsoft-ui-xaml#7374`，标记为不计划修改）。WinUIEx 的托盘菜单由独立隐藏窗口在 Shell `WM_CONTEXTMENU` 回调里程序化打开，最容易触发。应用级或菜单项级覆盖 `MenuFlyoutItemThemePadding` / `MenuFlyoutItemThemePaddingNarrow` 实测无效，因为默认模板直接解析内部静态资源；必须使用 `App.xaml` 的 `TrayMenuFlyoutItemStyle` / `TrayMenuFlyoutSubItemStyle`，并由 `TrayHost.ApplyTrayMenuStyles` 递归应用到一级和二级菜单。该入口只对精确的 `MenuFlyoutItem` 套用普通项模板；`ToggleMenuFlyoutItem`、`RadioMenuFlyoutItem` 和 `SplitMenuFlyoutItem` 需要各自的状态部件，不能复用普通模板，新增时必须补专用样式和分派。固定模板同时移除了原生触摸间距，触控输入也会使用约 31 DIP；若后续要求托盘支持触控，应另做固定约 40 DIP 的完整模板，而不是重新按输入设备切换。回归时连续打开两次一级菜单并展开“切换”，各项内部 `Padding` 应始终为 `11,4,11,5`，`ActualHeight` 不应在 `31.33` 与 `39.33` DIP 之间跳动。

**窗口子类化与 WinUI 3 消息泵冲突**：`SetWindowSubclass` 或自绘 `WM_GETMINMAXINFO` 会导致原生崩溃（`0xc000027b`）。已两次验证，一律改用官方 API。

**`DisplayArea.FindAll()` 在窗口打开时可能抛 `InvalidCastException`**：调用处必须 `try/catch`，失败时视为可见、不阻塞窗口打开。

**`AppWindow.PreferredMinimum*` 属性不存在**：最小尺寸在 `OverlappedPresenter` 上，用 `PreferredMinimumWidth` / `PreferredMinimumHeight`。

**`App.UnhandledException` 只能兜底托管异常**：原生崩溃（XAML 层）不经过它，只能靠事件日志排查。

**`WM_SETTINGCHANGE` 不是系统时间变化的同义词**：主题切换广播的 `WM_SETTINGCHANGE` 也会进入隐藏消息窗口。若把整个 `WM_SETTINGCHANGE` 当成时钟/时区变化，会让脚本调度器在每次亮暗主题切换时重复重新布防。只响应 `WM_TIMECHANGE`，以及 `lParam` 明确为 `TimeZone` / `intl` 的 `WM_SETTINGCHANGE`。

**没有 XAML 设计器**：这不是缺陷而是优点——所有界面都是纯文本，可读、可改、可 diff。UI 改动必须写成可 review 的 XAML diff。

**切换页不要自定义 `Expander` 的 `ControlTemplate`，也不要操作模板内部元素**：把 `ToggleSwitch` 通过 `Tag` 注入模板、在标题上覆盖 `ContentControl`、再监听 `IsExpanded` 修改内容 `Border.Height`，会在本机 WinUI 3.3 触发 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`。日志里可能先看到 `MeasureOverride` 抛 `ArgumentException`，也可能直接以 `E_INVALIDARG`（`0x80070578`）fail-fast。切换页两个分组必须使用内置 `Expander` 默认模板，只通过样式设置背景、边框、圆角与内边距；自动切换开关放在 `Expander.Header` 的独立列，不要再使用 `Expander.Tag` 承载交互控件。下方分组由 `SwitchGroupsHost` 的父级 `RepositionThemeTransition` 平滑跟随；不要补间 Expander 自身的 `Height` 或套裁切宿主，否则会与原生内容滑动和 Composition Clip 并行造成延迟或闪烁。

**标题与内容不要共用外层统一底色**：`Expander` 的标题表面使用默认卡片底色，内容表面使用次级卡片底色，两层半透明画刷叠在外层 `Border` 上会产生标题偏亮、内容偏暗和接缝发灰。切换页要保持标题、1 DIP 接缝、内容三个层次各自独立，不要再套统一卡片背景。

**`UserControl` 没有自动化节点**：把 `AutomationProperties.AutomationId` 设在 `UserControl` 上等于没设——它在 UIA 树里不出现，既搜不到也无法被 `winapp ui focus` / `send-keys --target` 定位。自定义控件若要被自动化与读屏使用，根元素要用可聚焦控件（如 `Button`），或由控件把 ID 转交给内部可聚焦元素。

**`Button` 会把 `PointerPressed` 标记为已处理**：XAML 上的 `PointerPressed="…"` 普通订阅**永远不会被调用**（与 `RichEditBox` 内部 `ScrollViewer` 吞滚轮同源）。要收到这类事件必须 `AddHandler(UIElement.PointerPressedEvent, handler, handledEventsToo: true)`。另外 WinUI 的 `RoutedEventArgs` **没有 `Handled`**（那是 WPF），想阻止冒泡只能在指针阶段拦（`PointerRoutedEventArgs.Handled`）。

**指针点击会引起焦点抖动**：点击可聚焦控件时会先 `LosingFocus` 再 `GettingFocus`。若在 `LosingFocus` 里无条件清状态（如取消热键录制），按键恰好落在空档就会被丢弃，表现为「点了没反应」。判断焦点是否仍在控件内部（`VisualTreeHelper.GetParent` 向上走）再决定是否清状态。

**XAML 里的初值会立刻触发事件**：`ToggleButton` / `AppBarToggleButton` 写 `IsChecked="True"` 会在**解析期**就触发 `Checked`。若该处理器引用了同一 XAML 中**定义在其之后**的元素（此时还是 `null`），会抛 `NullReferenceException`，而 XAML 层把它包装成极具误导性的「`Failed to assign to property 'ToggleButton.IsChecked'`」并导致 `0xC000027B` 启动崩溃。事件处理器里务必对后定义元素做空值保护。

**XAML 崩溃的定位办法**：`0xC000027B` 只有「应用已启动」一行日志时，给 `App` 挂 `UnhandledException` 把 `e.Exception` 写进日志，通常能拿到带行号的 `XamlParseException`（本次就是靠它定位的）。

**页面 Unloaded 后禁止继续操作 XAML**：异步请求、图片解码、延迟滚动和窗口激活回调都可能在页面已经卸载后继续执行。此时设置控件属性、调用 `Focus()` 或 `ScrollIntoView()` 会把失效的 XAML 控件交给 WinUI，表现为黑帧并最终以 `0xC000027B` 退出。所有异步续体必须先检查 `IsLoaded` 和 `XamlRoot is not null`；卸载后只允许保存文件等非 UI 工作。特别检查 `FileOpenPicker` / `FileSavePicker` / `ContentDialog` 返回后的续体：切换页的壁纸选择器与定位请求都可能在等待期间被托盘菜单切走，此时只能保存配置、清理临时文件并写日志，不能再更新按钮、提示条或读屏名称。AI 页不再订阅全局 `Window.Activated` 来抢输入焦点。

**页面卸载后不要用 `Frame.Navigate` 抢救**：实测长停用或 UIA 激活后 `Frame` 仍报告 `CurrentSourcePageType`，但页面已经卸载；此时再调用 `Navigate` 会在 `Microsoft.UI.Xaml.dll` 中以 `0xC000027B` 崩溃，WER 前置异常为 `0x80070578`（无效窗口句柄）。所有导航入口都要先检查 `NavFrame.Content is Page { IsLoaded: true, XamlRoot: not null }`，页面失效时只暂存目标并交给恢复计时器；恢复检查必须同时匹配预期页面类型，不能把另一个仍挂载的旧页面当成恢复完成，导航成功后也要基于新代次重新检查目标。仍然失效时启动新进程并传入当前页面；子进程进入 WinUI 启动流程后必须通过命名事件与旧进程握手，旧进程确认握手完成且子进程仍存活，才释放托盘、窗口状态和 `AppHost`，再用 `Environment.Exit(0)` 退出。自动重启最多一次，且只有预期页面稳定挂载后才清空重启预算。不要调用 `Application.Exit()` 处理已经损坏的 XAML 树，也不要继续对旧树导航。

**中文输入法会吃掉/转换注入的字符**：`winapp ui send-keys ... text=AB1CD` 实测结果是 `AB`、`XYZ789` 变成 `XYZ'7'8'9`——根因是**输入法（IME）当时处于中文态**，注入的数字/符号被输入法拦截或改写，**不是应用缺陷**。做注入输入验证前先切到英文输入法，或只注入字母/中文，否则会把输入法问题误判成应用 bug。

**验证不得污染用户数据**：`%APPDATA%\WithWindows\` 下的草稿、配置是用户的真实数据。用注入文本 / 改字号等方式验证后必须还原（先快照再写回，或按「新内容以原文为前缀」精确截断）；更稳妥的是不碰真实文件。

## 热键与配置

**热键注册失败不抛异常**：`RegisterHotKey` 返回 `false` 并设置 Win32 错误码（`1409` = 已被占用）。必须把失败原因回传设置界面，否则用户只会觉得「按了没反应」。

**窗口类的窗口过程必须由进程级静态字段持有**：同名窗口类在进程内只注册一次，后续实例不会替换已注册的 `lpfnWndProc`。若委托只挂在单个实例上，该实例被回收后，后续创建窗口会调用失效的函数指针并原生崩溃。当前实现用静态 `WNDPROC` 长期持有回调，再按 `HWND` 路由到对应消息窗口实例。

**新旧实现共用同一把命名互斥体与数据目录**：`Local\WithWindows.SingleInstance` 与 `%APPDATA%\WithWindows\` 是全局资源。过渡期若主检出的旧构建（`src/WithWindows.UI`，net8）还留在后台，新构建一启动就会判定「已有实例」而**静默退出**，且新日志因文件被占用降级为丢弃——表现为「什么都没发生、日志也没新增」。验证前先 `Get-Process -Name WithWindows` 确认没有陈旧实例。

**残留绑定会静默占住按键**：曾出现旧配置里的 `theme` 绑定与 `display_mode` 同绑一个键，`theme` 先注册成功，导致 `display_mode` 永远注册失败，而界面上看不到也改不掉。因此配置加载时要自愈式清理未知绑定，禁用工具时要先注销热键。

**窗口位置 `(0, 0)` 是合法坐标**：不能用 `0` 当「未保存」的哨兵，必须用 `null`。恢复位置前要校验可见性，超出屏幕时移回主屏居中。

## 生命周期与日志

**`Logger` 生命周期等于应用**：由 `App` 持有实例字段，热键回调会跨 `OnLaunched` 使用，禁止用局部 `using` 释放（曾导致崩溃）。

**日志文件不能独占打开**：WER、资源监视器或诊断工具可能短暂读取 `log.txt`；若用默认共享模式打开失败，`Logger` 会降级为丢弃全部日志，真正崩溃看起来就像“没有日志”。当前使用 `FileShare.ReadWrite | FileShare.Delete` 追加写入，保证诊断期间仍能留下关键记录。

**单实例互斥体必须由 `App` 字段持有到进程退出**：写成 `OnLaunched` 里的局部 `using` 会让第二个实例在常驻期间照样起来。

## 构建与发布

**发布/构建前必须停掉常驻实例**：运行中的 exe 会锁住输出文件，构建报 `MSB3021` / `MSB3027`——这是文件占用，不是代码错误。

**单文件发布时 WASDK 强制要求 `EnableMsixTooling=true`**：`-p:PublishSingleFile=true` 时必须同时开启该属性（csproj 已按条件处理），否则启动即崩。

**普通构建与单文件发布不能复用同一份 WinRT 激活清单**：WindowsAppSDK 的 `CreateWinRTRegistration` 按时间戳判断是否重建，普通构建先写出的 `app.manifest` 不含 `%MICROSOFT_WINDOWSAPPRUNTIME_BASE_DIRECTORY%` 的 `loadFrom` 重定向；随后 `PublishSingleFile=true` 若跳过重建，单文件 exe 启动时会在激活 WinUI 类型时以 `0x8007007E` 找不到模块退出，`--smoke` 也会失败。`WithWindows.App.csproj` 在 `CreateWinRTRegistration` 前删除旧合并清单，强制按当前 `PublishSingleFile` 重新生成；不要移除这个清理目标。发布后仍须用 `scripts/test-published-exe.ps1` 实际运行 `--smoke`，不能只看文件存在。

**WinUI 3 不支持裁剪**：`PublishTrimmed` 必须为 `false`。`PublishSingleFile` 仅支持「未打包 + 自包含」组合。

**审查 / 自检构建输出不要留在项目目录**：`codex exec review` 等工具可能在 `src/WithWindows.App/artifacts/review-build` 留下一整份发布副本；WinUI 的 PRI 资源索引会把其中的 XBF / Assets 当成内容，单文件发布再把整份副本打包进 exe（实测 exe 从约 225 MB 涨到约 380 MB，安装器从约 60 MB 涨到约 96 MB）。`Directory.Build.props` 已用 `DefaultItemExcludes` 排除 `artifacts/**`；临时发布仍应放在 `dist-*` 并在完成后清理。

**WindowsAppSDK 2.5 元包默认带 AI / ML / Search / Widgets**：即使项目不使用这些 API，`Microsoft.WindowsAppSDK` 也会把 ONNX Runtime、DirectML、语义索引等组件带进自包含发布（约 50 MB）。官方在 [WindowsAppSDK#6015](https://github.com/microsoft/WindowsAppSDK/issues/6015) 建议自包含应用直接引用需要的组件包；[#6464](https://github.com/microsoft/WindowsAppSDK/issues/6464) 也记录了相同问题和其他用户的排除做法。本项目的 App 现在直接引用 Base / Foundation / InteractiveExperiences / WinUI / DWrite / Runtime，不再引用元包；升级 WASDK 或改用新组件时要重新跑全页面回归。

**系统通知当前仍使用托盘横幅**：Windows App SDK 2.5.1 的未打包自包含组合曾出现通知注册崩溃；2.6.4 的发布说明修复了 `AppNotificationManager` / `AppInstance` 调用崩溃，以及自包含应用注册通知时缺少 `Microsoft.WindowsAppRuntime.Insights.Resource.dll` 的问题。当前待办提醒继续复用现有 WinUIEx 托盘图标：先枚举当前进程窗口并用 `Shell_NotifyIconGetRect` 找到图标宿主，再通过 `Shell_NotifyIcon(NIF_INFO)` 显示原生横幅。该路径只在主窗口可见且未最小化时调用，隐藏期间到期的项目在窗口重新激活后补发；Windows 11 横幅是短暂的，不保证进入通知中心。后续若改回 `AppNotificationManager`，仍必须在未打包自包含与 `--tray` 启动组合下实际回归。

**WinUI 语言资源不受 `SatelliteResourceLanguages` 控制**：`Microsoft.ui.xaml.dll.mui` 等原生资源会随 WindowsAppSDK 一起进入发布目录，`SatelliteResourceLanguages` 只影响 .NET 卫星程序集。要在单文件里真正删掉其它语言，必须在 `_ComputeFilesToBundle` **之前**过滤 `ResolvedFileToPublish`；写成 `BeforeTargets="GenerateSingleFileBundle"` 时，`_ComputeFilesToBundle` 已经把条目搬进 `_FilesToBundle`，过滤不会生效（实测尺寸完全不变）。

**XAML 编译器的报错很含糊**（如 `MSB3073` / `XamlCompiler.exe`）：先退回最简结构确认，检查 `UseWinUI`、`WindowsPackageType` 相关属性与命名空间，不要自创恢复结构。

## 本机环境

**本机 .NET 8 运行时卸载不掉**：它们带 `SystemComponent=1` 且被 Visual Studio 当作组件安装，`winget` / `msiexec` 都返回成功但实际不动。要清只能走 Visual Studio Installer，**不要强删目录**（会破坏 MSI 数据库）。

**编译需要 .NET 10 SDK**：9 的 SDK 不能编译 `net10` 目标框架。

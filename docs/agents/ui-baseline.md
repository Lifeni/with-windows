# 界面基线

本文记录当前界面结构与稳定的 UI Automation 标识。更早的逐次验证记录保留在 Git 历史中。

## 基本检查

```powershell
winapp ui inspect -a WithWindows -i
winapp ui screenshot -a WithWindows
```

项目同时支持浅色、深色和高对比度主题。README 的八张截图浅色与深色各四张，缩放比例随系统设置。

## 无障碍

- 页面标题使用 `HeadingLevel=Level1`；折叠组与一级区块使用 `Level2`；组内小节使用 `Level3`。
- 设置页 `AutoStartToggle` 的读屏名为“开机自启”，辅助说明为“开机时自动启动并隐藏到托盘”；相邻的“开 / 关”状态文字是视觉重复，设为 `AccessibilityView=Raw`。
- 显示切换与主题切换的 `Expander` 分别有“显示切换”“主题切换”名称；设置页关于组有“关于”名称。
- `NotepadEditor`、`FindBox`、`ReplaceBox`、`ChatInput`、`ChatMessageList`、`TodoList` 均有明确可读名称。
- 待办和脚本的重复行操作名称包含对象标题，例如“删除待办：买牛奶”“运行脚本：每日摘要”，不依赖列表项上下文才能区分。
- `DisplayModesHint`、`ChatReplyStatusText`、待办/脚本摘要、表单校验与主要错误 `InfoBar` 使用 `LiveSetting=Polite`；每秒变化的时钟和字数统计不要设为 Live。
- Markdown 任务列表的勾选图形是纯装饰，使用 `AccessibilityView=Raw`，不暴露为无名复选框。
- 快捷键录制框把宿主的 AutomationId 和 Name 同步到内部可聚焦按钮；清除按钮有独立派生 ID。
- 记事查找面板支持 `Esc` 关闭，关闭时把焦点恢复到编辑器；查找/替换输入框分别有“查找内容”“替换为”名称。

## 窗口与导航

- 顶层标题栏：系统标题栏；不使用 `ExtendsContentIntoTitleBar` / `SetTitleBar` / `AppWindowTitleBar.PreferredTheme`，也不自绘 caption 按钮。亮暗由 DWM `DWMWA_USE_IMMERSIVE_DARK_MODE` 同步。
- 导航折叠：`NavigationView` 内置的 pane toggle 按钮；页面内容从系统标题栏下方开始。
- 主导航：`MainNavView`
- 页面入口：`NavItemNotepad`、`NavItemTodo`、`NavItemAi_chat`、`NavItemScheduled`、`NavItemTimers`、`NavItemDisplay`、`SettingsItem`
- Sandbox UI 冒烟依次选择七个页面入口，并分别以 `NotepadEditor`、`TodoNewInput`、`ChatInput`、`ScheduledTaskNewButton`、`QuickTimerAddButton`、`DisplaySwitchGroup`、`DefaultWindowPageComboBox` 确认页面已经出现。
- Sandbox UI 冒烟在启动前预置一条已完成历史记录，页面检查后返回定时页，确认该行显示“10 分钟后执行关机”、包含“已于”的执行时间与“已完成”，连续两次触发 `QuickTimerRepeat_<id>` 确认防连点保护下只按原延迟创建一条新的待执行任务并注册 Windows 计划任务、原历史记录保留，新任务行包含“预计”执行时间与“待执行”，再取消新任务确认其列表行、本地记录与系统任务均被移除；随后为完成记录预置同名残留系统任务并点击 `QuickTimerDelete_<id>`，确认列表行、`timers.json` 记录与残留系统任务均被移除；再点击 `QuickTimerAddButton` 打开 `QuickTimerEditorDialog`，确认动作按钮、`QuickTimerDelay30Button` 与 `QuickTimerSchedulerHint` 出现后通过 `PrimaryButton` 添加一条默认 30 分钟后的关机任务，确认出现 `QuickTimerListItem_<id>` 且 Windows 任务计划程序已注册对应任务；外部把任务改成重启并停用后，重新进入定时页确认该行显示“重启”“已停用”，点击 `QuickTimerCancel_<id>` 确认该行与系统任务均被移除；再重新添加一条任务，关闭窗口到托盘并展开「定时」子菜单，随后强制结束应用确认系统计划任务仍保留，再进入 `--tray` 隐藏启动检查。
- Sandbox UI 冒烟同时覆盖常规启动与 `--tray` 隐藏启动；后者不得出现可见主窗口，但进程必须可响应且托盘图标已注册。
- Sandbox UI 回归脚本会在本次创建的 Sandbox 宿主窗口首次可见时自动最小化，避免后台自动化抢占前台；脚本不最小化或关闭宿主机上已有窗口。
- 固定栏分隔线：记事工具栏底部与状态栏顶部、待办输入区顶部、对话标题栏底部与输入区顶部、脚本标题栏底部，各使用 1 DIP `ChromeDividerBrush`；亮色为浅黑线，暗色使用比固定栏更深一档的黑色线，滚动内容内部的卡片之间不加分隔线。
- 关闭窗口和 `Alt+F4` 隐藏到托盘，真正退出只走托盘菜单。
- 托盘右键菜单一级与二级项的 XAML 实际高度约为 `31.33 DIP`；UIA 包围盒扣除项外边距后约为 `26.67` 至 `27.33 DIP`，不随最后一次输入设备在鼠标与触摸间距之间跳动。`TrayItem...`、`TrayTimerMenu`、`TraySwitchMenu`、`TrayTimerEmpty`、`TrayTimerManage`、`TrayItemSwitchDisplay` 与 `TrayItemSwitchTheme` 自动化 ID 保持不变。

## 页面宽度

除记事页的全宽编辑画布和 AI 对话底部的全宽输入栏外，工具页内容区统一使用 `PageContentMaxWidth`，当前值为 1000 DIP。待办、AI 对话消息区、脚本、定时、切换与设置页在大窗口下居中显示，窄窗口下跟随可用宽度。

## 动效

页面切换使用 `EntranceNavigationTransitionInfo`。待办、对话、脚本和运行记录列表使用 `AddDeleteThemeTransition` 与 `RepositionThemeTransition`。主窗口首次内容使用 `EntranceThemeTransition`。所有程序化 `ContentDialog` 在显示前显式应用 `DefaultContentDialogStyle`，并把 `RequestedTheme` 同步为宿主根元素的 `ActualTheme`，避免运行中切换亮暗主题后对话框背景仍停留在旧主题；继续使用原生关闭动画。复杂对话框内部表单额外使用 `ChildrenTransitions`；定时任务对话框的表单子项采用非错峰的一次同步入场，避免与原生弹窗入场叠加成两段展开。运行日志 `Popup` 使用 `PopupThemeTransition` 统一打开和关闭动画，并使用应用内显式遮罩处理点击外部与 `Esc` 关闭，避免脚本启动前台程序后系统轻触关闭层自动关闭日志。以上动画均遵循系统动效设置。

折叠组件通过应用资源 `ExpanderChevronMargin` 将展开箭头右侧留白统一为 16 DIP，与设置卡片行的右侧控件对齐。

切换页的两个分组使用内置 `Expander` 的默认模板。`SwitchGroupExpanderStyle` 只设置内容区背景、边框、圆角与拉伸对齐，不设置 `ControlTemplate`。标题由原生模板使用 `CardBackgroundFillColorDefaultBrush`，内容使用 `CardBackgroundFillColorSecondaryBrush`，内容边框为 `1,0,1,1`，标题底边形成 1 DIP 接缝；不套外层统一 `Border`。两个分组直接放在同一个 `StackPanel` 中，父级 `SwitchGroupsHost` 使用原生 `RepositionThemeTransition`，让下方分组平滑跟随。不手写 Expander 高度 `Storyboard`、不修改 `Clip`，也不操作模板内部元素。原生展开约 333 ms、收起约 167 ms。

## 记事

- 工具栏：`NotepadToolbar`、`NotepadClock`、`NotepadFind`、`NotepadSave`
- 编辑器：`NotepadEditor`
- 状态栏：`NotepadStatusCaret`、`NotepadStatusCount`、`NotepadWrap`、`NotepadStatusZoom`
- 查找替换：`FindPanel`、`FindBox`、`ReplaceBox`、`FindNextButton`、`FindPrevButton`、`ReplaceButton`、`ReplaceAllButton`

编辑区保持透明背景；顶部工具栏与底部状态栏使用 `LayerFillColorDefaultBrush`，工具栏底边和状态栏顶边各有一条 1 DIP 分隔线。切换页面后编辑器自动获得焦点。

## 待办

- 底部输入栏：`TodoToolbar`
- 输入：`TodoNewInput`
- 列表与摘要：`TodoList`、`TodoSummary`
- 状态提示：`TodoReminderBar`、`TodoErrorBar`、`TodoEmptyState`
- 行操作：`TodoComplete_*`、`TodoReminder_*`、`TodoDelete_*`
- 提醒对话框：`TodoReminderDate`、`TodoReminderTime`、`TodoReminderValidation`

待办输入栏位于页面底部，顶边有一条 1 DIP 分隔线。输入框复用 `ComposerTextBoxStyle`，高度与对话输入框一致为 52 DIP；输入框保持透明背景、透明边框且不显示焦点边框；按 `Enter` 添加，不显示发送按钮。

提醒对话框直接显示日期与时间选择器，不使用“启用提醒”开关；已有提醒通过次级按钮移除，两个选择器高度均为 40 DIP。

## AI 对话

- 标题：`ChatSessionTitle`、`ChatModelInfo`
- 操作：`ChatNewSessionButton`、`ChatConfigureButton`、`ChatBusyRing`
- 消息：`ChatMessageList`、`ChatEmptyState`、`ChatErrorBar`
- 输入与附件：`ChatInput`、`ChatPendingAttachments`、`ChatRemoveAttachmentButton`
- 发送状态与停止按钮：`ChatReplyStatus`、`ChatReplyStatusText`
- AI 脚本提案：`ChatScriptProposalDialog`、`ChatScriptProposalSummary`、`ChatScriptProposalPreview`

空状态使用与待办页一致的 42 DIP 字体图标和说明文字。输入框复用 `ComposerTextBoxStyle`，高度为 52 DIP，使用主题填充色和透明边框，单行文字垂直居中；发送状态按钮使用同一高度。`Enter` 发送，`Shift+Enter` 换行，输入法组合期间不发送。发送期间输入框暂时替换为发送状态按钮，显示进度环和“AI 正在思考…” / “AI 正在回复…”，可按 `Esc` 或点击其所在状态条停止，完成或停止后恢复输入栏。用户明确要求创建脚本时，模型只能调用 `propose_csharp_script` 生成草案；应用校验脚本与计划后显示预览，用户确认后才写入脚本存储，不会自动运行、覆盖或删除已有脚本。

对话标题栏底边和底部输入区顶边各有一条 1 DIP 分隔线；存在待发送图片时，分隔线位于整个输入区顶部，不夹在图片与输入框之间。

AI 对话页使用 `NavigationCacheMode=Required`。切换到其他工具页时请求不取消，页面实例、流式内容和发送状态继续保留；关闭主窗口隐藏到托盘时同样继续生成。后台完成的脚本提案只暂存草案，返回 AI 页后再显示确认对话框；只有应用真正退出时才取消进行中的请求。

## 脚本

- 页面头部：`ScheduledTaskSummary`、`ScheduledTaskNewButton`
- 列表与空状态：`ScheduledTaskList`、`ScheduledTaskEmptyState`、`ScheduledTaskListItem_<taskId>`
- 行操作：`ScheduledTaskRun_<taskId>`、`ScheduledTaskStop_<taskId>`、`ScheduledTaskHistory_<taskId>`、`ScheduledTaskEdit_<taskId>`、`ScheduledTaskDelete_<taskId>`
- 状态提示：`ScheduledTaskErrorBar`
- 编辑对话框：`ScheduledTaskEditorDialog`、`ScheduledTaskNameBox`、`ScheduledTaskScheduleTypeComboBox`、`ScheduledTaskDatePicker`、`ScheduledTaskTimePicker`、`ScheduledTaskWeekdaySelector`、`ScheduledTaskDayOfMonthBox`
- 脚本与运行：`ScheduledTaskScriptEditor`、`ScheduledTaskTimeoutBox`、`ScheduledTaskEditorValidation`
- 运行日志：`ScheduledTaskHistoryDialog`、`ScheduledTaskRunHistoryList`、`ScheduledTaskRunItem_<runId>`、`ScheduledTaskRunEmptyState`、`ScheduledTaskRunOutput_<runId>`、`ScheduledTaskRunOutputEmpty_<runId>`

页面以脚本列表为主体，添加和编辑都在独立对话框中完成。标题区与 AI 对话页共用 48 DIP 高度，左上角以 14 DIP 单行文字显示脚本数量。执行方式包含仅手动、单次、每天、每周和每月；应用退出后不再执行计划，关闭窗口并驻留托盘时继续调度。计划区域按模式只显示相关字段：单次为日期与时间双列，每天只显示执行时间，每周在时间下方显示 7 个等宽星期切换按钮，每月为执行时间与每月日期双列。代码编辑器使用内置 `RichEditBox`，提供 C# 基础词法高亮和同步行号；计划设置在编辑器下方。脚本通过隐藏 helper 编译执行，停止或超时只终止 helper，脚本主动启动的程序可以继续运行。

运行日志与编辑对话框使用相同宽度上限。运行记录以单列圆角折叠卡片展示，默认展开最近一次，且可同时展开多条；展开后显示一个合并输出区，每行按实际到达顺序显示毫秒时间戳，用蓝色和红色文字区分标准输出与错误输出。弹窗使用固定默认高度，展开或折叠记录时不会发生窗口跳动；展开靠下记录时自动带入可视区域。手动运行结束后自动打开；弹窗使用应用内显式遮罩，可点击空白处或按 `Esc` 关闭。

## 定时

- 页头计数：`QuickTimerSummary`（单行“X 个定时”，与脚本页左上角计数样式一致）
- 页头入口：`QuickTimerAddButton`
- 列表与状态：`QuickTimerList`、`QuickTimerEmptyState`、`QuickTimerErrorBar`、`QuickTimerListItem_<taskId>`
- 行操作：`QuickTimerCancel_<taskId>`、`QuickTimerRepeat_<taskId>`、`QuickTimerDelete_<taskId>`
- 添加对话框：`QuickTimerEditorDialog`、`QuickTimerActionShutdownButton`、`QuickTimerActionRestartButton`、`QuickTimerActionLockButton`、`QuickTimerDelay5Button`、`QuickTimerDelay10Button`、`QuickTimerDelay15Button`、`QuickTimerDelay30Button`、`QuickTimerDelay60Button`、`QuickTimerDelay120Button`、`QuickTimerDelayCustomButton`、`QuickTimerCustomMinutesBox`、`QuickTimerEditorScroll`、`QuickTimerPreview`、`QuickTimerSchedulerHint`、`QuickTimerEditorValidation`；主按钮与取消按钮沿用原生 `PrimaryButton` / `CloseButton` 标识
- 托盘子菜单：`TrayTimerMenu`、`TrayTimerEmpty`、`TrayTimerItem_<index>`、`TrayTimerManage`

页面参考脚本页：顶部沿用 `ChromeHeaderBarStyle` 固定栏，左上角显示 14 DIP 单行计数“X 个定时”（`LiveSetting=Polite`），右侧是“添加定时”按钮；内容区最大宽度复用 `PageContentMaxWidth`，主体只保留列表、空状态与错误条，列表与空状态占据剩余高度并自行滚动，不嵌套第二层滚动器。

点击页头入口打开 `QuickTimerEditorDialog`。对话框内动作与延迟均使用单选式 `ToggleButton` 快捷按钮，而不是下拉框：三枚动作按钮带图标且始终有一项选中；延迟区为 4 列两行网格（5、10、15、30 分钟；1 小时、2 小时、自定义…，自定义跨两列）。选择“自定义…”后显示 `QuickTimerCustomMinutesBox`（1 至 1440 分钟）与“分钟”单位；预览通过 `LiveSetting=Polite` 实时显示本地日期、时间、动作与相对延迟；底部 `QuickTimerSchedulerHint` 说明任务会注册到 Windows 任务计划程序、应用退出后仍会执行且可由其他应用修改。自定义值不是 1 至 1440 的整数时，`QuickTimerEditorValidation` 在滚动区外说明原因并禁用 `PrimaryButton`；内容区由 `QuickTimerEditorScroll` 随窗口高度调整，校验行固定在滚动区外。

列表项标题显示配置延迟与执行动作（如“30 分钟后执行关机”，自定义动作为“30 分钟后执行自定义动作”），延迟由 `scheduledAt - createdAt` 还原并限制在 1 至 1440 分钟；副标题显示预计 / 已于 / 原定执行时间与状态（如“预计今天 23:45 执行・待执行”“已于今天 23:50 执行・已完成”）。其中待执行、已停用与外部修改使用预计时间，已完成使用 `finishedAt`（由对账写入平台 `LastRunTime`，缺失时回退计划时间）作为实际执行时间，执行中、失败与错过保留原定时间；状态文字使用系统语义色：已完成成功色、失败错误色、执行中强调色、已错过与外部修改警告色，待执行与已停用使用次级色；主题变化时页面监听 `ActualThemeChanged` 重建列表行以刷新画刷。列表先显示执行中、待执行、已停用与外部修改任务（按计划时间由近到远），再显示完成、失败与已错过记录（按结束时间由近到远）；旧文件中可能存在的 `cancelled` 记录不显示。待执行、已停用与外部修改行提供带对象上下文的取消按钮，点击后同时删除 Windows 任务计划程序中的任务、本地记录，并立即从列表与“X 个定时”计数中移除；执行中任务不显示取消按钮；已完成、失败与已错过行提供带对象上下文的删除按钮，点击后只移除本地历史（记录为已注册时尝试清理残留系统任务），并立即从列表与计数中移除；已完成且动作为关机、重启或锁屏的任务还提供带对象上下文的重复执行按钮，点击后按原动作与原延迟从当前时间创建新的待执行任务并注册 Windows 计划任务，原历史记录保留；同一任务在操作完成后 2 秒内（基于单调时钟）的连续触发只处理一次；未结束、失败、错过与自定义动作任务不显示重复按钮；外部修改动作后显示预设动作或“自定义”，系统停用时显示“已停用”，改成循环 / 多触发或非单一可执行动作时显示“外部修改”；失败、错过或外部修改原因作为第三行显示在卡片内。任务注册到 Windows 任务计划程序，应用完全退出后仍会按计划执行；前台页面会在临近计划时间后自动请求后台对账刷新状态。托盘「定时」子菜单打开时短暂等待后台对账结果，展示最多 3 条最近添加的待执行任务，点击任一条或“管理定时…”只跳转到定时页，不直接执行动作。

## 切换与设置

- 切换：`SwitchTitle`、`DisplaySwitchGroup`、`DisplayGroupSubtitle`、`ThemeSwitchGroup`、`ThemeGroupSubtitle`、`DisplayModesTitle`、`DisplayModesHint`、`ModeCheckBox_*`、`ThemeScheduleToggle`、`ThemeScheduleInfo`、`ThemeWallpaperTitle`、`ThemeWallpaperReset`、`ThemeLightWallpaperName`、`ThemeLightWallpaperButton`、`ThemeDarkWallpaperName`、`ThemeDarkWallpaperButton`、`ThemeWallpaperInfo`
- 设置：`AutoStartToggle`、`DefaultWindowPageComboBox`（记事 / 待办 / AI 对话）、`HotkeyBox_notepad`、`TrayIconStyleComboBox`（细线闪电 / 黄色图标）；卡片行 `CardRow` 只设置标题名称，不作为独立 UIA 节点
- 关于：`AboutExpander`、`AboutVersion`、`AboutBuildDate`、`AboutRepository`、`AboutOpenSourceNotices`
- 开源许可：`ThirdPartyNoticesDialog`、`ThirdPartyNoticesScroll`、`ThirdPartyNotice_<id>`、`ThirdPartyNoticeText_<id>`、`ThirdPartyNoticesFullTextButton`、`ThirdPartyNoticesFullText`

“关于”内容区使用上下 20 / 24 DIP 内边距；版本、构建日期、GitHub 仓库、开源与第三方组件四行保持控件自然高度，统一 12 DIP 间距，文本和链接垂直居中。不要通过增加每行 `MinHeight` 来撑高内容区，额外留白应放在内容容器的上下内边距。

“开源与第三方组件”从「关于」内打开，首层按“本应用 / 开源组件 / Microsoft 组件”分组，默认只显示组件名称、版本和许可证摘要；摘要行使用 12 DIP 次级文字，右侧下拉箭头表示可展开，不显示“点击查看许可”等重复提示。组件卡片使用 1 DIP 单线边框，右侧保留与滚动条分离的留白。展开组件后才读取 `Assets\Notices\Licenses` 中的离线许可原文；许可正文使用可选择的 `TextBlock` 和独立滚动区，不在卡片内再套一层文本框边框。底部“查看完整第三方声明”展开 `Assets\THIRD_PARTY_NOTICES.txt`。Windows App SDK 使用随 NuGet 包分发的 Microsoft Software License Terms，不归入开源组件分组。

切换页只保留两个内置 `Expander` 作为唯一一层折叠，默认展开；标题与内容分别是原生模板的两层卡片表面。“显示切换”标题下的副标题显示当前显示拓扑；“主题切换”标题下的副标题显示当前亮暗主题与自动切换状态，定位不可用时显示默认时间范围。标题使用 `CardBackgroundFillColorDefaultBrush`，内容使用 `CardBackgroundFillColorSecondaryBrush`，两层之间保留原生 1 DIP 接缝；不要在外面再套统一卡片或补一层同色背景。显示组内只有候选模式，主题组内只有主题壁纸，均不再提供快捷键行或手动时间选择器。展开后的内容位于透明内容区，`SettingsCardStyle` 只负责内边距，不绘制第三层卡片：左侧 52 DIP 与组标题图标后的文字对齐，右侧 16 DIP 与展开箭头右缘对齐，也与设置页「关于」折叠内容一致；两个分组之间间距 12 DIP；`SwitchGroupsHost` 使用原生 `RepositionThemeTransition` 让兄弟分组平滑跟随，不得手写 Expander 高度动画或套裁切宿主。没有嵌套第二层 `Expander`，也没有第二层小标题或整块大卡片。没有引入 `CommunityToolkit.WinUI.Controls.SettingsControls` 的 `SettingsExpander`，项目依赖白名单未包含该包。

“主题切换”的自动切换 `ToggleSwitch` 放在 `Expander.Header` 的第三列，与标题文字和展开箭头并列。实测在分组展开或收起时点击开关，都只切换开关自身，不会触发展开或收起。组内设置项标题统一使用 `BodyStrongTextBlockStyle`，壁纸文件名等状态文字使用次级小字。内容区与组标题同宽，不再额外设置左右外边距，也不在内容区再套一层卡片。

候选模式位于同一透明内容区，使用原生复选框；复选框行高 36 DIP，候选行之间不另加卡片或分隔线。恰好选中两项时，两个已选项均禁用，未选项仍可继续勾选；勾选第三项后所有选项恢复可操作。标题下方的 `DisplayModesHint` 同步提示“再勾选一项后即可调整当前选择”，并通过 `AutomationProperties.LiveSetting="Polite"` 宣告状态变化。主题壁纸同样位于透明内容区，使用左右等宽的大预览按钮：亮色和暗色各占一列，图片铺满上半区，模式名称与文件名位于图块底部；未设置时显示“选择壁纸”占位。主题壁纸标题右侧提供“恢复默认”，有任一套自定义壁纸时显示，可一次清除两套壁纸；该链接使用 12 DIP 字号、`MinHeight=0` 和零内边距，不得把标题行撑高。

设置页“托盘图标”卡片左侧使用 `E790` 字形，右侧 `TrayIconStyleComboBox` 提供“细线闪电”“黄色图标”，默认选中细线闪电。闪电字形铺满 ICO 画布，不额外保留安全边距。选择后立即写入 `tray.iconStyle` 并替换托盘图标；闪电样式在亮色主题显示深色闪电，在暗色主题显示白色闪电，系统主题变化后继续跟随。

## 截图

- [记事](../images/notepad.png)（浅色）
- [待办](../images/todo.png)（深色）
- [AI 对话](../images/ai-chat.png)（深色）
- [脚本](../images/scheduled-tasks.png)（深色）
- [定时](../images/timers.png)（浅色）
- [定时任务对话框](../images/timer-editor.png)（深色）
- [切换](../images/switch.png)（浅色）
- [设置](../images/settings.png)（浅色）

新增或重命名 UI Automation 标识时，必须同步更新本文件。

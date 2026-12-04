# 界面约定

新页面开工前先读 `ui-design-reference.md`；本文保留视觉规则的快速索引和参考实现入口。

## 一、壳层结构

- `MainWindow` 用 `NavigationView` + `Frame` 组成导航壳：左栏是工具列表，底部固定「设置」。
- 内容路由由 `NavigationViewItem.Tag` 驱动，映射表**由工具目录生成**：`ToolCatalog.Tools` 里 `ShowInNav` 的项进左栏，`MainWindow.BuildNavigation` 据此建 `_routes`。新增有页面的工具 = 在 `ToolCatalog` 加一条 + 写一个页面，**不要改 `MainWindow`**。
- 主窗口使用**系统标题栏**：不设置 `ExtendsContentIntoTitleBar`、不调用 `SetTitleBar`，也不写 `AppWindowTitleBar.PreferredTheme` / caption 按钮颜色。应用图标与标题交给系统标题栏，导航折叠使用 `NavigationView` 自带按钮；标题栏亮暗只通过 DWM immersive dark mode 同步。
- 不再自绘标题栏和系统 caption 按钮。自定义标题栏与窗口移动/DPI/主题切换组合会触发 `uxtheme → SendMessageW → Microsoft.UI.Xaml` 的原生重入 fail-fast；这条视觉差异不值得用稳定性换。
- 窗口背景用 `MicaBackdrop`（`Window.SystemBackdrop`）。
- 固定工具栏、状态栏与输入区通过 `ChromeHeaderBarStyle` / `ChromeFooterBarStyle` 使用 `LayerFillColorDefaultBrush` 和 1 DIP `ChromeDividerBrush`；暗色线色应比固定栏更深，不能使用提亮的白色分隔线。只在固定栏与滚动内容交界处加线，不在卡片之间重复画线。
- 待办与对话底部输入框复用 `ComposerTextBoxStyle` 和 `ComposerControlMinHeight`，统一高度、字体、水平内边距和边框；两者的底色差异通过页面级背景覆盖，不复制尺寸样式。
- 关闭按钮与 `Alt+F4` 都通过 `AppWindow.Closing` 隐藏到托盘，不销毁窗口；托盘收起使用 `ShowWindow(SW_MINIMIZE)`，不要依赖 `Closed` 事件做清理。真正退出只走托盘菜单。唤回前调用 `WindowInterop.ClearCaptionButtonHover`，清除系统关闭按钮可能残留的悬停状态。

## 二、主题与颜色

- **默认同时支持浅色与深色**，不做单主题。颜色、字体、间距一律走 `ThemeResource` 与系统画刷，禁止硬编码色值。
- 需要强调色时用系统强调色资源，不自己取色。
- 高对比度模式下不得丢失可读性，所以不用自绘背景替代系统画刷。

## 三、控件选择顺序

按这个顺序取第一个能满足需求的：

1. WinUI 3 内置控件与系统资源
2. CommunityToolkit.WinUI 的控件与助手（**不在第三方白名单里，引入前先问**；设置项优先用 `SettingsControls`）
3. 自己写

不要为了视觉定制就替换标准控件的交互；需要定制时，先尝试**组合、模板化或重设样式**内置控件。

## 四、布局

- 分组命令（页内工具栏、格式操作）优先用 `CommandBar` 或其他现成命令面，不要用 `StackPanel` 拼一排按钮。
- 集合类布局要明确滚动归属：页面本身已经纵向滚动时，不要假设嵌套的 `GridView` 还能正确渲染横向海报条。
- 不要给区块、列表、卡片套多余的 `Border` 包裹；子项本身已是卡片时再套一层就是「双卡片」。
- 卡片表面统一使用 `App.xaml` 的 `CardSurfaceStyle` / `CardExpanderStyle`，不要在页面里重复硬编码背景、1 DIP 描边和 6 DIP 圆角；折叠卡片直接套 `CardExpanderStyle`，不要再在外面包一层 `Border`。
- 单页多组设置优先用内置 `Expander` 的两层卡片表面：标题使用默认卡片底色，内容使用次级卡片底色，中间保留 1 DIP 原生接缝，不要在外层再套统一卡片。组内功能行使用透明内容区，左侧留 52 DIP，与组标题图标后的文字对齐，右侧留 16 DIP，与展开箭头右缘对齐，也与设置页「关于」折叠内容一致；不绘制第三层卡片，不嵌套第二层 `Expander`。折叠内容由原生模板负责，父级使用 `RepositionThemeTransition` 让兄弟分组平滑跟随，不手写 Expander 高度 `Storyboard` 或套裁切宿主。
- 响应式是「壳 + 页」的问题，不只是控件缩放：要明确宽、中、窄三档下导航形态、内边距、内容密度与页脚的处理。

## 五、图标

- 统一用 `FontIcon` + Segoe Fluent Icons 字形，不引入图片图标，除非是应用图标本身。
- 纯图标按钮必须给 `AutomationProperties.Name`，否则读屏与自动化都定位不到。
- **字形一律从 WinUI Gallery 的图标表里查**，不要凭记忆猜码点：

  ```powershell
  gh api "/repos/microsoft/WinUI-Gallery/contents/WinUIGallery/Samples/Iconography/IconsData.json" --jq '.content' |
    ForEach-Object { [System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(($_ -replace '\s',''))) } |
    ConvertFrom-Json | Where-Object { $_.Name -like '*Monitor*' } | Format-Table Name, Code, Tags
  ```

  例：左侧“切换”导航使用 `TaskView` = `E7C4`；分组标题“显示切换”仍使用 `Devices2` = `E975`。

## 六、参考实现（写代码前先看这两处）

用户已明确要求**直接参考现成实现**，不要自己从头试错：

| 参考库 | 看什么 |
|---|---|
| [microsoft/WinUI-Gallery](https://github.com/microsoft/WinUI-Gallery) | 控件用法与页面排版（设置页、关于页、示例页）；`WinUIGallery/Samples/Iconography/IconsData.json` 是**图标名 → 码点**的权威表；可直接照搬它的 XAML 结构 |
| [microsoft/PowerToys](https://github.com/microsoft/PowerToys) | 设置页形态：`src/settings-ui/Settings.UI/SettingsXAML/` 下的 `SettingsExpander` 卡片行、`Controls/ShortcutControl/`（快捷键控件：按键方块 + 铅笔按钮 + 弹窗录制） |

取代码用 `gh`（已登录）：

```powershell
gh search code --repo microsoft/WinUI-Gallery "关键词"
gh api "/repos/<owner>/<repo>/contents/<path>" --jq '.content'   # base64，解码后即文件内容
```

## 七、像素级细节由人决定

间距微调、配色选择、动效曲线这类视觉判断**不要由 AI 自行拍板**。研究显示模型面对重复 UI 模式时会"按模式补全"而非按像素还原。这类决策请标为「待人工确认」再交付。

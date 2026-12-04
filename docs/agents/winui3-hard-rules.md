# WinUI 3 硬规则

本文收录**能编译通过但在运行时失败**的坑。这类问题编译器不报错，只能靠规则避免。

## 一、API 代际混淆（最高频）

AI 的训练数据里 UWP / WPF / WinUI 2 的样本远多于 WinUI 3，容易写出"看起来对"的错代码。以下映射必须记牢。

| 禁止（UWP / 旧代） | 正确（WinUI 3） |
|---|---|
| `Windows.UI.Xaml.*` 全部命名空间 | `Microsoft.UI.Xaml.*` |
| `Windows.UI.Colors` | `Microsoft.UI.Colors` |
| `CoreDispatcher` / `Dispatcher.RunAsync` | `DispatcherQueue.TryEnqueue` |
| `MessageDialog`（`Windows.UI.Popups`） | `ContentDialog` |
| `Window.Current` | `App.MainWindow`（本项目在 `App` 上声明的静态属性） |
| `ApplicationView` / `CoreWindow` | `AppWindow` |
| `CoreApplicationViewTitleBar` | `AppWindowTitleBar` |
| 任何 `*GetForCurrentView()` | 对应的 `AppWindow` 属性或 `XamlRoot` |
| `IBackgroundTask` | Windows App SDK 的 AppLifecycle 激活模型 |

窗口与线程的替换细节：

| UWP | WinUI 3 |
|---|---|
| `ApplicationView.TryResizeView()` | `AppWindow.Resize()` |
| `AppWindow.TryCreateAsync()` | `AppWindow.Create()` |
| `CoreDispatcher.RunAsync(priority, cb)` | `DispatcherQueue.TryEnqueue(priority, cb)` |
| `Dispatcher.HasThreadAccess` | `DispatcherQueue.HasThreadAccess` |
| `DisplayInformation.GetForCurrentView()` | `GetDpiForWindow()` 或 `XamlRoot.RasterizationScale` |
| `SystemNavigationManager.GetForCurrentView()` | 直接在 `NavigationView` 里处理返回 |

## 二、运行时才会炸的坑

### `ContentDialog` 必须设置 `XamlRoot`

```csharp
// 错：运行期抛 InvalidOperationException
var dialog = new ContentDialog { Title = "确认", Content = "继续吗？" };
await dialog.ShowAsync();

// 对
var dialog = new ContentDialog
{
    Title = "确认",
    Content = "继续吗？",
    PrimaryButtonText = "是",
    CloseButtonText = "否",
    XamlRoot = this.Content.XamlRoot,   // 必须
};
```

### `ContentDialog` 默认内容滚动器不能依赖

WinUI 当前默认模板里的内部 `ContentScrollViewer` 明确设置了 `VerticalScrollBarVisibility="Disabled"`。如果配置表单高度超过窗口，内容会被直接裁切，不会自动出现滚动条。业务内容必须自行包一层 `ScrollViewer`，例如：

```csharp
var contentScroll = new ScrollViewer
{
    Content = content,
    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    VerticalScrollMode = ScrollMode.Enabled,
    MaxHeight = Math.Clamp(xamlRoot.Size.Height - 200, 160, 520),
};

var dialog = new ContentDialog
{
    XamlRoot = xamlRoot,
    Content = contentScroll,
};
```

窗口可在对话框打开期间缩放，因此 `MaxHeight` 应订阅 `XamlRoot.Changed` 更新，并在关闭对话框后解除订阅。

错误提示和操作区域不要放进表单滚动区：把 `ScrollViewer` 与固定错误行放进同一个两行 `Grid`，滚动区使用 `*` 行、错误行使用 `Auto`，可以保证用户无论在表单哪个位置提交，都能看到校验结果。

### 文件选择器必须先绑定窗口句柄

```csharp
// 错：直接 new 出来就调用，运行期抛异常
var picker = new FileOpenPicker();
var file = await picker.PickSingleFileAsync();

// 对
var picker = new FileOpenPicker();
var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
picker.FileTypeFilter.Add(".txt");
var file = await picker.PickSingleFileAsync();
```

### 不要把 UI 线程当作有 ASTA 保护

UWP 有 ASTA 重入保护，WinUI 3 用的是标准 STA，**没有**这层保护。`async` 期间消息泵会让重入成为可能，涉及共享状态时要自己加保护。

### 绑定路径写错不会编译报错

XAML 绑定路径错误是静默失败——界面空白且没有任何异常。改完绑定必须实际启动并观察，或直接用 `x:Bind`（编译期检查）。

### 主窗口使用系统标题栏，不要恢复自定义标题栏

主窗口的稳定基线是**标准系统标题栏**：`MainWindow.xaml` 不再放 `TitleBar` 控件，code-behind 不设置 `ExtendsContentIntoTitleBar`、不调用 `SetTitleBar`，也不写 `AppWindowTitleBar.PreferredTheme` 或 caption 按钮颜色。导航折叠使用 `NavigationView` 内置按钮。

`FrameworkElement.ActualTheme` 只控制 XAML 内容，不会自动重绘 DWM 管理的非客户区。主窗口必须通过 `WindowInterop.SetTitleBarDarkMode` 调用 `DWMWA_USE_IMMERSIVE_DARK_MODE` 同步系统标题栏，并在低优先级 UI 队列中按实际亮暗值幂等执行；不要用这个需求作为恢复 `AppWindowTitleBar` 或自定义标题栏的理由。

2026-12-04 的 WER 转储显示，自定义标题栏在窗口移动/DPI/主题变化组合下会进入 `CWindowChrome::UpdateBridgeWindowSizePosition → InputNonClientPointerSource::RunMoveSizeLoop → uxtheme` 的原生重入链，最终以 `0x80070578` 触发 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`。继续在 `PreferredTheme`、按钮颜色或 `SetTitleBar` 上打补丁无法覆盖移动链路；不要再把这条路径加回来。

窗口仍使用 `MicaBackdrop`，系统关闭按钮与 `Alt+F4` 仍通过 `AppWindow.Closing` 隐藏到托盘；真正退出只走托盘菜单。从托盘唤回时保留 `ClearCaptionButtonHover`，该清理对标准标题栏无副作用。

### 不要自定义 `Expander` 的模板或操作模板内部元素

切换页曾把 `ToggleSwitch` 通过 `Tag` 注入自定义 `Expander` 模板，并在标题上覆盖 `ContentControl`，再用代码修改内容 `Border.Height`。该组合会在 WinUI 3.3 触发 `Microsoft.UI.Xaml.dll` 的 `0xC000027B`：日志可能先出现 `MeasureOverride` 的 `ArgumentException`，也可能直接以 `E_INVALIDARG`（`0x80070578`）fail-fast。

`Expander` 使用内置默认模板，只通过 `Background`、`BorderBrush`、`CornerRadius`、`Padding` 等样式属性调整外观。交互控件放在 `Header` 的独立列，不要通过 `Tag` 注入模板，也不要访问模板内部元素或修改内容 `Border.Height`。下方分组通过 `SwitchGroupsHost` 的原生 `RepositionThemeTransition` 平滑跟随；不要手写 Expander 自身高度 `Storyboard` 或套裁切宿主，避免与原生内容滑动、原生 Composition Clip 并行造成延迟或闪烁。

## 三、异步规则

- 禁止 `ConfigureAwait(false)` 出现在 ViewModel：异常会在错误的同步上下文里被静默吞掉，表现为「数据不显示但没有任何错误」
- 禁止 fire-and-forget：不许出现未被 `await` 也未被显式处理的 `async` 调用
- `async void` 仅允许用于事件处理器，且内部必须全包 `try/catch`
- 回到 UI 线程统一用 `DispatcherQueue.TryEnqueue`

## 四、可访问性（不是可选项）

每个可交互控件都必须有稳定标识，否则界面自动化无法定位：

```xml
<Button
    AutomationProperties.AutomationId="SaveButton"
    AutomationProperties.Name="保存"
    Content="保存"
    Command="{x:Bind ViewModel.SaveCommand}" />
```

`AutomationId` 用英文 PascalCase 且保持稳定（改名等于让既有自检脚本失效）；`Name` 用中文，面向读屏软件。

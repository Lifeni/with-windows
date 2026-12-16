using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WithWindows.Core.Notices;

namespace WithWindows.Controls;

/// <summary>
/// 设置页的第三方许可浏览弹窗。目录只包含运行时组件；许可原文按需展开读取，
/// 避免在主窗口启动时访问文件系统。
/// </summary>
public static class ThirdPartyNoticesDialog
{
    private const string NoticeFolder = "Assets\\Notices";
    private const string LicenseFolder = "Licenses";

    public static async Task ShowAsync(XamlRoot xamlRoot)
    {
        try
        {
            string noticeRoot = Path.Combine(AppContext.BaseDirectory, NoticeFolder);
            string catalogPath = Path.Combine(noticeRoot, "third-party-notices.json");
            string licenseRoot = Path.Combine(noticeRoot, LicenseFolder);
            ThirdPartyNoticeCatalog catalog =
                ThirdPartyNoticeCatalog.Load(catalogPath, licenseRoot);

            Scene scene = BuildScene(catalog, licenseRoot, noticeRoot, xamlRoot);
            var dialog = new ContentDialog
            {
                XamlRoot = xamlRoot,
                Title = "开源与第三方组件",
                Content = scene.Scroll,
                CloseButtonText = "关闭",
                DefaultButton = ContentDialogButton.Close,
            };
            AutomationProperties.SetAutomationId(dialog, "ThirdPartyNoticesDialog");
            void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
                => scene.Resize();

            xamlRoot.Changed += OnXamlRootChanged;
            try
            {
                await App.ShowDialogAsync(dialog);
            }
            finally
            {
                xamlRoot.Changed -= OnXamlRootChanged;
            }
        }
        catch (Exception ex)
        {
            App.Host?.Log.Error($"读取开源与第三方组件信息失败：{ex.Message}");
            await ShowErrorAsync(xamlRoot, ex.Message);
        }
    }

    private static Scene BuildScene(
        ThirdPartyNoticeCatalog catalog,
        string licenseRoot,
        string noticeRoot,
        XamlRoot xamlRoot)
    {
        // ContentDialog 的默认宽度上限约 548 DIP，不能按主窗口宽度铺满；
        // 留出对话框内边距后，内容区最大按 480 DIP 计算，避免右侧被裁切。
        double contentWidth = Math.Clamp(xamlRoot.Size.Width - 320, 340, 480);
        double layoutWidth = contentWidth - 24;
        double currentLayoutWidth = layoutWidth;
        var resizeActions = new List<Action<double>>
        {
            width => currentLayoutWidth = width,
        };
        var panel = new StackPanel
        {
            Width = layoutWidth,
            Spacing = 8,
        };
        resizeActions.Add(width => panel.Width = width);

        var intro = new StackPanel
        {
            Width = layoutWidth - 8,
            Spacing = 2,
        };
        resizeActions.Add(width => intro.Width = Math.Max(0, width - 8));
        foreach (string line in new[]
        {
            "With Windows 以 MIT 许可证发布。",
            "以下列出随应用分发的第三方组件。",
            "构建和测试依赖不随应用分发。",
        })
        {
            intro.Children.Add(new TextBlock
            {
                Text = line,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            });
        }
        panel.Children.Add(intro);

        foreach (IGrouping<string, ThirdPartyComponent> group in
            catalog.OrderedComponents.GroupBy(component => component.Group))
        {
            panel.Children.Add(new TextBlock
            {
                Text = ThirdPartyNoticeCatalog.GroupDisplayName(group.Key),
                Margin = new Thickness(0, 12, 0, 0),
                Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            });

            foreach (ThirdPartyComponent component in group)
                panel.Children.Add(
                    BuildComponentExpander(
                        component,
                        licenseRoot,
                        layoutWidth,
                        resizeActions,
                        () => currentLayoutWidth));
        }

        var fullNoticeText = CreateSelectableText(layoutWidth - 64);
        resizeActions.Add(width =>
            fullNoticeText.MaxWidth = Math.Max(240, width - 64));
        AutomationProperties.SetAutomationId(fullNoticeText, "ThirdPartyNoticesFullText");
        AutomationProperties.SetName(fullNoticeText, "完整第三方声明");
        var fullNoticeView = CreateReadOnlyTextView(fullNoticeText);
        fullNoticeView.Visibility = Visibility.Collapsed;

        var fullNoticeButton = new Button
        {
            Content = "查看完整第三方声明",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(0, 4, 0, 4),
        };
        AutomationProperties.SetAutomationId(fullNoticeButton, "ThirdPartyNoticesFullTextButton");
        fullNoticeButton.Click += (_, _) =>
        {
            try
            {
                if (fullNoticeView.Visibility == Visibility.Visible)
                {
                    fullNoticeView.Visibility = Visibility.Collapsed;
                    fullNoticeButton.Content = "查看完整第三方声明";
                    return;
                }

                string path = Path.Combine(
                    AppContext.BaseDirectory,
                    "Assets",
                    "THIRD_PARTY_NOTICES.txt");
                fullNoticeText.Text = File.ReadAllText(path);
                fullNoticeView.Visibility = Visibility.Visible;
                fullNoticeButton.Content = "收起完整第三方声明";
            }
            catch (Exception ex)
            {
                App.Host?.Log.Error($"读取完整第三方声明失败：{ex.Message}");
                fullNoticeText.Text = $"无法读取完整声明：{ex.Message}";
                fullNoticeView.Visibility = Visibility.Visible;
                fullNoticeButton.Content = "收起完整第三方声明";
            }
        };

        panel.Children.Add(fullNoticeButton);
        panel.Children.Add(fullNoticeView);

        var scroll = new ScrollViewer
        {
            Content = panel,
            MaxHeight = Math.Clamp(xamlRoot.Size.Height - 200, 240, 600),
            Padding = new Thickness(0, 0, 16, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Enabled,
            IsTabStop = false,
        };
        AutomationProperties.SetAutomationId(scroll, "ThirdPartyNoticesScroll");
        return new Scene(
            scroll,
            () =>
            {
                double width = Math.Clamp(
                    xamlRoot.Size.Width - 320,
                    340,
                    480) - 24;
                foreach (Action<double> resize in resizeActions)
                    resize(width);
                scroll.MaxHeight = Math.Clamp(
                    xamlRoot.Size.Height - 200,
                    240,
                    600);
            });
    }

    private static Expander BuildComponentExpander(
        ThirdPartyComponent component,
        string licenseRoot,
        double contentWidth,
        List<Action<double>> resizeActions,
        Func<double> currentLayoutWidth)
    {
        var header = new StackPanel
        {
            Width = Math.Max(260, contentWidth - 56),
            Spacing = 3,
            Padding = new Thickness(0, 8, 0, 8),
        };
        var title = new TextBlock
        {
            Text = component.Name,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        };
        header.Children.Add(title);
        var summaryRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
        };
        var summary = new TextBlock
        {
            Text = SummaryText(component),
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap,
        };
        summaryRow.Children.Add(summary);
        var chevron = new FontIcon
        {
            Glyph = "\uE70D",
            FontSize = 10,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
        };
        summaryRow.Children.Add(chevron);
        header.Children.Add(summaryRow);

        var expander = new Expander
        {
            Header = header,
            Width = contentWidth - 8,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsExpanded = false,
            Style = (Style)Application.Current.Resources["CardExpanderStyle"],
        };
        resizeActions.Add(width =>
        {
            header.Width = Math.Max(260, width - 56);
            expander.Width = Math.Max(0, width - 8);
        });
        expander.Expanding += (_, _) => chevron.RenderTransform = new RotateTransform { Angle = 180 };
        expander.Collapsed += (_, _) => chevron.RenderTransform = new RotateTransform { Angle = 0 };
        AutomationProperties.SetAutomationId(expander, "ThirdPartyNotice_" + component.Id);
        AutomationProperties.SetName(
            expander,
            $"{component.Name} {DisplayVersion(component)}，{component.License}");

        expander.Expanding += (_, _) =>
        {
            if (expander.Content is not null)
                return;

            var content = new StackPanel { Spacing = 8 };
            content.Children.Add(new TextBlock
            {
                Text = component.Copyright,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                TextWrapping = TextWrapping.Wrap,
            });

            if (component.Homepage is { Length: > 0 } homepage)
            {
                var link = new HyperlinkButton
                {
                    Content = homepage,
                    Padding = new Thickness(0),
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                AutomationProperties.SetName(link, $"{component.Name} 的项目主页");
                link.Click += (_, _) => OpenUrl(homepage);
                content.Children.Add(link);
            }

            if (component.LicenseFile is not { Length: > 0 })
            {
                content.Children.Add(new TextBlock
                {
                    Text = "该组件没有单独的离线许可文本。",
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                    TextWrapping = TextWrapping.Wrap,
                });
            }
            else
            {
                try
                {
                    var textBlock = CreateSelectableText(
                        currentLayoutWidth() - 64);
                    resizeActions.Add(width =>
                        textBlock.MaxWidth = Math.Max(240, width - 64));
                    textBlock.Text = ThirdPartyNoticeCatalog.ReadLicenseText(component, licenseRoot);
                    AutomationProperties.SetAutomationId(
                        textBlock,
                        "ThirdPartyNoticeText_" + component.Id);
                    AutomationProperties.SetName(
                        textBlock,
                        $"{component.Name} 的许可文本");
                    content.Children.Add(CreateReadOnlyTextView(textBlock));
                }
                catch (Exception ex)
                {
                    App.Host?.Log.Error(
                        $"读取 {component.Name} 的许可文本失败：{ex.Message}");
                    content.Children.Add(new TextBlock
                    {
                        Text = $"无法读取许可文本：{ex.Message}",
                        Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                        TextWrapping = TextWrapping.Wrap,
                    });
                }
            }

            expander.Content = content;
        };

        return expander;
    }

    private static string SummaryText(ThirdPartyComponent component)
        => $"版本 {DisplayVersion(component)} · {component.License}";

    private static TextBlock CreateSelectableText(double maxWidth)
        => new()
        {
            MaxWidth = Math.Max(240, maxWidth),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        };

    private static ScrollViewer CreateReadOnlyTextView(TextBlock textBlock)
        => new()
        {
            Content = textBlock,
            MinHeight = 120,
            MaxHeight = 320,
            Padding = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Enabled,
        };

    private static string DisplayVersion(ThirdPartyComponent component)
    {
        if (component.Group == ThirdPartyNoticeCatalog.ApplicationGroup)
        {
            Version? version = typeof(ThirdPartyNoticesDialog).Assembly.GetName().Version;
            return version is null
                ? component.Version
                : $"{version.Major}.{version.Minor}.{version.Build}";
        }

        return component.Id == "dotnet-runtime"
            ? Environment.Version.ToString()
            : component.Version;
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.Host?.Log.Error($"打开许可链接失败（{url}）：{ex.Message}");
        }
    }

    private static async Task ShowErrorAsync(XamlRoot xamlRoot, string message)
    {
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = xamlRoot,
                Title = "无法读取开源组件信息",
                Content = $"许可信息暂时不可用。\n\n{message}",
                CloseButtonText = "关闭",
            };
            AutomationProperties.SetAutomationId(dialog, "ThirdPartyNoticesErrorDialog");
            await App.ShowDialogAsync(dialog);
        }
        catch (Exception ex)
        {
            App.Host?.Log.Error($"显示许可错误提示失败：{ex.Message}");
        }
    }

    private sealed record Scene(ScrollViewer Scroll, Action Resize);
}

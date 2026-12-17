using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using WithWindows.Core.Timers;

namespace WithWindows.Controls;

/// <summary>添加定时任务对话框的结果：预设动作与延迟分钟数。</summary>
public readonly record struct QuickTimerDraft(
    QuickTimerAction Action,
    int DelayMinutes);

/// <summary>添加定时任务对话框；动作与延迟使用单选式快捷按钮，自定义分钟数使用数字输入框。</summary>
public static class QuickTimerEditorDialog
{
    public static async Task<QuickTimerDraft?> ShowAsync(XamlRoot xamlRoot)
    {
        ArgumentNullException.ThrowIfNull(xamlRoot);

        Brush secondaryBrush =
            (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        Brush criticalBrush =
            (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];

        ToggleButton shutdownButton = CreateActionButton(
            QuickTimerAction.Shutdown,
            "\uE7E8",
            "关机",
            "QuickTimerActionShutdownButton");
        ToggleButton restartButton = CreateActionButton(
            QuickTimerAction.Restart,
            "\uF305",
            "重启",
            "QuickTimerActionRestartButton");
        ToggleButton lockButton = CreateActionButton(
            QuickTimerAction.Lock,
            "\uE72E",
            "锁屏",
            "QuickTimerActionLockButton");
        var actionGrid = new Grid { ColumnSpacing = 8 };
        for (int index = 0; index < 3; index++)
        {
            actionGrid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star),
                });
        }

        AddToGrid(actionGrid, shutdownButton, column: 0);
        AddToGrid(actionGrid, restartButton, column: 1);
        AddToGrid(actionGrid, lockButton, column: 2);

        ToggleButton delay5Button = CreateDelayButton(
            "5 分钟",
            "5",
            "QuickTimerDelay5Button");
        ToggleButton delay10Button = CreateDelayButton(
            "10 分钟",
            "10",
            "QuickTimerDelay10Button");
        ToggleButton delay15Button = CreateDelayButton(
            "15 分钟",
            "15",
            "QuickTimerDelay15Button");
        ToggleButton delay30Button = CreateDelayButton(
            "30 分钟",
            "30",
            "QuickTimerDelay30Button");
        ToggleButton delay60Button = CreateDelayButton(
            "1 小时",
            "60",
            "QuickTimerDelay60Button");
        ToggleButton delay120Button = CreateDelayButton(
            "2 小时",
            "120",
            "QuickTimerDelay120Button");
        ToggleButton customDelayButton = CreateDelayButton(
            "自定义…",
            "custom",
            "QuickTimerDelayCustomButton");

        var delayGrid = new Grid
        {
            ColumnSpacing = 8,
            RowSpacing = 8,
        };
        for (int column = 0; column < 4; column++)
        {
            delayGrid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star),
                });
        }

        delayGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        delayGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddToGrid(delayGrid, delay5Button, row: 0, column: 0);
        AddToGrid(delayGrid, delay10Button, row: 0, column: 1);
        AddToGrid(delayGrid, delay15Button, row: 0, column: 2);
        AddToGrid(delayGrid, delay30Button, row: 0, column: 3);
        AddToGrid(delayGrid, delay60Button, row: 1, column: 0);
        AddToGrid(delayGrid, delay120Button, row: 1, column: 1);
        AddToGrid(delayGrid, customDelayButton, row: 1, column: 2, columnSpan: 2);

        var customBox = new NumberBox
        {
            Width = 160,
            Height = 40,
            MinWidth = 0,
            Minimum = QuickTimerPolicy.MinimumDelayMinutes,
            Maximum = QuickTimerPolicy.MaximumDelayMinutes,
            SmallChange = 5,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            PlaceholderText = "分钟",
            Value = 30,
        };
        AutomationProperties.SetAutomationId(customBox, "QuickTimerCustomMinutesBox");
        AutomationProperties.SetName(customBox, "自定义分钟数");

        var customInputRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        customInputRow.Children.Add(customBox);
        customInputRow.Children.Add(new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = secondaryBrush,
            Text = "分钟",
        });

        var customSection = new StackPanel
        {
            Spacing = 6,
            Visibility = Visibility.Collapsed,
        };
        customSection.Children.Add(CreateSectionLabel(
            "自定义分钟数（1 至 1440）",
            secondaryBrush));
        customSection.Children.Add(customInputRow);
        customSection.Transitions.Add(new EntranceThemeTransition());

        var previewText = new TextBlock
        {
            Foreground = secondaryBrush,
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetAutomationId(previewText, "QuickTimerPreview");
        AutomationProperties.SetLiveSetting(previewText, AutomationLiveSetting.Polite);

        var schedulerHint = new TextBlock
        {
            FontSize = 12,
            Foreground = secondaryBrush,
            Text = "任务会注册到 Windows 任务计划程序；应用退出后仍会执行，也可在其他应用中修改。",
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetAutomationId(schedulerHint, "QuickTimerSchedulerHint");

        var form = new StackPanel { Spacing = 12 };
        form.ChildrenTransitions.Add(
            new EntranceThemeTransition
            {
                IsStaggeringEnabled = false,
            });
        form.Children.Add(CreateSectionLabel("执行动作", secondaryBrush));
        form.Children.Add(actionGrid);
        form.Children.Add(CreateSectionLabel("延迟时间", secondaryBrush));
        form.Children.Add(delayGrid);
        form.Children.Add(customSection);
        form.Children.Add(previewText);
        form.Children.Add(schedulerHint);

        var validation = new TextBlock
        {
            Foreground = criticalBrush,
            Margin = new Thickness(0, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetAutomationId(validation, "QuickTimerEditorValidation");
        AutomationProperties.SetLiveSetting(validation, AutomationLiveSetting.Polite);

        var scroll = new ScrollViewer
        {
            Content = form,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Enabled,
            IsTabStop = false,
        };
        AutomationProperties.SetAutomationId(scroll, "QuickTimerEditorScroll");

        var content = new Grid();
        content.RowDefinitions.Add(
            new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.Children.Add(scroll);
        Grid.SetRow(validation, 1);
        content.Children.Add(validation);

        void UpdateContentHeight()
        {
            scroll.MaxHeight = Math.Clamp(
                xamlRoot.Size.Height - 240,
                min: 240,
                max: 520);
            content.Width = Math.Clamp(
                xamlRoot.Size.Width - 280,
                min: 420,
                max: 520);
        }

        void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
            => UpdateContentHeight();

        UpdateContentHeight();

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = "添加定时任务",
            Content = content,
            PrimaryButtonText = "添加",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 600d;
        AutomationProperties.SetAutomationId(dialog, "QuickTimerEditorDialog");

        QuickTimerAction selectedAction = QuickTimerAction.Shutdown;
        string selectedDelay = "30";
        QuickTimerDraft? result = null;

        ToggleButton[] delayButtons =
        [
            delay5Button,
            delay10Button,
            delay15Button,
            delay30Button,
            delay60Button,
            delay120Button,
            customDelayButton,
        ];

        void ApplySelection()
        {
            shutdownButton.IsChecked = selectedAction == QuickTimerAction.Shutdown;
            restartButton.IsChecked = selectedAction == QuickTimerAction.Restart;
            lockButton.IsChecked = selectedAction == QuickTimerAction.Lock;
            foreach (ToggleButton button in delayButtons)
            {
                button.IsChecked = string.Equals(
                    button.Tag as string,
                    selectedDelay,
                    StringComparison.Ordinal);
            }

            customSection.Visibility = selectedDelay == "custom"
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        int? ResolveDelayMinutes()
        {
            if (selectedDelay == "custom")
            {
                double value = customBox.Value;
                if (double.IsNaN(value)
                    || double.IsInfinity(value)
                    || value != Math.Truncate(value)
                    || value < QuickTimerPolicy.MinimumDelayMinutes
                    || value > QuickTimerPolicy.MaximumDelayMinutes)
                {
                    return null;
                }

                return (int)value;
            }

            if (!int.TryParse(selectedDelay, out int minutes))
                return null;

            return minutes is >= QuickTimerPolicy.MinimumDelayMinutes
                and <= QuickTimerPolicy.MaximumDelayMinutes
                ? minutes
                : null;
        }

        void UpdatePreview()
        {
            if (ResolveDelayMinutes() is not int minutes)
            {
                previewText.Text = "请输入 1 至 1440 之间的整数分钟数后查看执行时间。";
                validation.Text = "自定义分钟数必须是 1 至 1440 之间的整数。";
                validation.Visibility = Visibility.Visible;
                dialog.IsPrimaryButtonEnabled = false;
                return;
            }

            validation.Visibility = Visibility.Collapsed;
            dialog.IsPrimaryButtonEnabled = true;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            previewText.Text = QuickTimerDisplayFormatter.PreviewText(
                selectedAction,
                now.AddMinutes(minutes),
                now);
        }

        shutdownButton.Click += (_, _) =>
        {
            selectedAction = QuickTimerAction.Shutdown;
            ApplySelection();
            UpdatePreview();
        };
        restartButton.Click += (_, _) =>
        {
            selectedAction = QuickTimerAction.Restart;
            ApplySelection();
            UpdatePreview();
        };
        lockButton.Click += (_, _) =>
        {
            selectedAction = QuickTimerAction.Lock;
            ApplySelection();
            UpdatePreview();
        };
        foreach (ToggleButton button in delayButtons)
        {
            ToggleButton current = button;
            current.Click += (_, _) =>
            {
                selectedDelay = current.Tag as string ?? "30";
                ApplySelection();
                UpdatePreview();
            };
        }

        customBox.ValueChanged += (_, _) =>
        {
            if (selectedDelay == "custom")
                UpdatePreview();
        };

        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (ResolveDelayMinutes() is not int minutes)
            {
                args.Cancel = true;
                UpdatePreview();
                return;
            }

            result = new QuickTimerDraft(selectedAction, minutes);
        };

        ApplySelection();
        UpdatePreview();

        ContentDialogResult shown;
        try
        {
            xamlRoot.Changed += OnXamlRootChanged;
            shown = await App.ShowDialogAsync(dialog);
        }
        finally
        {
            xamlRoot.Changed -= OnXamlRootChanged;
        }

        return shown == ContentDialogResult.Primary ? result : null;
    }

    private static ToggleButton CreateActionButton(
        QuickTimerAction action,
        string glyph,
        string text,
        string automationId)
    {
        var button = new ToggleButton
        {
            Height = 40,
            MinWidth = 0,
            Padding = new Thickness(8, 0, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Tag = action,
        };
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        content.Children.Add(new FontIcon
        {
            FontSize = 16,
            Glyph = glyph,
        });
        content.Children.Add(new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Text = text,
        });
        button.Content = content;
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, text);
        return button;
    }

    private static ToggleButton CreateDelayButton(
        string text,
        string tag,
        string automationId)
    {
        var button = new ToggleButton
        {
            Content = text,
            Height = 36,
            MinWidth = 0,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Tag = tag,
        };
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, text);
        return button;
    }

    private static TextBlock CreateSectionLabel(string text, Brush brush) => new()
    {
        FontSize = 12,
        Foreground = brush,
        Text = text,
    };

    private static void AddToGrid(
        Grid grid,
        FrameworkElement element,
        int row = 0,
        int column = 0,
        int columnSpan = 1)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, columnSpan);
        grid.Children.Add(element);
    }
}

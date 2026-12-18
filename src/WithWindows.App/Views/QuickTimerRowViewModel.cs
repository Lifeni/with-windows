using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using WithWindows.Core.Timers;

namespace WithWindows.Views;

/// <summary>定时任务列表中一行的展示数据。</summary>
public sealed class QuickTimerRowViewModel
{
    public QuickTimerRowViewModel(QuickTimerTask task, DateTimeOffset now)
    {
        Id = task.Id;
        Title = QuickTimerDisplayFormatter.TitleText(task);
        Glyph = task.Action switch
        {
            QuickTimerAction.Shutdown => "\uE7E8",
            QuickTimerAction.Restart => "\uF305",
            QuickTimerAction.Lock => "\uE72E",
            _ => "\uE917",
        };
        TimeText = QuickTimerDisplayFormatter.ListTimeText(task, now);
        StatusText = QuickTimerDisplayFormatter.StatusText(task.Status);
        StatusForeground = ResolveStatusForeground(task.Status);
        ErrorText = task.ErrorMessage ?? "";
        ErrorVisibility = string.IsNullOrWhiteSpace(task.ErrorMessage)
            ? Visibility.Collapsed
            : Visibility.Visible;
        CancelVisibility = task.Status is QuickTimerStatus.Pending
            or QuickTimerStatus.Disabled
            or QuickTimerStatus.Unsupported
            ? Visibility.Visible
            : Visibility.Collapsed;
        DeleteVisibility = task.Status is QuickTimerStatus.Completed
            or QuickTimerStatus.Failed
            or QuickTimerStatus.Missed
            ? Visibility.Visible
            : Visibility.Collapsed;
        RepeatVisibility = QuickTimerPolicy.CanRepeat(task)
            ? Visibility.Visible
            : Visibility.Collapsed;
        AutomationId = $"QuickTimerListItem_{task.Id}";
        CancelAutomationId = $"QuickTimerCancel_{task.Id}";
        RepeatAutomationId = $"QuickTimerRepeat_{task.Id}";
        DeleteAutomationId = $"QuickTimerDelete_{task.Id}";
        AccessibleName =
            $"定时任务：{Title}，{TimeText}，{StatusText}";
        CancelAutomationName = $"取消定时：{Title}，{TimeText}";
        RepeatAutomationName = $"重复执行：{Title}，{TimeText}";
        DeleteAutomationName = $"删除定时记录：{Title}，{TimeText}";
    }

    public string Id { get; }
    public string Title { get; }
    public string Glyph { get; }
    public string TimeText { get; }
    public string StatusText { get; }
    public Brush StatusForeground { get; }
    public string ErrorText { get; }
    public Visibility ErrorVisibility { get; }
    public Visibility CancelVisibility { get; }
    public Visibility RepeatVisibility { get; }
    public Visibility DeleteVisibility { get; }
    public string AutomationId { get; }
    public string CancelAutomationId { get; }
    public string RepeatAutomationId { get; }
    public string DeleteAutomationId { get; }
    public string AccessibleName { get; }
    public string CancelAutomationName { get; }
    public string RepeatAutomationName { get; }
    public string DeleteAutomationName { get; }

    private static Brush ResolveStatusForeground(QuickTimerStatus status)
    {
        string key = status switch
        {
            QuickTimerStatus.Executing => "AccentTextFillColorPrimaryBrush",
            QuickTimerStatus.Completed => "SystemFillColorSuccessBrush",
            QuickTimerStatus.Failed => "SystemFillColorCriticalBrush",
            QuickTimerStatus.Missed or QuickTimerStatus.Unsupported =>
                "SystemFillColorCautionBrush",
            _ => "TextFillColorSecondaryBrush",
        };
        return (Brush)Application.Current.Resources[key];
    }

    public override string ToString() => Title;
}

using System;
using Microsoft.UI.Xaml;
using WithWindows.Core.Timers;

namespace WithWindows.Views;

/// <summary>定时任务列表中一行的展示数据。</summary>
public sealed class QuickTimerRowViewModel
{
    public QuickTimerRowViewModel(QuickTimerTask task, DateTimeOffset now)
    {
        Id = task.Id;
        Title = QuickTimerDisplayFormatter.ActionText(task.Action);
        Glyph = task.Action switch
        {
            QuickTimerAction.Shutdown => "\uE7E8",
            QuickTimerAction.Restart => "\uF305",
            QuickTimerAction.Lock => "\uE72E",
            _ => "\uE917",
        };
        DetailText = QuickTimerDisplayFormatter.ListDetailText(task, now);
        ErrorText = task.ErrorMessage ?? "";
        ErrorVisibility = string.IsNullOrWhiteSpace(task.ErrorMessage)
            ? Visibility.Collapsed
            : Visibility.Visible;
        ScheduledText = QuickTimerDisplayFormatter.ScheduledText(task.ScheduledAt, now);
        CancelVisibility = task.Status is QuickTimerStatus.Pending
            or QuickTimerStatus.Disabled
            or QuickTimerStatus.Unsupported
            ? Visibility.Visible
            : Visibility.Collapsed;
        AutomationId = $"QuickTimerListItem_{task.Id}";
        CancelAutomationId = $"QuickTimerCancel_{task.Id}";
        AccessibleName =
            $"定时任务：{Title} {ScheduledText}（{QuickTimerDisplayFormatter.StatusText(task.Status)}）";
        CancelAutomationName = $"取消定时：{Title} {ScheduledText}";
    }

    public string Id { get; }
    public string Title { get; }
    public string Glyph { get; }
    public string DetailText { get; }
    public string ErrorText { get; }
    public Visibility ErrorVisibility { get; }
    public string ScheduledText { get; }
    public Visibility CancelVisibility { get; }
    public string AutomationId { get; }
    public string CancelAutomationId { get; }
    public string AccessibleName { get; }
    public string CancelAutomationName { get; }

    public override string ToString() => Title;
}

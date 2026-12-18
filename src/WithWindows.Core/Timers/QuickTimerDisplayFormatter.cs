namespace WithWindows.Core.Timers;

/// <summary>定时任务在页面、预览与托盘菜单中共用的中文文案。</summary>
public static class QuickTimerDisplayFormatter
{
    public static string ActionText(QuickTimerAction action)
        => action switch
        {
            QuickTimerAction.Shutdown => "关机",
            QuickTimerAction.Restart => "重启",
            QuickTimerAction.Lock => "锁屏",
            QuickTimerAction.Custom => "自定义",
            _ => "未知动作",
        };

    public static string StatusText(QuickTimerStatus status)
        => status switch
        {
            QuickTimerStatus.Pending => "待执行",
            QuickTimerStatus.Executing => "执行中",
            QuickTimerStatus.Completed => "已完成",
            QuickTimerStatus.Failed => "失败",
            QuickTimerStatus.Cancelled => "已取消",
            QuickTimerStatus.Missed => "已错过",
            QuickTimerStatus.Disabled => "已停用",
            QuickTimerStatus.Unsupported => "外部修改",
            _ => "未知",
        };

    /// <summary>本地时间文案：今天 / 明天 / 昨天 / 具体日期，后接 24 小时制时间。</summary>
    public static string ScheduledText(
        DateTimeOffset scheduledAt,
        DateTimeOffset now)
    {
        DateTimeOffset local = scheduledAt.ToLocalTime();
        DateTimeOffset localNow = now.ToLocalTime();
        string date = (local.Date - localNow.Date).Days switch
        {
            0 => "今天",
            1 => "明天",
            -1 => "昨天",
            _ => local.Year == localNow.Year
                ? $"{local.Month} 月 {local.Day} 日"
                : $"{local.Year} 年 {local.Month} 月 {local.Day} 日",
        };
        return $"{date} {local:HH:mm}";
    }

    /// <summary>列表时间文案：待执行 / 已停用 / 外部修改使用预计时间，已完成使用实际运行时间，执行中 / 失败 / 错过保留原定时间。</summary>
    public static string ListTimeText(QuickTimerTask task, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Status switch
        {
            QuickTimerStatus.Completed =>
                $"已于{ScheduledText(task.FinishedAt ?? task.ScheduledAt, now)} 执行",
            QuickTimerStatus.Executing =>
                $"原定{ScheduledText(task.ScheduledAt, now)} 执行",
            QuickTimerStatus.Failed
                or QuickTimerStatus.Missed
                or QuickTimerStatus.Cancelled =>
                $"原定{ScheduledText(task.ScheduledAt, now)} 执行",
            _ => $"预计{ScheduledText(task.ScheduledAt, now)} 执行",
        };
    }

    /// <summary>任务列表标题：配置的延迟与执行动作，例如“30 分钟后执行关机”。</summary>
    public static string TitleText(QuickTimerTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        string action = task.Action == QuickTimerAction.Custom
            ? "自定义动作"
            : ActionText(task.Action);
        return $"{DelayText(QuickTimerPolicy.GetConfiguredDelayMinutes(task))}执行{action}";
    }

    public static string TrayText(QuickTimerTask task, DateTimeOffset now)
        => $"{ActionText(task.Action)}・{ScheduledText(task.ScheduledAt, now)}";

    public static string PreviewText(
        QuickTimerAction action,
        DateTimeOffset scheduledAt,
        DateTimeOffset now)
        => $"将在{ScheduledText(scheduledAt, now)} 执行{ActionText(action)}（{DelayText(scheduledAt, now)}）";

    public static string DelayText(
        DateTimeOffset scheduledAt,
        DateTimeOffset now)
    {
        double rawMinutes = (scheduledAt - now).TotalMinutes;
        int minutes = rawMinutes <= 1
            ? 1
            : rawMinutes >= int.MaxValue
                ? int.MaxValue
                : (int)Math.Ceiling(rawMinutes);
        return DelayText(minutes);
    }

    public static string DelayText(int minutes)
    {
        minutes = Math.Max(1, minutes);
        if (minutes < 60)
            return $"{minutes} 分钟后";

        int hours = minutes / 60;
        int rest = minutes % 60;
        return rest == 0
            ? $"{hours} 小时后"
            : $"{hours} 小时 {rest} 分钟后";
    }
}

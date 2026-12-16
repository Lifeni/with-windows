namespace WithWindows.Core.Scheduling;

/// <summary>
/// 合并脚本编辑弹窗的可编辑字段与实时任务状态，避免弹窗打开期间发生的单次任务消费被旧快照覆盖。
/// </summary>
public static class ScheduledTaskEditPolicy
{
    public static TaskSchedule MergeEditable(
        TaskSchedule live,
        TaskSchedule submitted)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(submitted);

        var next = new TaskSchedule
        {
            Kind = submitted.Kind,
            OneTimeRunAt = submitted.OneTimeRunAt,
            TimeOfDay = submitted.TimeOfDay,
            DaysOfWeek = [.. submitted.DaysOfWeek],
            DayOfMonth = submitted.DayOfMonth,
            OneTimeConsumedAt = submitted.OneTimeConsumedAt,
        };

        if (live.Kind == ScheduleKind.Once
            && submitted.Kind == ScheduleKind.Once
            && live.OneTimeRunAt == submitted.OneTimeRunAt)
        {
            next.OneTimeConsumedAt = live.OneTimeConsumedAt;
        }

        return next;
    }
}

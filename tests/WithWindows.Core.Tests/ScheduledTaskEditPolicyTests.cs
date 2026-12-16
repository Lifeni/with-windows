using WithWindows.Core.Scheduling;

namespace WithWindows.Core.Tests;

public sealed class ScheduledTaskEditPolicyTests
{
    [Fact]
    public void MergeEditable_弹窗期间任务被消费_保留实时消费时间()
    {
        DateTimeOffset runAt = new(2026, 12, 16, 9, 0, 0, TimeSpan.FromHours(8));
        DateTimeOffset consumedAt = runAt.AddSeconds(1);
        var live = new TaskSchedule
        {
            Kind = ScheduleKind.Once,
            OneTimeRunAt = runAt,
            OneTimeConsumedAt = consumedAt,
        };
        var staleSnapshot = new TaskSchedule
        {
            Kind = ScheduleKind.Once,
            OneTimeRunAt = runAt,
            OneTimeConsumedAt = null,
        };

        TaskSchedule merged = ScheduledTaskEditPolicy.MergeEditable(
            live,
            staleSnapshot);

        Assert.Equal(consumedAt, merged.OneTimeConsumedAt);
        Assert.Equal(runAt, merged.OneTimeRunAt);
    }

    [Fact]
    public void MergeEditable_修改单次时间_重置消费状态()
    {
        DateTimeOffset original = new(2026, 12, 16, 9, 0, 0, TimeSpan.FromHours(8));
        DateTimeOffset rescheduled = original.AddHours(1);
        var live = new TaskSchedule
        {
            Kind = ScheduleKind.Once,
            OneTimeRunAt = original,
            OneTimeConsumedAt = original.AddSeconds(1),
        };
        var submitted = new TaskSchedule
        {
            Kind = ScheduleKind.Once,
            OneTimeRunAt = rescheduled,
            OneTimeConsumedAt = null,
        };

        TaskSchedule merged = ScheduledTaskEditPolicy.MergeEditable(live, submitted);

        Assert.Null(merged.OneTimeConsumedAt);
        Assert.Equal(rescheduled, merged.OneTimeRunAt);
    }
}

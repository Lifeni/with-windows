using WithWindows.Core.Timers;

namespace WithWindows.Core.Tests;

public class QuickTimerDisplayFormatterTests
{
    [Fact]
    public void ValidateNewSchedule_检查最短与最长提前量()
    {
        DateTimeOffset now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

        QuickTimerPolicy.ValidateNewSchedule(
            now + QuickTimerPolicy.MinimumLeadTime,
            now);
        QuickTimerPolicy.ValidateNewSchedule(
            now + QuickTimerPolicy.MaximumLeadTime,
            now);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => QuickTimerPolicy.ValidateNewSchedule(
                now + QuickTimerPolicy.MinimumLeadTime - TimeSpan.FromSeconds(1),
                now));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => QuickTimerPolicy.ValidateNewSchedule(
                now + QuickTimerPolicy.MaximumLeadTime + TimeSpan.FromMilliseconds(1),
                now));
    }

    [Fact]
    public void IsTooLate_超过执行宽限才判为错过()
    {
        DateTimeOffset scheduledAt = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

        Assert.False(QuickTimerPolicy.IsTooLate(
            scheduledAt,
            scheduledAt + QuickTimerPolicy.ExecutionGrace));
        Assert.True(QuickTimerPolicy.IsTooLate(
            scheduledAt,
            scheduledAt + QuickTimerPolicy.ExecutionGrace + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Commands_预设动作映射为任务计划程序可执行的系统命令()
    {
        QuickTimerCommand shutdown = Assert.IsType<QuickTimerCommand>(
            QuickTimerCommands.For(QuickTimerAction.Shutdown));
        QuickTimerCommand restart = Assert.IsType<QuickTimerCommand>(
            QuickTimerCommands.For(QuickTimerAction.Restart));
        QuickTimerCommand lockScreen = Assert.IsType<QuickTimerCommand>(
            QuickTimerCommands.For(QuickTimerAction.Lock));

        Assert.Equal(("shutdown.exe", "/s /t 0"), (shutdown.FileName, shutdown.Arguments));
        Assert.Equal(("shutdown.exe", "/r /t 0"), (restart.FileName, restart.Arguments));
        Assert.Equal(
            ("rundll32.exe", "user32.dll,LockWorkStation"),
            (lockScreen.FileName, lockScreen.Arguments));
        Assert.Null(QuickTimerCommands.For(QuickTimerAction.Custom));
    }

    [Fact]
    public void TryParseAction_识别预设命令与外部修改()
    {
        Assert.True(QuickTimerCommands.TryParseAction(
            @"C:\Windows\System32\shutdown.exe",
            "/s /t 0",
            out QuickTimerAction shutdown));
        Assert.Equal(QuickTimerAction.Shutdown, shutdown);

        Assert.True(QuickTimerCommands.TryParseAction(
            "shutdown.exe",
            "/R /T 30",
            out QuickTimerAction restart));
        Assert.Equal(QuickTimerAction.Restart, restart);

        Assert.True(QuickTimerCommands.TryParseAction(
            @"C:\Windows\System32\shutdown.exe",
            "/f /s /t 0",
            out QuickTimerAction forceShutdown));
        Assert.Equal(QuickTimerAction.Shutdown, forceShutdown);

        Assert.True(QuickTimerCommands.TryParseAction(
            @"C:\Windows\System32\rundll32.exe",
            "user32.dll, LockWorkStation",
            out QuickTimerAction lockScreen));
        Assert.Equal(QuickTimerAction.Lock, lockScreen);

        Assert.False(QuickTimerCommands.TryParseAction(
            "shutdown.exe",
            "/a",
            out QuickTimerAction abort));
        Assert.Equal(QuickTimerAction.Custom, abort);

        Assert.False(QuickTimerCommands.TryParseAction(
            "notepad.exe",
            "test.txt",
            out QuickTimerAction unknown));
        Assert.Equal(QuickTimerAction.Custom, unknown);
    }

    [Fact]
    public void ScheduledText_区分今天明天昨天与跨年日期()
    {
        DateTimeOffset now = new(new DateTime(2026, 12, 17, 20, 0, 0));

        Assert.Equal(
            "今天 23:45",
            QuickTimerDisplayFormatter.ScheduledText(
                new DateTimeOffset(new DateTime(2026, 12, 17, 23, 45, 0)),
                now));
        Assert.Equal(
            "明天 00:30",
            QuickTimerDisplayFormatter.ScheduledText(
                new DateTimeOffset(new DateTime(2026, 12, 18, 0, 30, 0)),
                now));
        Assert.Equal(
            "12 月 20 日 08:05",
            QuickTimerDisplayFormatter.ScheduledText(
                new DateTimeOffset(new DateTime(2026, 12, 20, 8, 5, 0)),
                now));
        Assert.Equal(
            "2027 年 1 月 2 日 08:05",
            QuickTimerDisplayFormatter.ScheduledText(
                new DateTimeOffset(new DateTime(2027, 1, 2, 8, 5, 0)),
                now));
    }

    [Fact]
    public void PreviewText_显示目标时间动作与相对延迟()
    {
        DateTimeOffset now = new(new DateTime(2026, 12, 17, 23, 15, 0));
        DateTimeOffset scheduledAt = new(new DateTime(2026, 12, 17, 23, 45, 0));

        Assert.Equal(
            "将在今天 23:45 执行关机（30 分钟后）",
            QuickTimerDisplayFormatter.PreviewText(
                QuickTimerAction.Shutdown,
                scheduledAt,
                now));
        Assert.Equal(
            "1 小时后",
            QuickTimerDisplayFormatter.DelayText(now.AddHours(1), now));
        Assert.Equal(
            "1 小时 30 分钟后",
            QuickTimerDisplayFormatter.DelayText(now.AddMinutes(90), now));
        Assert.Equal(
            "1 分钟后",
            QuickTimerDisplayFormatter.DelayText(now.AddSeconds(1), now));
    }

    [Fact]
    public void TitleText_按配置延迟与动作生成任务标题()
    {
        DateTimeOffset createdAt = new(new DateTime(2026, 12, 17, 20, 0, 0));

        Assert.Equal(
            "30 分钟后执行关机",
            QuickTimerDisplayFormatter.TitleText(new QuickTimerTask
            {
                Action = QuickTimerAction.Shutdown,
                CreatedAt = createdAt,
                ScheduledAt = createdAt.AddMinutes(30),
            }));
        Assert.Equal(
            "2 小时后执行重启",
            QuickTimerDisplayFormatter.TitleText(new QuickTimerTask
            {
                Action = QuickTimerAction.Restart,
                CreatedAt = createdAt,
                ScheduledAt = createdAt.AddHours(2),
            }));
        Assert.Equal(
            "1 小时 30 分钟后执行锁屏",
            QuickTimerDisplayFormatter.TitleText(new QuickTimerTask
            {
                Action = QuickTimerAction.Lock,
                CreatedAt = createdAt,
                ScheduledAt = createdAt.AddMinutes(90),
            }));
        Assert.Equal(
            "5 分钟后执行自定义动作",
            QuickTimerDisplayFormatter.TitleText(new QuickTimerTask
            {
                Action = QuickTimerAction.Custom,
                CreatedAt = createdAt,
                ScheduledAt = createdAt.AddMinutes(5),
            }));
    }

    [Fact]
    public void CanRepeat_仅已完成预设动作可重复并沿用配置延迟()
    {
        DateTimeOffset now = new(new DateTime(2026, 12, 17, 23, 15, 0));
        DateTimeOffset createdAt = now.AddHours(-3);
        var completed = new QuickTimerTask
        {
            Action = QuickTimerAction.Shutdown,
            CreatedAt = createdAt,
            ScheduledAt = createdAt.AddMinutes(30),
            Status = QuickTimerStatus.Completed,
        };
        var custom = new QuickTimerTask
        {
            Action = QuickTimerAction.Custom,
            CreatedAt = createdAt,
            ScheduledAt = createdAt.AddMinutes(30),
            Status = QuickTimerStatus.Completed,
        };
        var failed = new QuickTimerTask
        {
            Action = QuickTimerAction.Restart,
            CreatedAt = createdAt,
            ScheduledAt = createdAt.AddHours(2),
            Status = QuickTimerStatus.Failed,
        };
        var pending = new QuickTimerTask
        {
            Action = QuickTimerAction.Lock,
            CreatedAt = createdAt,
            ScheduledAt = createdAt.AddMinutes(5),
            Status = QuickTimerStatus.Pending,
        };

        Assert.True(QuickTimerPolicy.CanRepeat(completed));
        Assert.Equal(30, QuickTimerPolicy.GetConfiguredDelayMinutes(completed));
        Assert.Equal(
            now.AddMinutes(30),
            QuickTimerPolicy.CalculateRepeatSchedule(completed, now));
        Assert.False(QuickTimerPolicy.CanRepeat(custom));
        Assert.False(QuickTimerPolicy.CanRepeat(failed));
        Assert.False(QuickTimerPolicy.CanRepeat(pending));
        Assert.Throws<InvalidOperationException>(
            () => QuickTimerPolicy.CalculateRepeatSchedule(custom, now));

        Assert.Equal(
            1,
            QuickTimerPolicy.GetConfiguredDelayMinutes(new QuickTimerTask
            {
                CreatedAt = createdAt,
                ScheduledAt = createdAt.AddSeconds(20),
            }));
        Assert.Equal(
            QuickTimerPolicy.MaximumDelayMinutes,
            QuickTimerPolicy.GetConfiguredDelayMinutes(new QuickTimerTask
            {
                CreatedAt = createdAt,
                ScheduledAt = createdAt.AddHours(25),
            }));
    }

    [Fact]
    public void ListTimeText_按状态显示预计已于与原定时间()
    {
        DateTimeOffset now = new(new DateTime(2026, 12, 17, 23, 55, 0));
        DateTimeOffset scheduledAt = new(new DateTime(2026, 12, 17, 23, 45, 0));
        DateTimeOffset finishedAt = new(new DateTime(2026, 12, 17, 23, 50, 0));

        Assert.Equal(
            "预计今天 23:45 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    Status = QuickTimerStatus.Pending,
                },
                now));
        Assert.Equal(
            "预计今天 23:45 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    Status = QuickTimerStatus.Disabled,
                },
                now));
        Assert.Equal(
            "原定今天 23:45 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    Status = QuickTimerStatus.Executing,
                },
                now));
        Assert.Equal(
            "已于今天 23:50 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    FinishedAt = finishedAt,
                    Status = QuickTimerStatus.Completed,
                },
                now));
        Assert.Equal(
            "已于今天 23:45 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    Status = QuickTimerStatus.Completed,
                },
                now));
        Assert.Equal(
            "原定今天 23:45 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    Status = QuickTimerStatus.Failed,
                },
                now));
        Assert.Equal(
            "原定今天 23:45 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    Status = QuickTimerStatus.Missed,
                },
                now));
        Assert.Equal(
            "已于明天 00:05 执行",
            QuickTimerDisplayFormatter.ListTimeText(
                new QuickTimerTask
                {
                    ScheduledAt = scheduledAt,
                    FinishedAt = now.AddMinutes(10),
                    Status = QuickTimerStatus.Completed,
                },
                now));
    }

    [Fact]
    public void ActionStatus与Tray文案使用中文()
    {
        Assert.Equal("关机", QuickTimerDisplayFormatter.ActionText(QuickTimerAction.Shutdown));
        Assert.Equal("重启", QuickTimerDisplayFormatter.ActionText(QuickTimerAction.Restart));
        Assert.Equal("锁屏", QuickTimerDisplayFormatter.ActionText(QuickTimerAction.Lock));
        Assert.Equal("自定义", QuickTimerDisplayFormatter.ActionText(QuickTimerAction.Custom));
        Assert.Equal("待执行", QuickTimerDisplayFormatter.StatusText(QuickTimerStatus.Pending));
        Assert.Equal("已错过", QuickTimerDisplayFormatter.StatusText(QuickTimerStatus.Missed));
        Assert.Equal("已停用", QuickTimerDisplayFormatter.StatusText(QuickTimerStatus.Disabled));
        Assert.Equal("外部修改", QuickTimerDisplayFormatter.StatusText(QuickTimerStatus.Unsupported));

        DateTimeOffset now = new(new DateTime(2026, 12, 17, 23, 15, 0));
        var task = new QuickTimerTask
        {
            Action = QuickTimerAction.Lock,
            ScheduledAt = new DateTimeOffset(new DateTime(2026, 12, 17, 23, 45, 0)),
            Status = QuickTimerStatus.Pending,
        };
        Assert.Equal(
            "锁屏・今天 23:45",
            QuickTimerDisplayFormatter.TrayText(task, now));
        Assert.Equal(
            "预计今天 23:45 执行",
            QuickTimerDisplayFormatter.ListTimeText(task, now));
    }
}

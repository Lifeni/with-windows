using WithWindows.Core.Timers;

namespace WithWindows.Core.Tests;

public class QuickTimerReconcilerTests : IDisposable
{
    private const int TaskHasNotRun = 0x00041303;
    private const int TaskRunning = 0x00041301;
    private const int TaskQueued = 0x00041325;

    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "ww-timer-sync-" + Guid.NewGuid().ToString("N"));

    public QuickTimerReconcilerTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private QuickTimerStore NewStore() => new(Path.Combine(_dir, "timers.json"));

    [Fact]
    public void Reconcile_同步外部修改的时间动作与启停状态()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(30),
            now);
        var scheduler = new FakeScheduler();
        DateTimeOffset changedAt = now.AddMinutes(45);
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Restart,
            changedAt,
            Enabled: false,
            LastRunAt: null,
            LastTaskResult: TaskHasNotRun);

        QuickTimerSyncResult disabled = QuickTimerReconciler.Reconcile(store, scheduler, now);

        Assert.Equal(1, disabled.Updated);
        QuickTimerTask synced = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Disabled, synced.Status);
        Assert.Equal(QuickTimerAction.Restart, synced.Action);
        Assert.Equal(changedAt, synced.ScheduledAt);

        scheduler.Tasks[task.Id] = scheduler.Tasks[task.Id] with { Enabled = true };
        QuickTimerReconciler.Reconcile(store, scheduler, now);

        synced = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Pending, synced.Status);

        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Custom,
            changedAt,
            Enabled: true,
            LastRunAt: null,
            LastTaskResult: TaskHasNotRun);
        QuickTimerReconciler.Reconcile(store, scheduler, now);

        Assert.Equal(
            QuickTimerAction.Custom,
            Assert.Single(store.GetAll()).Action);
    }

    [Fact]
    public void Reconcile_运行成功写入完成并清理系统任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(30),
            now);
        var scheduler = new FakeScheduler();
        DateTimeOffset scheduledAt = task.ScheduledAt;
        DateTimeOffset runAt = scheduledAt.AddSeconds(1);
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Shutdown,
            scheduledAt,
            Enabled: true,
            LastRunAt: runAt,
            LastTaskResult: 0);
        DateTimeOffset syncAt = scheduledAt.AddSeconds(10);

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(store, scheduler, syncAt);

        Assert.Equal(1, result.Completed);
        Assert.Equal(1, result.Cleaned);
        Assert.Contains(task.Id, scheduler.Deleted);
        Assert.Empty(scheduler.Tasks);
        QuickTimerTask completed = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Completed, completed.Status);
        Assert.Equal(runAt, completed.FinishedAt);
    }

    [Fact]
    public void Reconcile_运行失败记录错误码并清理系统任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Restart,
            now.AddMinutes(30),
            now);
        var scheduler = new FakeScheduler();
        DateTimeOffset runAt = task.ScheduledAt.AddSeconds(1);
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Restart,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: runAt,
            LastTaskResult: 5);

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            task.ScheduledAt.AddSeconds(10));

        Assert.Equal(1, result.Failed);
        QuickTimerTask failed = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Failed, failed.Status);
        Assert.Equal("Windows 计划任务返回 0x00000005。", failed.ErrorMessage);
        Assert.Equal(runAt, failed.FinishedAt);
        Assert.Contains(task.Id, scheduler.Deleted);
    }

    [Fact]
    public void Reconcile_外部修改动作和计划时间后直接完成时同步终态元数据与实际时间()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(30),
            now);
        DateTimeOffset changedScheduledAt = now.AddMinutes(45);
        DateTimeOffset runAt = changedScheduledAt.AddSeconds(2);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Restart,
            changedScheduledAt,
            Enabled: true,
            LastRunAt: runAt,
            LastTaskResult: 0);

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            changedScheduledAt.AddSeconds(10));

        Assert.Equal(1, result.Completed);
        QuickTimerTask completed = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Completed, completed.Status);
        Assert.Equal(QuickTimerAction.Restart, completed.Action);
        Assert.Equal(changedScheduledAt, completed.ScheduledAt);
        Assert.Equal(runAt, completed.FinishedAt);
        Assert.True(QuickTimerPolicy.CanRepeat(completed));
    }

    [Fact]
    public void Reconcile_外部改为自定义动作后直接完成时禁止重复()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(30),
            now);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Custom,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: task.ScheduledAt.AddSeconds(1),
            LastTaskResult: 0);

        QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            task.ScheduledAt.AddSeconds(10));

        QuickTimerTask completed = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Completed, completed.Status);
        Assert.Equal(QuickTimerAction.Custom, completed.Action);
        Assert.False(QuickTimerPolicy.CanRepeat(completed));
    }

    [Fact]
    public void Reconcile_外部修改计划时间后错过时同步终态元数据()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(5),
            now);
        DateTimeOffset changedScheduledAt = now.AddMinutes(40);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Restart,
            changedScheduledAt,
            Enabled: true,
            LastRunAt: null,
            LastTaskResult: TaskHasNotRun);

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            changedScheduledAt.AddMinutes(5));

        Assert.Equal(1, result.Missed);
        QuickTimerTask missed = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Missed, missed.Status);
        Assert.Equal(QuickTimerAction.Restart, missed.Action);
        Assert.Equal(changedScheduledAt, missed.ScheduledAt);
        Assert.Equal(QuickTimerPolicy.LateMessage, missed.ErrorMessage);
    }

    [Fact]
    public void Reconcile_过期未运行标记错过并清理系统任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(5),
            now);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Shutdown,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: null,
            LastTaskResult: TaskHasNotRun);

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            task.ScheduledAt + QuickTimerPolicy.ExecutionGrace + TimeSpan.FromSeconds(1));

        Assert.Equal(1, result.Missed);
        QuickTimerTask missed = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Missed, missed.Status);
        Assert.Equal(QuickTimerPolicy.LateMessage, missed.ErrorMessage);
        Assert.Contains(task.Id, scheduler.Deleted);
    }

    [Fact]
    public void Reconcile_宽限内尚未运行保持待执行()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Lock,
            now.AddMinutes(5),
            now);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Lock,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: null,
            LastTaskResult: TaskHasNotRun);

        QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            task.ScheduledAt + TimeSpan.FromSeconds(30));

        Assert.Equal(QuickTimerStatus.Pending, Assert.Single(store.GetAll()).Status);
        Assert.Empty(scheduler.Deleted);
    }

    [Fact]
    public void Reconcile_正在运行的任务标记执行中且不可取消()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(5),
            now);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Shutdown,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: task.ScheduledAt,
            LastTaskResult: TaskRunning);

        QuickTimerReconciler.Reconcile(store, scheduler, task.ScheduledAt);

        QuickTimerTask running = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Executing, running.Status);
        Assert.False(store.Cancel(task.Id));
        Assert.Empty(scheduler.Deleted);
    }

    [Fact]
    public void Reconcile_排队中的任务不误判失败或错过()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Lock,
            now.AddMinutes(5),
            now);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Lock,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: task.ScheduledAt,
            LastTaskResult: TaskQueued);

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            task.ScheduledAt.AddMinutes(5));

        Assert.Equal(0, result.Completed);
        Assert.Equal(0, result.Failed);
        Assert.Equal(0, result.Missed);
        Assert.Empty(scheduler.Deleted);
        Assert.Equal(
            QuickTimerStatus.Executing,
            Assert.Single(store.GetAll()).Status);
    }

    [Fact]
    public void Reconcile_已注册任务被外部删除时从列表移除()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        store.Add(QuickTimerAction.Shutdown, now.AddMinutes(30), now);
        var scheduler = new FakeScheduler();

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(store, scheduler, now);

        Assert.Equal(1, result.Removed);
        Assert.Empty(store.GetAll());
        Assert.Empty(scheduler.Registered);
    }

    [Fact]
    public void Reconcile_迁移未注册的旧待执行任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(30),
            now,
            registered: false);
        var scheduler = new FakeScheduler();

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(store, scheduler, now);

        Assert.Equal(1, result.Registered);
        Assert.Contains(task.Id, scheduler.Registered.Select(item => item.Id));
        Assert.True(Assert.Single(store.GetAll()).Registered);
    }

    [Fact]
    public void Reconcile_未注册的过期或执行中旧任务标记错过()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask overdue = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(5),
            now,
            registered: false);
        QuickTimerTask interrupted = store.Add(
            QuickTimerAction.Restart,
            now.AddMinutes(30),
            now,
            registered: false);
        Assert.True(store.SyncOpenState(
            interrupted.Id,
            QuickTimerStatus.Executing,
            QuickTimerAction.Restart,
            now.AddMinutes(30),
            registered: false));
        var scheduler = new FakeScheduler();

        QuickTimerReconciler.Reconcile(store, scheduler, now.AddMinutes(10));

        QuickTimerTask[] tasks = store.GetAll()
            .OrderBy(task => task.CreatedAt)
            .ToArray();
        Assert.Equal(QuickTimerStatus.Missed, tasks[0].Status);
        Assert.Equal(QuickTimerPolicy.UnregisteredExpiredMessage, tasks[0].ErrorMessage);
        Assert.Equal(QuickTimerStatus.Missed, tasks[1].Status);
        Assert.Equal(QuickTimerPolicy.MissingPlatformTaskMessage, tasks[1].ErrorMessage);
        Assert.Empty(scheduler.Registered);
        Assert.Equal(overdue.Id, tasks[0].Id);
    }

    [Fact]
    public void Reconcile_外部改成非单次触发时保留任务并标记外部修改()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(5),
            now);
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Shutdown,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: null,
            LastTaskResult: TaskHasNotRun,
            Supported: false,
            UnsupportedReason: "外部应用启用了重复触发。");

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(
            store,
            scheduler,
            task.ScheduledAt.AddMinutes(10));

        Assert.Equal(1, result.Updated);
        Assert.Equal(0, result.Missed);
        Assert.Empty(scheduler.Deleted);
        QuickTimerTask unsupported = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Unsupported, unsupported.Status);
        Assert.Equal("外部应用启用了重复触发。", unsupported.ErrorMessage);
        Assert.True(store.Cancel(task.Id));
    }

    [Fact]
    public void Reconcile_清理已结束记录残留的系统任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Lock,
            now.AddMinutes(30),
            now);
        Assert.True(store.CompleteExecution(task.Id, now.AddMinutes(1)));
        var scheduler = new FakeScheduler();
        scheduler.Tasks[task.Id] = new QuickTimerPlatformTask(
            task.Id,
            QuickTimerAction.Lock,
            task.ScheduledAt,
            Enabled: true,
            LastRunAt: task.ScheduledAt,
            LastTaskResult: 0);

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(store, scheduler, now);

        Assert.Equal(1, result.Cleaned);
        Assert.Contains(task.Id, scheduler.Deleted);
        Assert.Equal(QuickTimerStatus.Completed, Assert.Single(store.GetAll()).Status);
    }

    [Fact]
    public void Reconcile_读取系统任务失败时保留现有任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(30),
            now);
        var scheduler = new FakeScheduler { QueryError = "服务不可用" };

        QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(store, scheduler, now);

        Assert.Single(result.Errors);
        Assert.Equal(task.Id, Assert.Single(store.GetAll()).Id);
        Assert.Equal(QuickTimerStatus.Pending, Assert.Single(store.GetAll()).Status);
    }

    private sealed class FakeScheduler : IQuickTimerScheduler
    {
        public Dictionary<string, QuickTimerPlatformTask> Tasks { get; } =
            new(StringComparer.Ordinal);

        public List<QuickTimerTask> Registered { get; } = [];

        public List<string> Deleted { get; } = [];

        public string? QueryError { get; init; }

        public IReadOnlyList<QuickTimerPlatformTask> QueryAll()
            => QueryError is null
                ? Tasks.Values.ToList()
                : throw new InvalidOperationException(QueryError);

        public void Register(QuickTimerTask task)
        {
            Registered.Add(task);
            Tasks[task.Id] = new QuickTimerPlatformTask(
                task.Id,
                task.Action,
                task.ScheduledAt,
                Enabled: true,
                LastRunAt: null,
                LastTaskResult: TaskHasNotRun);
        }

        public bool Delete(string id)
        {
            Deleted.Add(id);
            return Tasks.Remove(id);
        }
    }
}

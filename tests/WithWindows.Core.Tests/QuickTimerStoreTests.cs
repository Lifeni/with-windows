using System.Text.Json;
using WithWindows.Core.Scheduling;
using WithWindows.Core.Timers;

namespace WithWindows.Core.Tests;

public class QuickTimerStoreTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "ww-timer-" + Guid.NewGuid().ToString("N"));

    public QuickTimerStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private QuickTimerStore NewStore() => new(Path.Combine(_dir, "timers.json"));

    [Fact]
    public void Add_保存后重新加载仍保留动作与时间()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        DateTimeOffset scheduledAt = now.AddMinutes(30);
        QuickTimerStore store = NewStore();

        QuickTimerTask added = store.Add(QuickTimerAction.Restart, scheduledAt, now);
        QuickTimerTask item = Assert.Single(NewStore().GetAll());

        Assert.Equal(added.Id, item.Id);
        Assert.Equal(QuickTimerAction.Restart, item.Action);
        Assert.Equal(scheduledAt, item.ScheduledAt);
        Assert.Equal(now, item.CreatedAt);
        Assert.Equal(QuickTimerStatus.Pending, item.Status);
        Assert.True(item.Registered);
        Assert.Null(item.FinishedAt);
    }

    [Fact]
    public void Add_可保存待注册状态并可标记为已注册()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Lock,
            now.AddMinutes(10),
            now,
            registered: false);

        Assert.False(Assert.Single(NewStore().GetAll()).Registered);
        Assert.True(store.MarkRegistered(task.Id));
        Assert.False(store.MarkRegistered(task.Id));
        Assert.True(Assert.Single(NewStore().GetAll()).Registered);
    }

    [Fact]
    public void Add_拒绝过去时间与超过上限的时间()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => store.Add(QuickTimerAction.Shutdown, now.AddSeconds(10), now));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => store.Add(
                QuickTimerAction.Shutdown,
                now.AddMinutes(QuickTimerPolicy.MaximumDelayMinutes).AddSeconds(1),
                now));
        Assert.Empty(store.GetAll());
        Assert.False(File.Exists(store.Path));
    }

    [Fact]
    public void Add_拒绝未知动作()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();

        Assert.Throws<ArgumentException>(
            () => store.Add((QuickTimerAction)99, now.AddMinutes(5), now));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void Cancel_移除待执行任务并持久化()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask pending = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(10),
            now);

        Assert.True(store.Cancel(pending.Id));
        Assert.False(store.Cancel(pending.Id));
        Assert.Empty(store.GetAll());
        Assert.Empty(NewStore().GetAll());
        Assert.True(store.CanWrite);
    }

    [Fact]
    public void DeleteFinished_删除已完成记录并持久化()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(5),
            now);
        Assert.True(store.CompleteExecution(task.Id, now.AddMinutes(6)));

        Assert.True(store.DeleteFinished(task.Id));
        Assert.False(store.DeleteFinished(task.Id));
        Assert.Empty(store.GetAll());
        Assert.Empty(NewStore().GetAll());
    }

    [Fact]
    public void DeleteFinished_只删除历史记录并拒绝未结束任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask pending = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(10),
            now);
        QuickTimerTask disabled = store.Add(
            QuickTimerAction.Restart,
            now.AddMinutes(15),
            now);
        QuickTimerTask executing = store.Add(
            QuickTimerAction.Lock,
            now.AddMinutes(20),
            now);
        QuickTimerTask failed = store.Add(
            QuickTimerAction.Restart,
            now.AddMinutes(30),
            now);
        QuickTimerTask missed = store.Add(
            QuickTimerAction.Lock,
            now.AddMinutes(40),
            now);

        Assert.True(store.SyncOpenState(
            disabled.Id,
            QuickTimerStatus.Disabled,
            disabled.Action,
            disabled.ScheduledAt));
        Assert.True(store.SyncOpenState(
            executing.Id,
            QuickTimerStatus.Executing,
            executing.Action,
            executing.ScheduledAt));
        Assert.True(store.FailExecution(failed.Id, "执行失败。", now.AddMinutes(31)));
        Assert.True(store.MarkMissed(missed.Id, QuickTimerPolicy.LateMessage, now.AddMinutes(41)));

        Assert.False(store.DeleteFinished(pending.Id));
        Assert.False(store.DeleteFinished(disabled.Id));
        Assert.False(store.DeleteFinished(executing.Id));
        Assert.True(store.DeleteFinished(failed.Id));
        Assert.True(store.DeleteFinished(missed.Id));

        QuickTimerTask[] remaining = NewStore().GetAll()
            .OrderBy(task => task.CreatedAt)
            .ToArray();
        Assert.Equal(3, remaining.Length);
        Assert.Equal(pending.Id, remaining[0].Id);
        Assert.Equal(disabled.Id, remaining[1].Id);
        Assert.Equal(executing.Id, remaining[2].Id);
    }

    [Fact]
    public void SyncOpenState_同步外部时间动作与执行状态并阻止取消执行中任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Lock,
            now.AddMinutes(5),
            now,
            registered: false);
        DateTimeOffset changedAt = now.AddMinutes(20);

        Assert.True(store.SyncOpenState(
            task.Id,
            QuickTimerStatus.Executing,
            QuickTimerAction.Restart,
            changedAt));
        Assert.False(store.SyncOpenState(
            task.Id,
            QuickTimerStatus.Executing,
            QuickTimerAction.Restart,
            changedAt));
        Assert.False(store.Cancel(task.Id));

        QuickTimerTask executing = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Executing, executing.Status);
        Assert.Equal(QuickTimerAction.Restart, executing.Action);
        Assert.Equal(changedAt, executing.ScheduledAt);
        Assert.True(executing.Registered);

        Assert.True(store.CompleteExecution(task.Id, now.AddMinutes(2)));
        Assert.False(store.CompleteExecution(task.Id, now.AddMinutes(3)));
        Assert.False(store.Cancel(task.Id));

        QuickTimerTask completed = Assert.Single(NewStore().GetAll());
        Assert.Equal(QuickTimerStatus.Completed, completed.Status);
        Assert.Equal(now.AddMinutes(2), completed.FinishedAt);
        Assert.Null(completed.ErrorMessage);
    }

    [Fact]
    public void SyncOpenState_停用任务仍可取消()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(10),
            now);

        Assert.True(store.SyncOpenState(
            task.Id,
            QuickTimerStatus.Disabled,
            task.Action,
            task.ScheduledAt));
        Assert.Equal(
            QuickTimerStatus.Disabled,
            Assert.Single(store.GetAll()).Status);
        Assert.True(store.Cancel(task.Id));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void SyncOpenState_外部修改任务记录说明并仍可取消()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Restart,
            now.AddMinutes(10),
            now);

        Assert.True(store.SyncOpenState(
            task.Id,
            QuickTimerStatus.Unsupported,
            QuickTimerAction.Custom,
            task.ScheduledAt,
            statusMessage: "外部应用启用了重复触发。"));
        QuickTimerTask unsupported = Assert.Single(store.GetAll());
        Assert.Equal(QuickTimerStatus.Unsupported, unsupported.Status);
        Assert.Equal(QuickTimerAction.Custom, unsupported.Action);
        Assert.Equal("外部应用启用了重复触发。", unsupported.ErrorMessage);
        Assert.True(store.Cancel(task.Id));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void FailExecution_记录失败原因并持久化()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Restart,
            now.AddMinutes(5),
            now);

        Assert.True(store.FailExecution(task.Id, " 系统命令退出码 5 ", now.AddMinutes(6)));

        QuickTimerTask failed = Assert.Single(NewStore().GetAll());
        Assert.Equal(QuickTimerStatus.Failed, failed.Status);
        Assert.Equal("系统命令退出码 5", failed.ErrorMessage);
        Assert.Equal(now.AddMinutes(6), failed.FinishedAt);
    }

    [Fact]
    public void MarkMissed_记录错过原因并持久化()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        QuickTimerTask task = store.Add(
            QuickTimerAction.Shutdown,
            now.AddMinutes(5),
            now);

        Assert.True(store.MarkMissed(
            task.Id,
            QuickTimerPolicy.LateMessage,
            now.AddMinutes(6)));
        Assert.False(store.MarkMissed(
            task.Id,
            QuickTimerPolicy.LateMessage,
            now.AddMinutes(7)));

        QuickTimerTask missed = Assert.Single(NewStore().GetAll());
        Assert.Equal(QuickTimerStatus.Missed, missed.Status);
        Assert.Equal(QuickTimerPolicy.LateMessage, missed.ErrorMessage);
        Assert.Equal(now.AddMinutes(6), missed.FinishedAt);
    }

    [Fact]
    public void Load_版本1文件按未注册任务读取()
    {
        string id = Guid.NewGuid().ToString("N");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        File.WriteAllText(
            Path.Combine(_dir, "timers.json"),
            $$"""
            {
              "version": 1,
              "tasks": [
                {
                  "id": "{{id}}",
                  "action": "shutdown",
                  "scheduledAt": "{{now.AddMinutes(10):O}}",
                  "createdAt": "{{now:O}}",
                  "status": "pending"
                }
              ]
            }
            """);

        QuickTimerTask task = Assert.Single(NewStore().GetAll());

        Assert.Equal(id, task.Id);
        Assert.False(task.Registered);
        Assert.Equal(QuickTimerAction.Shutdown, task.Action);
    }

    [Fact]
    public void Load_主文件损坏时从备份恢复并隔离坏文件()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        store.Add(QuickTimerAction.Shutdown, now.AddMinutes(10), now);
        store.Add(QuickTimerAction.Lock, now.AddMinutes(20), now);
        File.WriteAllText(store.Path, "{ 坏");

        QuickTimerStore recovered = NewStore();

        Assert.Equal(StoreLoadState.Recovered, recovered.LoadState);
        QuickTimerTask item = Assert.Single(recovered.GetAll());
        Assert.Equal(QuickTimerAction.Shutdown, item.Action);
        Assert.Single(Directory.GetFiles(_dir, "timers.json.corrupt-*"));

        using JsonDocument backup = JsonDocument.Parse(
            File.ReadAllText(store.BackupPath));
        Assert.Equal(
            "shutdown",
            backup.RootElement.GetProperty("tasks")[0].GetProperty("action").GetString());
    }

    [Fact]
    public void Load_主备都损坏_进入只读故障态并保留备份()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        store.Add(QuickTimerAction.Shutdown, now.AddMinutes(10), now);
        store.Add(QuickTimerAction.Lock, now.AddMinutes(20), now);
        File.WriteAllText(store.Path, "{ 坏");
        File.WriteAllText(store.BackupPath, "{ 备份也坏");

        QuickTimerStore broken = NewStore();

        Assert.Equal(StoreLoadState.Faulted, broken.LoadState);
        Assert.False(broken.CanWrite);
        Assert.Throws<InvalidOperationException>(
            () => broken.Add(QuickTimerAction.Restart, now.AddMinutes(30), now));
        Assert.Equal("{ 备份也坏", File.ReadAllText(broken.BackupPath));
        Assert.Single(Directory.GetFiles(_dir, "timers.json.corrupt-*"));
    }

    [Fact]
    public void Add_超过历史上限时剪除最旧完成记录且保留待执行任务()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerStore store = NewStore();
        var completedIds = new List<string>();
        for (int index = 0; index < QuickTimerPolicy.MaximumFinishedRecords + 1; index++)
        {
            QuickTimerTask task = store.Add(
                QuickTimerAction.Lock,
                now.AddHours(1),
                now.AddSeconds(index));
            Assert.True(store.CompleteExecution(
                task.Id,
                now.AddSeconds(index).AddMinutes(1)));
            completedIds.Add(task.Id);
        }

        QuickTimerTask pending = store.Add(
            QuickTimerAction.Shutdown,
            now.AddHours(3),
            now.AddHours(2));

        QuickTimerTask[] tasks = NewStore().GetAll().ToArray();
        Assert.Equal(
            QuickTimerPolicy.MaximumFinishedRecords + 1,
            tasks.Length);
        Assert.Contains(tasks, task => task.Id == pending.Id);
        Assert.DoesNotContain(tasks, task => task.Id == completedIds[0]);
        Assert.Contains(tasks, task => task.Id == completedIds[^1]);
    }
}

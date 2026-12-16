using System.Text.Json;
using WithWindows.Core.Todos;

namespace WithWindows.Core.Tests;

public class TodoStoreTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "ww-todo-" + Guid.NewGuid().ToString("N"));

    public TodoStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private TodoStore NewStore() => new(Path.Combine(_dir, "todos.json"));

    [Fact]
    public void Add_保存后重新加载仍保留标题()
    {
        TodoStore store = NewStore();

        TodoItem added = store.Add("买牛奶", DateTimeOffset.UnixEpoch);
        TodoStore reloaded = NewStore();

        TodoItem item = Assert.Single(reloaded.GetAll());
        Assert.Equal(added.Id, item.Id);
        Assert.Equal("买牛奶", item.Title);
    }

    [Fact]
    public void AddRange_批量写入一次并持久化()
    {
        TodoStore store = NewStore();
        int changedCount = 0;
        store.Changed += (_, _) => changedCount++;

        IReadOnlyList<TodoItem> added = store.AddRange(
            new[] { "甲", "乙", "丙" },
            DateTimeOffset.UnixEpoch);

        Assert.Equal(3, added.Count);
        Assert.Equal(1, changedCount);
        Assert.Equal(
            new[] { "甲", "乙", "丙" },
            NewStore().GetAll().Select(item => item.Title));
    }

    [Fact]
    public void AddRange_任一标题无效时整批不落盘()
    {
        TodoStore store = NewStore();

        Assert.Throws<ArgumentException>(() => store.AddRange(
            new[] { "有效", " " },
            DateTimeOffset.UnixEpoch));

        Assert.Empty(store.GetAll());
        Assert.False(File.Exists(store.Path));
    }

    [Fact]
    public void SetCompleted_完成时清除提醒()
    {
        TodoStore store = NewStore();
        TodoItem item = store.Add("提交周报", DateTimeOffset.UnixEpoch);
        store.SetReminder(
            item.Id,
            DateTimeOffset.UnixEpoch.AddHours(1),
            DateTimeOffset.UnixEpoch);

        store.SetCompleted(
            item.Id,
            true,
            DateTimeOffset.UnixEpoch.AddMinutes(1));

        TodoItem updated = Assert.Single(store.GetAll());
        Assert.True(updated.IsCompleted);
        Assert.Null(updated.ReminderAt);
    }

    [Fact]
    public void Delete_移除待办并持久化()
    {
        TodoStore store = NewStore();
        TodoItem item = store.Add("临时事项", DateTimeOffset.UnixEpoch);

        Assert.True(store.Delete(item.Id));
        Assert.Empty(NewStore().GetAll());
    }

    [Fact]
    public void Load_主文件损坏时从备份恢复()
    {
        TodoStore store = NewStore();
        store.Add("保留我", DateTimeOffset.UnixEpoch);
        store.Add("后一项", DateTimeOffset.UnixEpoch.AddMinutes(1));
        File.WriteAllText(store.Path, "{ 坏");

        TodoItem item = Assert.Single(NewStore().GetAll());
        Assert.Equal("保留我", item.Title);
    }

    [Fact]
    public void Load_主文件缺失时从备份恢复()
    {
        TodoStore store = NewStore();
        store.Add("保留我", DateTimeOffset.UnixEpoch);
        store.Add("后一项", DateTimeOffset.UnixEpoch.AddMinutes(1));
        File.Delete(store.Path);

        TodoItem item = Assert.Single(NewStore().GetAll());
        Assert.Equal("保留我", item.Title);
    }

    [Fact]
    public void Load_主文件含null项目时从备份恢复()
    {
        TodoStore store = NewStore();
        store.Add("保留我", DateTimeOffset.UnixEpoch);
        store.Add("后一项", DateTimeOffset.UnixEpoch.AddMinutes(1));
        File.WriteAllText(store.Path, """{"version":1,"items":[null]}""");

        TodoItem item = Assert.Single(NewStore().GetAll());
        Assert.Equal("保留我", item.Title);
    }

    [Fact]
    public void Load_恢复后保留有效备份并可再次恢复()
    {
        TodoStore store = NewStore();
        store.Add("保留我", DateTimeOffset.UnixEpoch);
        store.Add("后一项", DateTimeOffset.UnixEpoch.AddMinutes(1));
        File.WriteAllText(store.Path, "{ 坏");

        Assert.Equal("保留我", Assert.Single(NewStore().GetAll()).Title);
        using (JsonDocument backup = JsonDocument.Parse(
            File.ReadAllText(store.BackupPath)))
        {
            Assert.Equal(
                "保留我",
                backup.RootElement.GetProperty("items")[0].GetProperty("title").GetString());
        }

        File.WriteAllText(store.Path, "{ 再次坏");

        Assert.Equal("保留我", Assert.Single(NewStore().GetAll()).Title);
        Assert.Equal(
            2,
            Directory.GetFiles(_dir, "todos.json.corrupt-*").Length);
    }

    [Fact]
    public void Load_主备都损坏_进入只读故障态并保留备份()
    {
        TodoStore store = NewStore();
        store.Add("保留我", DateTimeOffset.UnixEpoch);
        store.Add("后一项", DateTimeOffset.UnixEpoch.AddMinutes(1));
        File.WriteAllText(store.Path, "{ 坏");
        File.WriteAllText(store.BackupPath, "{ 备份也坏");

        TodoStore recovered = NewStore();

        Assert.False(recovered.CanWrite);
        Assert.Throws<InvalidOperationException>(() =>
            recovered.Add("不能写入", DateTimeOffset.UnixEpoch));
        Assert.Contains("备份也坏", File.ReadAllText(recovered.BackupPath));
        Assert.Single(Directory.GetFiles(_dir, "todos.json.corrupt-*"));
    }

    [Fact]
    public void Load_从备份恢复但主文件无法写回_进入只读并保留备份()
    {
        TodoStore store = NewStore();
        store.Add("保留我", DateTimeOffset.UnixEpoch);
        store.Add("后一项", DateTimeOffset.UnixEpoch.AddMinutes(1));
        File.Delete(store.Path);
        Directory.CreateDirectory(store.Path);

        TodoStore recovered = NewStore();

        Assert.False(recovered.CanWrite);
        Assert.Throws<InvalidOperationException>(() =>
            recovered.Add("不能写入", DateTimeOffset.UnixEpoch));
        using JsonDocument backup = JsonDocument.Parse(
            File.ReadAllText(recovered.BackupPath));
        Assert.Equal(
            "保留我",
            backup.RootElement.GetProperty("items")[0].GetProperty("title").GetString());
    }

    [Fact]
    public void MarkReminderDelivered_不再进入到期列表()
    {
        TodoStore store = NewStore();
        TodoItem item = store.Add("提醒", DateTimeOffset.UnixEpoch);
        store.SetReminder(
            item.Id,
            DateTimeOffset.UnixEpoch.AddMinutes(1),
            DateTimeOffset.UnixEpoch);

        store.MarkReminderDelivered(
            item.Id,
            DateTimeOffset.UnixEpoch.AddMinutes(1));

        Assert.Empty(TodoReminderPolicy.GetDue(
            store.GetAll(),
            DateTimeOffset.UnixEpoch.AddMinutes(2)));
    }
}

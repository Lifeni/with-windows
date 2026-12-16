using System.Text.Json;
using WithWindows.Core.Chat;

namespace WithWindows.Core.Tests;

public class ChatHistoryStoreTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "ww-chat-" + Guid.NewGuid().ToString("N"));

    public ChatHistoryStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ChatHistoryStore NewStore()
        => new(Path.Combine(_dir, "current.json"));

    [Fact]
    public void SaveAndLoad_往返一致()
    {
        ChatHistoryStore store = NewStore();
        var session = new ChatSession
        {
            Messages =
            [
                new ChatMessage(ChatRole.User, "你好"),
                new ChatMessage(ChatRole.Assistant, "你好！"),
            ],
        };

        store.Save(session);
        ChatSession loaded = store.Load();

        Assert.Equal(2, loaded.Messages.Count);
        Assert.Equal("你好！", loaded.Messages[1].Content);
        Assert.True(File.Exists(store.Path));
    }

    [Fact]
    public void Load_损坏主文件_从备份恢复()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "保留我")],
        });
        store.Save(new ChatSession());
        File.WriteAllText(store.Path, "{ 坏");

        ChatSession recovered = store.Load();

        Assert.Contains(recovered.Messages, message => message.Content == "保留我");
    }

    [Fact]
    public void Load_恢复后保留有效备份并可再次恢复()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "保留我")],
        });
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "较新的记录")],
        });
        File.WriteAllText(store.Path, "{ 坏");

        Assert.Contains(store.Load().Messages, message => message.Content == "保留我");
        using (JsonDocument backup = JsonDocument.Parse(
            File.ReadAllText(store.BackupPath)))
        {
            Assert.Equal(
                "保留我",
                backup.RootElement
                    .GetProperty("messages")[0]
                    .GetProperty("content")
                    .GetString());
        }

        File.WriteAllText(store.Path, "{ 再次坏");

        Assert.Contains(NewStore().Load().Messages, message => message.Content == "保留我");
        Assert.Equal(
            2,
            Directory.GetFiles(_dir, "current.json.corrupt-*").Length);
    }

    [Fact]
    public void Load_语义损坏的JSON_回退有效备份()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "保留我")],
        });
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "较新的记录")],
        });
        File.WriteAllText(
            store.Path,
            """{"version":1,"updatedAt":"2026-01-01T00:00:00+00:00","messages":[null]}""");

        ChatSession recovered = store.Load();

        Assert.Contains(recovered.Messages, message => message.Content == "保留我");
    }

    [Fact]
    public void Load_主文件缺失_从有效备份恢复并保留备份()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "保留我")],
        });
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "较新的记录")],
        });
        File.Delete(store.Path);

        ChatSession recovered = store.Load();

        Assert.Contains(recovered.Messages, message => message.Content == "保留我");
        Assert.True(store.CanWrite);
        Assert.True(File.Exists(store.Path));
        using JsonDocument backup = JsonDocument.Parse(
            File.ReadAllText(store.BackupPath));
        Assert.Equal(
            "保留我",
            backup.RootElement
                .GetProperty("messages")[0]
                .GetProperty("content")
                .GetString());
    }

    [Fact]
    public void Load_主文件缺失且备份损坏_进入只读故障态()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession());
        store.Save(new ChatSession());
        File.Delete(store.Path);
        File.WriteAllText(store.BackupPath, "{ 备份坏");

        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.False(store.CanWrite);
        Assert.Throws<InvalidOperationException>(() => store.Save(new ChatSession()));
        Assert.Contains("备份坏", File.ReadAllText(store.BackupPath));
    }

    [Fact]
    public void Load_从备份恢复但主文件无法写回_进入只读并保留备份()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "保留我")],
        });
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "较新的记录")],
        });
        File.Delete(store.Path);
        Directory.CreateDirectory(store.Path);

        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.False(store.CanWrite);
        Assert.Throws<InvalidOperationException>(() => store.Save(new ChatSession()));
        using JsonDocument backup = JsonDocument.Parse(
            File.ReadAllText(store.BackupPath));
        Assert.Equal(
            "保留我",
            backup.RootElement
                .GetProperty("messages")[0]
                .GetProperty("content")
                .GetString());
    }

    [Fact]
    public void Load_主备都损坏_进入只读故障态并拒绝保存()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession
        {
            Messages = [new ChatMessage(ChatRole.User, "保留我")],
        });
        store.Save(new ChatSession());
        File.WriteAllText(store.Path, "{ 坏");
        File.WriteAllText(store.BackupPath, "{ 备份也坏");

        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.False(store.CanWrite);
        Assert.Throws<InvalidOperationException>(() => store.Save(new ChatSession()));
        Assert.Contains("备份也坏", File.ReadAllText(store.BackupPath));

        ChatHistoryStore restarted = NewStore();
        Assert.Throws<InvalidDataException>(() => restarted.Load());
        Assert.False(restarted.CanWrite);
    }

    [Fact]
    public void Clear_删除主文件和备份()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession());
        store.Save(new ChatSession());

        store.Clear();

        Assert.False(File.Exists(store.Path));
        Assert.False(File.Exists(store.BackupPath));
    }

    [Fact]
    public void SaveAndLoad_保留图片附件元数据()
    {
        ChatHistoryStore store = NewStore();
        var attachment = new ChatAttachment(
            Guid.NewGuid().ToString("N"),
            "截图.png",
            "image/png",
            1024,
            640,
            400);
        store.Save(new ChatSession
        {
            Messages =
            [
                new ChatMessage(ChatRole.User, "")
                {
                    Attachments = [attachment],
                },
            ],
        });

        ChatSession loaded = store.Load();

        ChatAttachment restored = Assert.Single(loaded.Messages[0].Attachments);
        Assert.Equal(attachment, restored);
    }

    [Fact]
    public void Clear_主文件只读_权限异常不被吞掉()
    {
        ChatHistoryStore store = NewStore();
        store.Save(new ChatSession());
        File.SetAttributes(store.Path, FileAttributes.ReadOnly);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => store.Clear());
        }
        finally
        {
            File.SetAttributes(store.Path, FileAttributes.Normal);
        }
    }
}

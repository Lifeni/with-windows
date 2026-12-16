using System.Text.Json;
using WithWindows.Core.Storage;

namespace WithWindows.Core.Chat;

/// <summary>当前会话的 JSON 持久化；采用原子替换并保留一份备份。</summary>
public sealed class ChatHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public string Path { get; }
    public string BackupPath => Path + ".bak";
    public bool CanWrite { get; private set; } = true;

    private bool _readOnly;

    public ChatHistoryStore(string path) => Path = path;

    public ChatSession Load()
    {
        bool mainExists = File.Exists(Path);
        if (mainExists && TryLoad(Path, out ChatSession? session))
            return session!;

        if (mainExists)
        {
            try
            {
                AtomicFile.QuarantineCorrupt(Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MarkReadOnly();
                throw new InvalidDataException(
                    $"AI 会话主文件损坏且无法隔离，已保留原文件和备份：{ex.Message}",
                    ex);
            }
        }

        if (File.Exists(BackupPath) && TryLoad(BackupPath, out session))
        {
            ChatSession recovered = session!;
            try
            {
                Save(recovered);
            }
            catch (Exception ex)
            {
                MarkReadOnly();
                throw new InvalidDataException(
                    $"AI 会话已从备份读取，但恢复主文件失败，已保留备份：{ex.Message}",
                    ex);
            }

            return recovered;
        }

        if (!mainExists && !File.Exists(BackupPath))
            return new ChatSession();

        MarkReadOnly();
        throw new InvalidDataException("AI 会话 JSON 解析失败，且没有可用备份。");
    }

    public void Save(ChatSession session)
    {
        if (_readOnly)
            throw new InvalidOperationException("AI 会话文件处于只读故障态，不能保存。");

        session.Version = ChatSession.CurrentVersion;
        if (session.UpdatedAt == default)
            session.UpdatedAt = DateTimeOffset.Now;

        string json = JsonSerializer.Serialize(session, JsonOptions);
        AtomicFile.WriteWithBackup(Path, json, BackupPath);
    }

    public void Clear()
    {
        AtomicFile.DeleteIfExists(Path);
        AtomicFile.DeleteIfExists(BackupPath);
        AtomicFile.DeleteIfExists(Path + ".tmp");
        _readOnly = false;
        CanWrite = true;
    }

    private static bool TryLoad(string path, out ChatSession? session)
    {
        session = null;
        try
        {
            session = JsonSerializer.Deserialize<ChatSession>(
                File.ReadAllText(path),
                JsonOptions);
            if (session is null
                || session.Version != ChatSession.CurrentVersion
                || session.Messages is null
                || session.Messages.Any(message => message is null
                    || !Enum.IsDefined(message.Role)
                    || message.Content is null
                    || message.Attachments is null
                    || message.Attachments.Any(attachment =>
                        attachment is null
                        || !Guid.TryParseExact(attachment.Id, "N", out _)
                        || string.IsNullOrWhiteSpace(attachment.DisplayName)
                        || !ChatAttachmentStore.IsSupportedMimeType(attachment.MimeType)
                        || attachment.ByteLength is < 0 or > ChatAttachmentStore.MaxBytes
                        || attachment.Width <= 0
                        || attachment.Height <= 0)))
            {
                return false;
            }

            session.Version = ChatSession.CurrentVersion;
            if (session.UpdatedAt == default)
                session.UpdatedAt = DateTimeOffset.Now;
            return true;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
            return false;
        }
    }

    private void MarkReadOnly()
    {
        _readOnly = true;
        CanWrite = false;
    }

}

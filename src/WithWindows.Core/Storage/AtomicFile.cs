namespace WithWindows.Core.Storage;

/// <summary>共享原子写入与损坏文件隔离操作，保持各 JSON 存储的落盘语义一致。</summary>
internal static class AtomicFile
{
    /// <summary>原子写入主文件并保留上一份内容到备份路径；文件系统不支持替换时退化为覆盖写。</summary>
    public static void WriteWithBackup(string path, string content, string backupPath)
    {
        string? directory = Path.GetDirectoryName(path);
        if (directory is not null)
            Directory.CreateDirectory(directory);

        string temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, content);
            try
            {
                if (File.Exists(path))
                    File.Replace(temp, path, backupPath, ignoreMetadataErrors: true);
                else
                    File.Move(temp, path);
            }
            catch (IOException)
            {
                if (File.Exists(path))
                    File.Copy(path, backupPath, overwrite: true);
                File.Move(temp, path, overwrite: true);
            }
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>从备份恢复时覆盖主文件但不改动现有备份，供主文件已隔离后的恢复流程使用。</summary>
    public static void WriteRecovered(string path, string content)
    {
        string? directory = Path.GetDirectoryName(path);
        if (directory is not null)
            Directory.CreateDirectory(directory);

        string temp = path + ".recover.tmp";
        try
        {
            File.WriteAllText(temp, content);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>把损坏主文件移动到唯一隔离名，不覆盖已有隔离文件。</summary>
    public static string QuarantineCorrupt(string path)
    {
        string corruptPath = path
            + ".corrupt-"
            + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff")
            + "-"
            + Guid.NewGuid().ToString("N")[..8];
        File.Move(path, corruptPath, overwrite: false);
        return corruptPath;
    }

    /// <summary>清理临时文件：占用或权限异常都可忽略，不影响主流程结果。</summary>
    public static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>删除用户数据：只忽略占用，权限错误向上传递，避免清理失败却误报成功。</summary>
    public static void DeleteIfExists(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}

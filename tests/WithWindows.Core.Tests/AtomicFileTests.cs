using WithWindows.Core.Storage;

namespace WithWindows.Core.Tests;

public sealed class AtomicFileTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "WithWindowsAtomicFile-" + Guid.NewGuid().ToString("N"));

    public AtomicFileTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
        }
    }

    [Fact]
    public void WriteWithBackup_首次写入不创建备份_再次写入保留上一份内容()
    {
        string path = Path.Combine(_directory, "data.json");
        string backup = path + ".bak";

        AtomicFile.WriteWithBackup(path, "v1", backup);

        Assert.Equal("v1", File.ReadAllText(path));
        Assert.False(File.Exists(backup));

        AtomicFile.WriteWithBackup(path, "v2", backup);

        Assert.Equal("v2", File.ReadAllText(path));
        Assert.Equal("v1", File.ReadAllText(backup));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void WriteRecovered_替换主文件且不改动备份()
    {
        string path = Path.Combine(_directory, "data.json");
        string backup = path + ".bak";
        File.WriteAllText(path, "corrupt");
        File.WriteAllText(backup, "backup");

        AtomicFile.WriteRecovered(path, "recovered");

        Assert.Equal("recovered", File.ReadAllText(path));
        Assert.Equal("backup", File.ReadAllText(backup));
        Assert.False(File.Exists(path + ".recover.tmp"));
    }

    [Fact]
    public void QuarantineCorrupt_移动到唯一隔离文件()
    {
        string path = Path.Combine(_directory, "data.json");
        File.WriteAllText(path, "first-corrupt");

        string first = AtomicFile.QuarantineCorrupt(path);

        Assert.False(File.Exists(path));
        Assert.Equal("first-corrupt", File.ReadAllText(first));
        Assert.StartsWith("data.json.corrupt-", Path.GetFileName(first));

        File.WriteAllText(path, "second-corrupt");
        string second = AtomicFile.QuarantineCorrupt(path);

        Assert.NotEqual(first, second);
        Assert.Equal("second-corrupt", File.ReadAllText(second));
    }

    [Fact]
    public void DeleteIfExists_只读文件权限错误向上传递而临时清理忽略()
    {
        string path = Path.Combine(_directory, "data.json");
        File.WriteAllText(path, "read-only");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            AtomicFile.TryDelete(path);
            Assert.True(File.Exists(path));

            Assert.Throws<UnauthorizedAccessException>(
                () => AtomicFile.DeleteIfExists(path));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }
}

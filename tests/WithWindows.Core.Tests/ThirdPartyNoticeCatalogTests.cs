using WithWindows.Core.Notices;

namespace WithWindows.Core.Tests;

public sealed class ThirdPartyNoticeCatalogTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "WithWindowsNotices-" + Guid.NewGuid().ToString("N"));

    public ThirdPartyNoticeCatalogTests()
        => Directory.CreateDirectory(_directory);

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
    public void Parse_ValidCatalog_PreservesGroupOrder()
    {
        string json = """
            {
              "schemaVersion": 1,
              "components": [
                {
                  "id": "windows-app-sdk",
                  "group": "microsoft",
                  "name": "Windows App SDK",
                  "version": "2.6.4",
                  "license": "Microsoft Software License Terms",
                  "copyright": "Copyright (c) Microsoft Corporation"
                },
                {
                  "id": "winuiex",
                  "group": "runtime",
                  "name": "WinUIEx",
                  "version": "2.9.3",
                  "license": "MIT",
                  "copyright": "Copyright (c) Morten Nielsen",
                  "homepage": "https://dotmorten.github.io/WinUIEx"
                }
              ]
            }
            """;

        ThirdPartyNoticeCatalog catalog = ThirdPartyNoticeCatalog.Parse(json);

        Assert.Equal(1, catalog.SchemaVersion);
        Assert.Equal(["winuiex", "windows-app-sdk"], catalog.OrderedComponents.Select(c => c.Id));
        Assert.Equal("开源组件", ThirdPartyNoticeCatalog.GroupDisplayName("runtime"));
    }

    [Fact]
    public void Parse_DuplicateId_Throws()
    {
        string json = CatalogJson(
            ComponentJson("same", "runtime"),
            ComponentJson("same", "runtime"));

        InvalidDataException error = Assert.Throws<InvalidDataException>(
            () => ThirdPartyNoticeCatalog.Parse(json));

        Assert.Contains("重复组件", error.Message);
    }

    [Fact]
    public void Parse_UnknownGroup_Throws()
    {
        string json = CatalogJson(ComponentJson("bad-group", "other"));

        InvalidDataException error = Assert.Throws<InvalidDataException>(
            () => ThirdPartyNoticeCatalog.Parse(json));

        Assert.Contains("分组无效", error.Message);
    }

    [Fact]
    public void Load_MissingLicenseFile_Throws()
    {
        string component = ComponentJson("winuiex", "runtime")
            .Replace(
                "\"copyright\": \"Copyright\"",
                "\"copyright\": \"Copyright\", \"licenseFile\": \"missing.txt\"",
                StringComparison.Ordinal);
        string jsonPath = Path.Combine(_directory, "third-party-notices.json");
        File.WriteAllText(jsonPath, CatalogJson(component));

        InvalidDataException error = Assert.Throws<InvalidDataException>(
            () => ThirdPartyNoticeCatalog.Load(jsonPath, _directory));

        Assert.Contains("许可文本不存在", error.Message);
    }

    [Fact]
    public void ReadLicenseText_RejectsPathOutsideLicenseDirectory()
    {
        string component = ComponentJson("winuiex", "runtime")
            .Replace(
                "\"copyright\": \"Copyright\"",
                "\"copyright\": \"Copyright\", \"licenseFile\": \"..\\\\outside.txt\"",
                StringComparison.Ordinal);
        ThirdPartyNoticeCatalog catalog = ThirdPartyNoticeCatalog.Parse(
            CatalogJson(component));

        Assert.Throws<InvalidDataException>(
            () => ThirdPartyNoticeCatalog.ReadLicenseText(catalog.Components[0], _directory));
    }

    [Fact]
    public void ReadLicenseText_ReturnsFileContent()
    {
        const string content = "MIT License\n\nCopyright";
        File.WriteAllText(Path.Combine(_directory, "license.txt"), content);
        string component = ComponentJson("winuiex", "runtime")
            .Replace(
                "\"copyright\": \"Copyright\"",
                "\"copyright\": \"Copyright\", \"licenseFile\": \"license.txt\"",
                StringComparison.Ordinal);
        ThirdPartyNoticeCatalog catalog = ThirdPartyNoticeCatalog.Parse(
            CatalogJson(component));

        Assert.Equal(
            content,
            ThirdPartyNoticeCatalog.ReadLicenseText(catalog.Components[0], _directory));
    }

    private static string CatalogJson(params string[] components)
        => $$"""
            {
              "schemaVersion": 1,
              "components": [{{string.Join(",", components)}}]
            }
            """;

    private static string ComponentJson(string id, string group)
        => $$"""
            {
              "id": "{{id}}",
              "group": "{{group}}",
              "name": "{{id}}",
              "version": "1.0.0",
              "license": "MIT",
              "copyright": "Copyright"
            }
            """;
}

using System.Text.Json;
using WithWindows.Core.Diagnostics;

namespace WithWindows.Core.Notices;

/// <summary>
/// 第三方许可目录的单一事实源。JSON 随应用分发，完整许可文本位于
/// Assets\Notices\Licenses，构建时由脚本从 NuGet 包或仓库许可文件复制。
/// </summary>
public sealed class ThirdPartyNoticeCatalog
{
    public const string ApplicationGroup = "application";
    public const string RuntimeGroup = "runtime";
    public const string MicrosoftGroup = "microsoft";

    private static readonly string[] KnownGroups =
    [
        ApplicationGroup,
        RuntimeGroup,
        MicrosoftGroup,
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public int SchemaVersion { get; init; }

    public List<ThirdPartyComponent> Components { get; init; } = [];

    /// <summary>按界面展示顺序返回组件。</summary>
    public IReadOnlyList<ThirdPartyComponent> OrderedComponents
        => Components
            .OrderBy(component => Array.IndexOf(KnownGroups, component.Group))
            .ToArray();

    public static string GroupDisplayName(string group)
        => group switch
        {
            ApplicationGroup => "本应用",
            RuntimeGroup => "开源组件",
            MicrosoftGroup => "Microsoft 组件",
            _ => group,
        };

    public static ThirdPartyNoticeCatalog Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("第三方许可目录为空。");

        ThirdPartyNoticeCatalog? catalog;
        try
        {
            catalog = JsonSerializer.Deserialize<ThirdPartyNoticeCatalog>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("第三方许可目录不是有效 JSON。", ex);
        }

        if (catalog is null)
            throw new InvalidDataException("第三方许可目录没有内容。");

        catalog.Validate();
        return catalog;
    }

    public static ThirdPartyNoticeCatalog Load(
        string jsonPath,
        string? licenseDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
            throw new ArgumentException("第三方许可目录路径为空。", nameof(jsonPath));

        ThirdPartyNoticeCatalog catalog = Parse(File.ReadAllText(jsonPath));
        if (licenseDirectory is not null)
            catalog.ValidateLicenseFiles(licenseDirectory);

        return catalog;
    }

    public static string ReadLicenseText(
        ThirdPartyComponent component,
        string licenseDirectory)
    {
        if (string.IsNullOrWhiteSpace(component.LicenseFile))
            throw new InvalidOperationException($"{component.Name} 没有许可文本。");

        string path = ResolveLicensePath(component, licenseDirectory);
        if (!File.Exists(path))
            throw new FileNotFoundException($"{component.Name} 的许可文本不存在。", path);

        return File.ReadAllText(path);
    }

    private void Validate()
    {
        if (SchemaVersion != 1)
            throw new InvalidDataException($"不支持的第三方许可目录版本：{SchemaVersion}。");

        if (Components.Count == 0)
            throw new InvalidDataException("第三方许可目录没有组件。");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ThirdPartyComponent component in Components)
        {
            Require(component.Id, "id", component);
            Require(component.Group, "group", component);
            Require(component.Name, "name", component);
            Require(component.Version, "version", component);
            Require(component.License, "license", component);
            Require(component.Copyright, "copyright", component);

            if (!KnownGroups.Contains(component.Group, StringComparer.Ordinal))
                throw new InvalidDataException($"组件 {component.Id} 的分组无效：{component.Group}。");

            if (!ids.Add(component.Id))
                throw new InvalidDataException($"第三方许可目录存在重复组件：{component.Id}。");

            if (component.LicenseFile is { Length: > 0 } licenseFile
                && Path.IsPathRooted(licenseFile))
            {
                throw new InvalidDataException($"组件 {component.Id} 的许可路径必须是相对路径。");
            }

            if (component.Homepage is { Length: > 0 } homepage
                && (!Uri.TryCreate(homepage, UriKind.Absolute, out Uri? uri)
                    || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)))
            {
                throw new InvalidDataException($"组件 {component.Id} 的主页地址无效：{homepage}。");
            }
        }
    }

    private void ValidateLicenseFiles(string licenseDirectory)
    {
        foreach (ThirdPartyComponent component in Components)
        {
            if (component.LicenseFile is not { Length: > 0 })
                continue;

            string path = ResolveLicensePath(component, licenseDirectory);
            if (!File.Exists(path))
                throw new InvalidDataException($"组件 {component.Id} 的许可文本不存在：{component.LicenseFile}。");
        }
    }

    private static string ResolveLicensePath(
        ThirdPartyComponent component,
        string licenseDirectory)
    {
        string path = Path.Combine(licenseDirectory, component.LicenseFile!);
        if (!PathSafety.IsWithinDirectory(path, licenseDirectory))
            throw new InvalidDataException($"组件 {component.Id} 的许可路径越出许可目录。");

        return path;
    }

    private static void Require(
        string? value,
        string field,
        ThirdPartyComponent component)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException($"组件 {component.Id} 缺少字段：{field}。");
    }
}

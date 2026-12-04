namespace WithWindows.Core.Notices;

/// <summary>
/// 随应用分发或仅供开发构建使用的第三方组件元数据。
/// </summary>
public sealed class ThirdPartyComponent
{
    public required string Id { get; init; }

    public required string Group { get; init; }

    public required string Name { get; init; }

    public required string Version { get; init; }

    public required string License { get; init; }

    public required string Copyright { get; init; }

    public string? Homepage { get; init; }

    public string? LicenseFile { get; init; }
}

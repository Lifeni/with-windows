param(
    [Parameter(Mandatory = $true)]
    [string]$Destination,

    [switch]$Check
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$appRoot = Join-Path $repoRoot 'src\WithWindows.App'
$catalogPath = Join-Path $appRoot 'Assets\Notices\third-party-notices.json'
$thirdPartyNoticesPath = Join-Path $appRoot 'Assets\THIRD_PARTY_NOTICES.txt'
$sourceLicenseDir = Join-Path $appRoot 'Assets\Notices\Licenses'
$appProjectPath = Join-Path $appRoot 'WithWindows.App.csproj'
$assetsPath = Join-Path $appRoot 'obj\project.assets.json'

if (-not (Test-Path -LiteralPath $catalogPath -PathType Leaf))
{
    throw "缺少第三方许可目录：$catalogPath"
}

if (-not (Test-Path -LiteralPath $appProjectPath -PathType Leaf))
{
    throw "缺少应用项目文件：$appProjectPath"
}

if (-not (Test-Path -LiteralPath $thirdPartyNoticesPath -PathType Leaf))
{
    throw "缺少第三方许可说明：$thirdPartyNoticesPath"
}

$appVersion = [regex]::Match(
    (Get-Content -LiteralPath $appProjectPath -Raw),
    '<Version>([^<]+)</Version>').Groups[1].Value.Trim()
if ([string]::IsNullOrWhiteSpace($appVersion))
{
    throw "无法从项目文件读取 Version：$appProjectPath"
}

if (-not (Test-Path -LiteralPath $assetsPath -PathType Leaf))
{
    throw "找不到项目依赖图：$assetsPath；请先还原 WithWindows.App。"
}

$nugetRoot = $env:NUGET_PACKAGES
if ([string]::IsNullOrWhiteSpace($nugetRoot))
{
    $nugetRoot = Join-Path $env:USERPROFILE '.nuget\packages'
}

if (-not (Test-Path -LiteralPath $nugetRoot -PathType Container))
{
    throw "找不到 NuGet 包缓存：$nugetRoot"
}

$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$appComponent = @($catalog.components | Where-Object { $_.id -eq 'with-windows' })
if ($appComponent.Count -ne 1)
{
    throw "第三方许可目录必须且只能包含一个 with-windows 组件。"
}

if (-not [string]::Equals(
    [string]$appComponent[0].version,
    $appVersion,
    [StringComparison]::OrdinalIgnoreCase))
{
    throw "第三方许可目录中的 with-windows 版本 $($appComponent[0].version) 与项目版本 $appVersion 不一致，请同步更新 $catalogPath。"
}

$assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json -AsHashtable
$resolvedVersions = [System.Collections.Generic.Dictionary[string, string]]::new(
    [StringComparer]::OrdinalIgnoreCase)
foreach ($libraryKey in $assets.libraries.Keys)
{
    [string]$key = $libraryKey
    [int]$separator = $key.IndexOf('/')
    if ($separator -gt 0)
    {
        $resolvedVersions[$key.Substring(0, $separator)] = $key.Substring($separator + 1)
    }
}

foreach ($framework in $assets.project.frameworks.Values)
{
    foreach ($dependency in @($framework.downloadDependencies))
    {
        if ($null -eq $dependency)
        {
            continue
        }

        [string]$name = $dependency.name
        [string]$range = $dependency.version
        $match = [regex]::Match($range, '\d+\.\d+\.\d+(?:[-+][^,\]]+)?')
        if (-not $match.Success)
        {
            throw "无法解析依赖版本：$name $range"
        }

        $resolvedVersions[$name] = $match.Value
    }
}

New-Item -ItemType Directory -Path $Destination -Force | Out-Null
$expected = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

function Resolve-DependencyVersion {
    param(
        [string]$PackageId,
        [string]$DeclaredVersion
    )

    if (-not $resolvedVersions.ContainsKey($PackageId))
    {
        throw "项目依赖图未找到包：$PackageId"
    }

    [string]$resolvedVersion = $resolvedVersions[$PackageId]
    if (-not [string]::IsNullOrWhiteSpace($DeclaredVersion) -and
        $DeclaredVersion -ne 'latest' -and
        -not [string]::Equals(
            $DeclaredVersion,
            $resolvedVersion,
            [StringComparison]::OrdinalIgnoreCase))
    {
        throw "第三方许可目录记录的 $PackageId 版本 $DeclaredVersion 与项目实际依赖 $resolvedVersion 不一致。"
    }

    return $resolvedVersion
}

function Resolve-PackageDirectory {
    param(
        [string]$PackageId,
        [string]$PackageVersion
    )

    $packageRoot = Join-Path $nugetRoot $PackageId.ToLowerInvariant()
    if (-not (Test-Path -LiteralPath $packageRoot -PathType Container))
    {
        throw "找不到 NuGet 包：$PackageId"
    }

    $exact = Join-Path $packageRoot $PackageVersion
    if (-not (Test-Path -LiteralPath $exact -PathType Container))
    {
        throw "找不到 NuGet 包版本：$PackageId $PackageVersion；请先还原项目。"
    }

    return $exact
}

function Copy-LicenseFile {
    param(
        [string]$Source,
        [string]$TargetFile
    )

    if ([IO.Path]::IsPathRooted($TargetFile))
    {
        throw "许可目标必须是相对路径：$TargetFile"
    }

    if (-not (Test-Path -LiteralPath $Source -PathType Leaf))
    {
        throw "许可源文件不存在：$Source"
    }

    $target = Join-Path $Destination $TargetFile
    Copy-Item -LiteralPath $Source -Destination $target -Force
    $null = $expected.Add($TargetFile)
}

$thirdPartyNoticesText = Get-Content -LiteralPath $thirdPartyNoticesPath -Raw
foreach ($component in $catalog.components)
{
    if ($component.id -eq 'with-windows')
    {
        continue
    }

    if ([string]::IsNullOrWhiteSpace([string]$component.packageId))
    {
        throw "第三方许可目录中的组件 $($component.id) 缺少 packageId。"
    }

    $null = Resolve-DependencyVersion `
        -PackageId $component.packageId `
        -DeclaredVersion $component.version

    $linePattern = '(?m)^[ \t]*\d+\.[ \t]+' +
        [regex]::Escape([string]$component.name) + '[ \t]+' +
        [regex]::Escape([string]$component.version) + '[ \t]*\r?$'
    if (-not [regex]::IsMatch($thirdPartyNoticesText, $linePattern))
    {
        throw "THIRD_PARTY_NOTICES.txt 缺少组件 $($component.name) $($component.version) 的当前版本行。"
    }
}

foreach ($component in $catalog.components)
{
    if ($component.repoLicense)
    {
        $source = Join-Path $repoRoot $component.repoLicense
        Copy-LicenseFile -Source $source -TargetFile 'with-windows-LICENSE.txt'
    }

    $resolvedComponentVersions = [System.Collections.Generic.HashSet[string]]::new(
        [StringComparer]::OrdinalIgnoreCase)
    foreach ($licenseSource in @($component.licenseSources))
    {
        if ($null -eq $licenseSource)
        {
            continue
        }

        [string]$resolvedVersion = Resolve-DependencyVersion `
            -PackageId $licenseSource.packageId `
            -DeclaredVersion $licenseSource.packageVersion
        $null = $resolvedComponentVersions.Add($resolvedVersion)
        $packageDirectory = Resolve-PackageDirectory `
            -PackageId $licenseSource.packageId `
            -PackageVersion $resolvedVersion
        $source = Join-Path $packageDirectory $licenseSource.sourcePath
        Copy-LicenseFile -Source $source -TargetFile $licenseSource.targetFile
    }

    if ($resolvedComponentVersions.Count -gt 0 -and
        -not $resolvedComponentVersions.Contains([string]$component.version))
    {
        throw "第三方许可目录中的组件 $($component.id) 版本 $($component.version) 与实际依赖版本不一致。"
    }
}

if (Test-Path -LiteralPath $sourceLicenseDir -PathType Container)
{
    Get-ChildItem -LiteralPath $sourceLicenseDir -File | ForEach-Object {
        Copy-LicenseFile -Source $_.FullName -TargetFile $_.Name
    }
}

if ($Check)
{
    foreach ($component in $catalog.components)
    {
        if ([string]::IsNullOrWhiteSpace($component.licenseFile))
        {
            continue
        }

        $path = Join-Path $Destination $component.licenseFile
        if (-not (Test-Path -LiteralPath $path -PathType Leaf))
        {
            throw "组件 $($component.id) 缺少许可文本：$($component.licenseFile)"
        }
    }
}

Write-Host "第三方许可文本已准备：$Destination（$($expected.Count) 个文件）"

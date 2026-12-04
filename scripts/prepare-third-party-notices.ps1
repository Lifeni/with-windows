param(
    [Parameter(Mandatory = $true)]
    [string]$Destination,

    [switch]$Check
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$appRoot = Join-Path $repoRoot 'src\WithWindows.App'
$catalogPath = Join-Path $appRoot 'Assets\Notices\third-party-notices.json'
$sourceLicenseDir = Join-Path $appRoot 'Assets\Notices\Licenses'

if (-not (Test-Path -LiteralPath $catalogPath -PathType Leaf))
{
    throw "缺少第三方许可目录：$catalogPath"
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

New-Item -ItemType Directory -Path $Destination -Force | Out-Null
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$expected = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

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

    if ($PackageVersion -ne 'latest')
    {
        $exact = Join-Path $packageRoot $PackageVersion
        if (-not (Test-Path -LiteralPath $exact -PathType Container))
        {
            throw "找不到 NuGet 包版本：$PackageId $PackageVersion"
        }

        return $exact
    }

    $versionDirectories = Get-ChildItem -LiteralPath $packageRoot -Directory |
        Sort-Object { [version]$_.Name } -Descending
    if ($versionDirectories.Count -eq 0)
    {
        throw "NuGet 包没有可用版本：$PackageId"
    }

    return $versionDirectories[0].FullName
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

foreach ($component in $catalog.components)
{
    if ($component.repoLicense)
    {
        $source = Join-Path $repoRoot $component.repoLicense
        Copy-LicenseFile -Source $source -TargetFile 'with-windows-LICENSE.txt'
    }

    foreach ($licenseSource in @($component.licenseSources))
    {
        if ($null -eq $licenseSource)
        {
            continue
        }

        $packageDirectory = Resolve-PackageDirectory `
            -PackageId $licenseSource.packageId `
            -PackageVersion $licenseSource.packageVersion
        $source = Join-Path $packageDirectory $licenseSource.sourcePath
        Copy-LicenseFile -Source $source -TargetFile $licenseSource.targetFile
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

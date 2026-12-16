param(
    [string] $SvgPath = (Join-Path $PSScriptRoot "..\assets\icon.svg"),
    [string] $IcoPath = (Join-Path $PSScriptRoot "..\src\WithWindows.App\Assets\with-windows.ico"),
    [string] $BannerLightPath = (Join-Path $PSScriptRoot "..\assets\banner-light.svg"),
    [string] $BannerDarkPath = (Join-Path $PSScriptRoot "..\assets\banner-dark.svg")
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$SvgPath = (Resolve-Path -LiteralPath $SvgPath).Path
$IcoPath = [IO.Path]::GetFullPath($IcoPath)
$BannerLightPath = [IO.Path]::GetFullPath($BannerLightPath)
$BannerDarkPath = [IO.Path]::GetFullPath($BannerDarkPath)
$inkscape = Get-Command inkscape -ErrorAction SilentlyContinue
if (-not $inkscape) {
    throw "找不到 Inkscape 命令行；请先安装 Inkscape 并将其加入 PATH。"
}

$iconSvg = [System.IO.File]::ReadAllText($SvgPath)
$iconMatch = [regex]::Match(
    $iconSvg,
    '(?s)^\s*<svg[^>]*>\s*(.*?)\s*</svg>\s*$')
if (-not $iconMatch.Success) {
    throw "无法解析 SVG：$SvgPath"
}
$iconContent = (($iconMatch.Groups[1].Value -replace "`r`n", "`n") -replace "`n", "`r`n")

foreach ($bannerPath in @($BannerLightPath, $BannerDarkPath)) {
    if (-not (Test-Path -LiteralPath $bannerPath -PathType Leaf)) {
        throw "找不到横幅文件：$bannerPath"
    }

    $banner = [System.IO.File]::ReadAllText($bannerPath)
    $matches = [regex]::Matches(
        $banner,
        '(?s)    <!-- icon:start -->.*?    <!-- icon:end -->')
    if ($matches.Count -ne 1) {
        throw "横幅缺少唯一的 icon:start / icon:end 标记：$bannerPath"
    }

    $replacement = "    <!-- icon:start -->`r`n$iconContent`r`n    <!-- icon:end -->"
    $match = $matches[0]
    $updated = $banner.Substring(0, $match.Index) +
        $replacement +
        $banner.Substring($match.Index + $match.Length)
    if ($updated -cne $banner) {
        [System.IO.File]::WriteAllText(
            $bannerPath,
            $updated,
            [System.Text.UTF8Encoding]::new($false))
    }
}

$tempDirectory = Join-Path (
    [IO.Path]::GetTempPath()) ("with-windows-icon-" + [guid]::NewGuid().ToString("N"))
$tempPng = Join-Path $tempDirectory "icon.png"
New-Item -ItemType Directory -Path $tempDirectory | Out-Null
try {
    & $inkscape.Source $SvgPath `
        --export-type=png `
        "--export-filename=$tempPng" `
        --export-width=256 `
        --export-height=256
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $tempPng -PathType Leaf)) {
        throw "Inkscape 导出 PNG 失败（退出码 $LASTEXITCODE）"
    }

    & dotnet run `
        --project (Join-Path $root "scripts\IconGen\IconGen.csproj") `
        -p:Platform=x64 `
        -- $tempPng $IcoPath
    if ($LASTEXITCODE -ne 0) {
        throw "ICO 生成失败（退出码 $LASTEXITCODE）"
    }
}
finally {
    if (Test-Path -LiteralPath $tempPng -PathType Leaf) {
        Remove-Item -LiteralPath $tempPng -Force
    }
    if (Test-Path -LiteralPath $tempDirectory -PathType Container) {
        Remove-Item -LiteralPath $tempDirectory -Force
    }
}

Write-Output "已更新：$IcoPath"
Write-Output "已同步横幅图标：$BannerLightPath"
Write-Output "已同步横幅图标：$BannerDarkPath"

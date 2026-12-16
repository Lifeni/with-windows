param(
    [Parameter(Mandatory = $true)]
    [string] $ExePath
)

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $ExePath).Path
$logPath = Join-Path (
    [Environment]::GetFolderPath('ApplicationData')) 'WithWindows\log.txt'

$startedAt = Get-Date
$process = Start-Process `
    -FilePath $exe `
    -ArgumentList '--smoke' `
    -WorkingDirectory (Split-Path -Parent $exe) `
    -Wait `
    -PassThru
if ($process.ExitCode -ne 0) {
    throw "发布产物冒烟退出码异常：$($process.ExitCode)"
}

if (-not (Test-Path -LiteralPath $logPath -PathType Leaf)) {
    throw "发布产物未生成日志：$logPath"
}

$completed = $false
foreach ($line in @(Get-Content -LiteralPath $logPath -Encoding UTF8 -Tail 50)) {
    if ($line -match '^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}).*冒烟完成') {
        $timestamp = [DateTime]::ParseExact(
            $Matches[1],
            'yyyy-MM-dd HH:mm:ss',
            [Globalization.CultureInfo]::InvariantCulture)
        if ($timestamp -ge $startedAt.AddSeconds(-1)) {
            $completed = $true
            break
        }
    }
}

if (-not $completed) {
    throw "发布产物日志缺少冒烟完成标记：$logPath"
}

Write-Host "发布产物冒烟通过：$exe"

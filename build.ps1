[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
$appProject = Join-Path $src 'ChecksumMatch\ChecksumMatch.csproj'
$appOutDir = Join-Path $src 'ChecksumMatch\bin\Release'
$appName = 'ChecksumMatch'

# Version is taken from AppInfo.Version.
$appInfoSource = Get-Content -LiteralPath (Join-Path $src 'ChecksumMatch\AppInfo.cs') -Raw -Encoding UTF8
$versionMatch = [regex]::Match($appInfoSource, 'public const string Version\s*=\s*"([^"]+)"')
if (-not $versionMatch.Success) {
    throw 'Не удалось определить версию из AppInfo.cs.'
}
$version = $versionMatch.Groups[1].Value

$manifestPath = Join-Path $src 'ChecksumMatch\app.manifest'
$manifestSource = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
$manifestVersionMatch = [regex]::Match($manifestSource, '<assemblyIdentity[^>]*\bversion="([^"]+)"')
if (-not $manifestVersionMatch.Success) {
    throw 'Не удалось определить версию из app.manifest.'
}
$expectedManifestVersion = "${version}.0"
$manifestVersion = $manifestVersionMatch.Groups[1].Value
if ($manifestVersion -ne $expectedManifestVersion) {
    throw "Версия в app.manifest ($manifestVersion) не совпадает с AppInfo.Version ($expectedManifestVersion)."
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null
Write-Host "Версия: $version" -ForegroundColor DarkGray

Write-Host '1/3 Генерация иконок...' -ForegroundColor Cyan
& (Join-Path $root 'tools\make-icons.ps1') `
    -AppIconPath (Join-Path $src 'ChecksumMatch\Assets\app.ico')

$msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\MSBuild.exe'
if (-not (Test-Path -LiteralPath $msbuild)) {
    $msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
}
if (-not (Test-Path -LiteralPath $msbuild)) {
    throw 'Не найден MSBuild из состава .NET Framework 4.x.'
}

Write-Host '2/3 Сборка ChecksumMatch.exe...' -ForegroundColor Cyan
& $msbuild $appProject '/p:Configuration=Release' '/t:Rebuild' '/nologo' '/v:minimal'
if ($LASTEXITCODE -ne 0) {
    throw "Сборка не удалась (код $LASTEXITCODE)."
}

Write-Host '3/3 Подготовка папки dist...' -ForegroundColor Cyan
Copy-Item -LiteralPath (Join-Path $appOutDir "$appName.exe") -Destination (Join-Path $dist "$appName.exe") -Force

$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $dist "$appName.exe")).Hash.ToLowerInvariant()
Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Value "$hash  $appName.exe" -Encoding Ascii

Write-Host ''
Write-Host 'Готово. Файлы в папке dist:' -ForegroundColor Green
Get-ChildItem -LiteralPath $dist | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize

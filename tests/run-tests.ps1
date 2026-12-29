[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$testProject = Join-Path $PSScriptRoot 'ChecksumMatch.Tests\ChecksumMatch.Tests.csproj'
$testOutDir = Join-Path $PSScriptRoot 'ChecksumMatch.Tests\bin\Release'
$testExe = Join-Path $testOutDir 'ChecksumMatch.Tests.exe'

$msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\MSBuild.exe'
if (-not (Test-Path -LiteralPath $msbuild)) {
    $msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
}
if (-not (Test-Path -LiteralPath $msbuild)) {
    throw 'Не найден MSBuild из состава .NET Framework 4.x.'
}

Write-Host 'Сборка тестов...' -ForegroundColor Cyan
& $msbuild $testProject '/p:Configuration=Release' '/t:Rebuild' '/nologo' '/v:minimal'
if ($LASTEXITCODE -ne 0) {
    throw "Сборка тестов не удалась (код $LASTEXITCODE)."
}

Write-Host 'Запуск тестов...' -ForegroundColor Cyan
& $testExe
if ($LASTEXITCODE -ne 0) {
    throw "Тесты не прошли (код $LASTEXITCODE)."
}

Write-Host 'Все тесты пройдены.' -ForegroundColor Green

# 编译 .NET Framework 4.8 单文件 exe（系统自带 csc.exe）
# 用法: powershell -ExecutionPolicy Bypass -File .\build.ps1

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
$outExe = Join-Path $distDir 'cmcc-edu-guard.exe'

$cscPath = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $cscPath)) { throw "找不到 csc.exe: $cscPath" }

$sourceFiles = Get-ChildItem $srcDir -Filter '*.cs' -Recurse | Sort-Object FullName
if ($sourceFiles.Count -eq 0) { throw 'src 目录里没有 .cs 文件' }

New-Item -ItemType Directory -Path $distDir -Force | Out-Null

$version = '0.0.0'
$versionFile = Join-Path $root 'VERSION'
if (Test-Path $versionFile) { $version = ((Get-Content $versionFile -Raw) -replace '\s', '') }
if (-not $version) { $version = '0.0.0' }
$asmVersion = if ($version -match '^\d+\.\d+\.\d+$') { "$version.0" } else { '0.0.0.0' }

$genDir = Join-Path $env:TEMP 'cmcc-gen'
New-Item -ItemType Directory -Path $genDir -Force | Out-Null
$genFile = Join-Path $genDir 'AppVersion.g.cs'
$genCode = @"
using System.Reflection;

[assembly: AssemblyTitle("CMCC-EDU Guard")]
[assembly: AssemblyProduct("CMCC-EDU Guard")]
[assembly: AssemblyVersion("ASM_VERSION_PLACEHOLDER")]
[assembly: AssemblyFileVersion("ASM_VERSION_PLACEHOLDER")]

namespace CmccEdu
{
    internal static class AppInfo
    {
        public const string Version = "VERSION_PLACEHOLDER";
    }
}
"@
$genCode = $genCode.Replace('ASM_VERSION_PLACEHOLDER', $asmVersion).Replace('VERSION_PLACEHOLDER', $version)
[System.IO.File]::WriteAllText($genFile, $genCode, (New-Object System.Text.UTF8Encoding($false)))

$refList = @(
    'System.dll'
    'System.Core.dll'
    'System.Drawing.dll'
    'System.Security.dll'
    'System.Windows.Forms.dll'
    'System.Web.Extensions.dll'
    'Microsoft.CSharp.dll'
)

$iconPath = Join-Path $root 'assets\app.ico'
$manifestPath = Join-Path $srcDir 'app.manifest'

$cscArgs = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/debug-'
    '/warn:4'
    ('/out:' + $outExe)
    ('/win32icon:' + $iconPath)
    ('/resource:' + $iconPath + ',CmccEdu.app.ico')
)
if (Test-Path $manifestPath) { $cscArgs += ('/win32manifest:' + $manifestPath) }
foreach ($r in $refList) { $cscArgs += ('/r:' + $r) }
foreach ($f in $sourceFiles) { $cscArgs += $f.FullName }
$cscArgs += $genFile

Write-Host ('编译 ' + ($sourceFiles.Count + 1) + ' 个源文件 (v' + $version + ')...')
& $cscPath $cscArgs
if ($LASTEXITCODE -ne 0) { throw ('编译失败，退出码 ' + $LASTEXITCODE) }

$item = Get-Item $outExe
$hash = (Get-FileHash $outExe -Algorithm SHA256).Hash
Write-Host ''
Write-Host ('已生成: ' + $outExe)
Write-Host ('  大小: ' + [math]::Round($item.Length / 1KB, 1) + ' KB')
Write-Host ('  SHA256: ' + $hash)

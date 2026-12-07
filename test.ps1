# 编译并运行单元测试与本地 Mock Portal 集成测试
# 用法: powershell -ExecutionPolicy Bypass -File .\test.ps1

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$cscPath = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $cscPath)) { throw "找不到 csc.exe: $cscPath" }

$outDir = Join-Path $env:TEMP 'cmcc-tests'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$outExe = Join-Path $outDir 'cmcc-edu-tests.exe'

$coreFiles = Get-ChildItem (Join-Path $root 'src\Core') -Filter '*.cs' | Where-Object { $_.Name -ne 'Autostart.cs' }
$netFiles  = Get-ChildItem (Join-Path $root 'src\Net') -Filter '*.cs'
$testFiles = Get-ChildItem (Join-Path $root 'tests') -Filter '*.cs'

$refList = @(
    'System.dll'
    'System.Core.dll'
    'System.Security.dll'
    'System.Web.Extensions.dll'
)

$cscArgs = @(
    '/nologo'
    '/target:exe'
    '/platform:anycpu'
    '/warn:4'
    ('/out:' + $outExe)
)
foreach ($r in $refList) { $cscArgs += ('/r:' + $r) }
foreach ($f in $coreFiles) { $cscArgs += $f.FullName }
foreach ($f in $netFiles)  { $cscArgs += $f.FullName }
foreach ($f in $testFiles) { $cscArgs += $f.FullName }

Write-Host '编译测试套件...'
& $cscPath $cscArgs
if ($LASTEXITCODE -ne 0) { throw ('测试编译失败，退出码 ' + $LASTEXITCODE) }

Write-Host '运行测试...'
& $outExe
if ($LASTEXITCODE -ne 0) { throw ('测试失败，退出码 ' + $LASTEXITCODE) }

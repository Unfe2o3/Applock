param(
    [switch]$SkipUi
)

$ErrorActionPreference = 'Stop'
$testsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$appRoot = Split-Path -Parent $testsDir
$distExe = Join-Path $appRoot 'dist\AppLock.exe'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) {
    throw 'csc.exe from .NET Framework 4.x was not found.'
}

# Build the application first (the harness references it).
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $appRoot 'build.ps1')
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $distExe)) {
    throw 'Application build failed.'
}

# Test target (a tiny WinForms window that writes an activity tick).
$targetOut = Join-Path $testsDir 'TestTarget.exe'
$targetArgs = @('/nologo', '/target:winexe', '/optimize+', '/r:System.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll')
$targetArgs += ('/out:' + $targetOut)
$targetArgs += (Join-Path $testsDir 'TestTarget.cs')
Write-Host 'Building TestTarget.exe ...'
& $csc @targetArgs
if ($LASTEXITCODE -ne 0) { throw 'TestTarget build failed.' }

# The harness loads AppLock at runtime, so keep a copy beside it.
Copy-Item $distExe (Join-Path $testsDir 'AppLock.exe') -Force

# Test harness. The manifest gives the harness the same system-DPI
# awareness as the real application so UI captures match the real product.
$harnessOut = Join-Path $testsDir 'Harness.exe'
$harnessArgs = @('/nologo', '/target:exe', '/platform:anycpu', '/optimize+',
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Xml.dll')
$harnessArgs += ('/r:' + $distExe)
$harnessArgs += ('/win32manifest:' + (Join-Path $appRoot 'app.manifest'))
$harnessArgs += ('/out:' + $harnessOut)
$harnessArgs += (Join-Path $testsDir 'Harness.cs')
Write-Host 'Building Harness.exe ...'
& $csc @harnessArgs
if ($LASTEXITCODE -ne 0) { throw 'Harness build failed.' }

Write-Host ''
Write-Host 'Running core integration tests ...'
& $harnessOut
if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }

if (-not $SkipUi) {
    Write-Host ''
    Write-Host 'Rendering UI screenshots ...'
    & $harnessOut ui (Join-Path $appRoot 'docs')
    if ($LASTEXITCODE -ne 0) { throw 'UI capture failed.' }
}

Write-Host ''
Write-Host 'All tests passed.'

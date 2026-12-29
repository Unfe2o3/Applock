param(
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw 'csc.exe from .NET Framework 4.x was not found. Install .NET Framework 4.8 and try again.'
}

$icon = Join-Path $root 'resources\app.ico'
if (-not (Test-Path $icon)) {
    $python = 'C:\Users\dell\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe'
    if (Test-Path $python) {
        & $python (Join-Path $root 'tools\make_icon.py')
    } else {
        throw 'resources\app.ico is missing. Run tools\make_icon.py with Pillow installed.'
    }
}

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$sources = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }
$output = Join-Path $dist 'AppLock.exe'
$arguments = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/debug-',
    '/warn:4',
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Xml.dll'
)
$arguments += ('/win32icon:' + $icon)
$arguments += ('/win32manifest:' + (Join-Path $root 'app.manifest'))
$arguments += ('/out:' + $output)
$arguments += $sources

Write-Host 'Compiling AppLock.exe ...'
& $csc @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed (csc exit code $LASTEXITCODE)."
}
Write-Host "Built: $output"
Get-Item $output | Select-Object FullName, Length, LastWriteTime

$diagSource = Join-Path $root 'tools\AppLockDiagnostics.cs'
if (Test-Path $diagSource) {
    $diagOutput = Join-Path $dist 'AppLockDiagnostics.exe'
    $diagArguments = @(
        '/nologo',
        '/target:winexe',
        '/platform:anycpu',
        '/optimize+',
        '/debug-',
        '/warn:4',
        '/r:System.dll',
        '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll'
    )
    $diagArguments += ('/win32icon:' + $icon)
    $diagArguments += ('/win32manifest:' + (Join-Path $root 'app.manifest'))
    $diagArguments += ('/out:' + $diagOutput)
    $diagArguments += $diagSource
    Write-Host 'Compiling AppLockDiagnostics.exe ...'
    & $csc @diagArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Diagnostics compilation failed (csc exit code $LASTEXITCODE)."
    }
    Write-Host "Built: $diagOutput"
    Get-Item $diagOutput | Select-Object FullName, Length, LastWriteTime
}

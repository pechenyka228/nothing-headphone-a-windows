$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outDir = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outExe = Join-Path $outDir 'NothingHeadphoneA.exe'
$oldExe = Join-Path $outDir 'NothingHeadphoneA.old.exe'
if (Test-Path $oldExe) { Remove-Item $oldExe -Force -ErrorAction SilentlyContinue }
if (Test-Path $outExe) {
    try { Remove-Item $outExe -Force -ErrorAction Stop }
    catch { Move-Item -LiteralPath $outExe -Destination $oldExe -Force }
}

$sources = @(
    (Join-Path $root 'Program.cs'),
    (Join-Path $root 'Protocol\NothingProtocol.cs'),
    (Join-Path $root 'Bluetooth\Win32Bluetooth.cs'),
    (Join-Path $root 'Settings\AppSettings.cs'),
    (Join-Path $root 'UI\NothingTheme.cs'),
    (Join-Path $root 'UI\EqGraphControl.cs'),
    (Join-Path $root 'UI\TaskbarBatteryWidget.cs'),
    (Join-Path $root 'UI\MainForm.cs')
)

$icoPath = Join-Path $root 'app.ico'
$icoArg = @()
if (Test-Path $icoPath) { $icoArg = @("/win32icon:$icoPath") }

& $csc /nologo /target:winexe /optimize+ /platform:x64 $icoArg `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    /out:$outExe $sources

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Output "Built successfully: $outExe"
Get-Item $outExe | Select-Object FullName, Length, LastWriteTime | Format-Table -AutoSize

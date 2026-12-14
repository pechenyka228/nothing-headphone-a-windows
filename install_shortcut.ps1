$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root 'bin\NothingHeadphoneA.exe'

if (-not (Test-Path $exe)) {
    Write-Output 'Executable not found, building first...'
    & (Join-Path $root 'build.ps1')
}

$desktop = [Environment]::GetFolderPath('Desktop')
$lnkPath = Join-Path $desktop 'Nothing Headphone (a).lnk'

# 1. Create Desktop shortcut
$shell = New-Object -ComObject WScript.Shell
$sc = $shell.CreateShortcut($lnkPath)
$sc.TargetPath = $exe
$sc.WorkingDirectory = Split-Path -Parent $exe
$sc.IconLocation = "$exe,0"
$sc.Description = 'Nothing Headphone (a) — ANC, EQ, Spatial Audio, LDAC & taskbar battery widget'
$sc.Save()

# 2. Register silent Bluetooth auto-launch watcher on Windows login
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Set-ItemProperty -Path $runKey -Name 'NothingHeadphoneA' -Value "`"$exe`" --watch"

# 3. Start background watcher now (if not already running)
$running = Get-Process -Name 'NothingHeadphoneA' -ErrorAction SilentlyContinue
if (-not $running) {
    Start-Process -FilePath $exe -ArgumentList '--watch'
}

Write-Output "Shortcut created: $lnkPath"
Write-Output 'Auto-launch watcher registered in HKCU Run (--watch)'

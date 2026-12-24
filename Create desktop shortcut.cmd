@echo off
setlocal
set "PAPERLESS_SCAN_FOLDER=%~dp0"
powershell.exe -NoProfile -Command "$ErrorActionPreference = 'Stop'; $scanFolder = $env:PAPERLESS_SCAN_FOLDER; $scanExe = [IO.Path]::Combine($scanFolder, 'PaperlessScan.exe'); if (-not [IO.File]::Exists($scanExe)) { throw 'Extract the whole Paperless Scan ZIP before creating the shortcut.' }; $scanDesktop = [Environment]::GetFolderPath('DesktopDirectory'); $scanShell = New-Object -ComObject WScript.Shell; $scanShortcut = $scanShell.CreateShortcut([IO.Path]::Combine($scanDesktop, 'Paperless Scan.lnk')); $scanShortcut.TargetPath = $scanExe; $scanShortcut.WorkingDirectory = $scanFolder; $scanShortcut.IconLocation = $scanExe + ',0'; $scanShortcut.Save(); Write-Host 'Paperless Scan is now on your desktop.'"
if errorlevel 1 (
    pause
    exit /b 1
)

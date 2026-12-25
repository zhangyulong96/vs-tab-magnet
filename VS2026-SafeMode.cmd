@echo off
setlocal
set "TABMAGNET_VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%TABMAGNET_VSWHERE%" (
    echo Visual Studio Installer discovery tool was not found.
    echo Run devenv.exe /SafeMode using the path from your VS 2026 shortcut.
    pause
    exit /b 1
)

powershell.exe -NoLogo -NoProfile -Command "$ErrorActionPreference = 'Stop'; $exe = & $env:TABMAGNET_VSWHERE -latest -prerelease -products '*' -version '[18.0,19.0)' -property productPath; if (!$exe -or !(Test-Path -LiteralPath $exe -PathType Leaf) -or [IO.Path]::GetFileName($exe) -ne 'devenv.exe') { Write-Host 'Visual Studio 2026 was not found.'; exit 1 }; Start-Process -FilePath $exe -ArgumentList '/SafeMode' -WorkingDirectory (Split-Path -LiteralPath $exe)"
if errorlevel 1 (
    echo Run devenv.exe /SafeMode using the path from your VS 2026 shortcut.
    pause
    exit /b 1
)

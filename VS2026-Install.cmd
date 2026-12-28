@echo off
setlocal
set "TABMAGNET_INSTALL_SCRIPT=%~f0"
powershell.exe -NoLogo -NoProfile -Command "$source = [IO.File]::ReadAllText($env:TABMAGNET_INSTALL_SCRIPT); $marker = '# TABMAGNET-' + 'POWERSHELL'; & ([scriptblock]::Create($source.Substring($source.IndexOf($marker)))); exit $LASTEXITCODE"
set "TABMAGNET_INSTALL_RESULT=%ERRORLEVEL%"
echo.
pause
exit /b %TABMAGNET_INSTALL_RESULT%
# TABMAGNET-POWERSHELL
$ErrorActionPreference = 'Stop'
try {
    $folder = Split-Path -Parent $env:TABMAGNET_INSTALL_SCRIPT
    $package = Join-Path $folder 'VSTabMagnet-VS2026.vsix'
    if (!(Test-Path -LiteralPath $package -PathType Leaf)) { throw 'Extract all files from the installation ZIP first.' }
    $finder = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $json = & $finder -products '*' -prerelease -version '[18.0,19.0)' -format json
    if ($LASTEXITCODE -ne 0) { throw 'Visual Studio discovery failed.' }
    $detected = ($json -join "`n") | ConvertFrom-Json
    $instance = $detected | Where-Object { $_.isComplete -and $_.isLaunchable -and $_.instanceId -match '^[a-zA-Z0-9]+$' } |
        Sort-Object { [version]$_.installationVersion } -Descending | Select-Object -First 1
    if (!$instance) { throw 'Visual Studio 2026 was not found.' }
    if (Get-Process -Name devenv -ErrorAction SilentlyContinue) { throw 'Save your files and close Visual Studio before installing.' }
    $ideFolder = Split-Path -Parent $instance.productPath
    $installer = Join-Path $ideFolder 'VSIXInstaller.exe'
    if (!(Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'VSIXInstaller was not found.' }
    $profile = Join-Path $env:LOCALAPPDATA "Microsoft\VisualStudio\18.0_$($instance.instanceId)\Extensions"
    $trialId = 'VSTabMagnet.Experimental.2026.bb290739-9295-4300-937f-94a948a2c54f'
    $trialPresent = $false
    foreach ($file in Get-ChildItem -LiteralPath $profile -Filter extension.vsixmanifest -Recurse -File -ErrorAction SilentlyContinue) {
        [xml]$manifest = Get-Content -LiteralPath $file.FullName -Raw
        if ($manifest.PackageManifest.Metadata.Identity.Id -eq $trialId) { $trialPresent = $true }
    }
    if ($trialPresent) {
        Write-Host 'Removing the experimental package from the regular VS 2026 profile...'
        $result = Start-Process -FilePath $installer -ArgumentList @('/quiet', "/instanceIds:$($instance.instanceId)", "/uninstall:$trialId") -WorkingDirectory $ideFolder -WindowStyle Hidden -Wait -PassThru
        if ($result.ExitCode -ne 0) { throw "Trial removal returned $($result.ExitCode)." }
    }
    $log = Join-Path $folder ('TabMagnet-Install-' + (Get-Date -Format yyyyMMdd-HHmmss) + '.log')
    Write-Host 'Installing Tab Magnet into the regular Visual Studio 2026 profile...'
    $result = Start-Process -FilePath $installer -ArgumentList @('/quiet', "/instanceIds:$($instance.instanceId)", ('/logFile:"' + $log + '"'), ('"' + $package + '"')) -WorkingDirectory $ideFolder -WindowStyle Hidden -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Installation returned $($result.ExitCode). Log: $log" }
    Write-Host 'Installed. Start Visual Studio 2026 using your usual shortcut.'
    exit 0
} catch {
    Write-Host $_.Exception.Message
    exit 1
}

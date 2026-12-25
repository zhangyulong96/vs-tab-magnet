@echo off
setlocal
set "TABMAGNET_EXPERIMENT_LAUNCHER=%~f0"
set "TABMAGNET_EXPERIMENT_MODE=%~1"
powershell.exe -NoLogo -NoProfile -Command "$source = [IO.File]::ReadAllText($env:TABMAGNET_EXPERIMENT_LAUNCHER); $marker = '# TABMAGNET-' + 'POWERSHELL'; & ([scriptblock]::Create($source.Substring($source.IndexOf($marker)))); exit $LASTEXITCODE"
set "TABMAGNET_EXPERIMENT_RESULT=%ERRORLEVEL%"
if not "%TABMAGNET_EXPERIMENT_RESULT%"=="0" pause
exit /b %TABMAGNET_EXPERIMENT_RESULT%
# TABMAGNET-POWERSHELL
$ErrorActionPreference = 'Stop'
try {
    $suffix = 'TabMagnet2026Exp'
    $extensionId = 'VSTabMagnet.Experimental.2026.bb290739-9295-4300-937f-94a948a2c54f'
    $folder = Split-Path -Parent $env:TABMAGNET_EXPERIMENT_LAUNCHER
    $remove = $env:TABMAGNET_EXPERIMENT_MODE -eq '/uninstall'
    $vsix = Join-Path $folder 'VSTabMagnet-VS2026-Experiment.vsix'
    if (!$remove -and !(Test-Path -LiteralPath $vsix -PathType Leaf)) { throw 'Extract all files from the trial ZIP first.' }

    $installerFolder = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    $vswhere = Join-Path $installerFolder 'vswhere.exe'
    if (!(Test-Path -LiteralPath $vswhere -PathType Leaf)) { throw 'Visual Studio Installer was not found.' }
    $instancesJson = & $vswhere -products '*' -prerelease -version '[18.0,19.0)' -format json
    if ($LASTEXITCODE -ne 0) { throw "VS discovery failed with exit code $LASTEXITCODE." }
    $detected = ($instancesJson -join "`n") | ConvertFrom-Json
    $instance = $detected | Where-Object {
        $_.isComplete -and $_.isLaunchable -and $_.instanceId -match '^[0-9a-zA-Z]+$' -and
        [IO.Path]::GetFileName($_.productPath) -ieq 'devenv.exe'
    } | Sort-Object { [version]$_.installationVersion } -Descending | Select-Object -First 1
    if (!$instance) { throw 'No Visual Studio 2026 IDE installation was found.' }

    $ide = $instance.productPath
    $ideFolder = Split-Path -Parent $ide
    $profile = Join-Path $env:LOCALAPPDATA "Microsoft\VisualStudio\18.0_$($instance.instanceId)$suffix"
    $extensions = Join-Path $profile 'Extensions'
    $expectedVersion = '0.2.12'
    function Test-TrialInstallation {
        if (!(Test-Path -LiteralPath $extensions -PathType Container)) { return $false }
        foreach ($file in Get-ChildItem -LiteralPath $extensions -Filter 'extension.vsixmanifest' -File -Recurse) {
            [xml]$metadata = Get-Content -LiteralPath $file.FullName -Raw
            if ($metadata.PackageManifest.Metadata.Identity.Id -eq $extensionId -and
                ($remove -or $metadata.PackageManifest.Metadata.Identity.Version -eq $expectedVersion)) { return $true }
        }
        return $false
    }

    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $installed = Test-TrialInstallation
    if ($remove -and !$installed) {
        Write-Host 'The trial extension is already absent from the experimental profile.'
        exit 0
    }
    $running = Get-Process -Name devenv -ErrorAction SilentlyContinue | Where-Object { !$_.Path -or $_.Path -eq $ide }
    if ($running) { throw 'Save your work and close Visual Studio 2026 before preparing the trial profile.' }

    if ($remove -or !$installed) {
        $installer = Join-Path $installerFolder 'resources\app\ServiceHub\Services\Microsoft.VisualStudio.Setup.Service\VSIXInstaller.exe'
        if (!(Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'The Visual Studio setup service VSIXInstaller was not found.' }
        $sku = $instance.productId -replace '^Microsoft\.VisualStudio\.Product\.', ''
        if ($sku -eq 'Professional') { $sku = 'Pro' }
        $culture = [Globalization.CultureInfo]::CurrentUICulture.Name
        $installLog = Join-Path $folder "TabMagnet-Install-$stamp.log"
        $operation = if ($remove) { "/uninstall:$extensionId" } else { '"' + $vsix + '"' }
        $arguments = @('/quiet', '/noep', "/rootSuffix:$suffix", ('/appidinstallpath:"' + $ide + '"'),
            ('/appidname:"' + $instance.displayName + '"'), "/skuName:$sku", "/skuVersion:$($instance.installationVersion)",
            "/culture:$culture", ('/logFile:"' + $installLog + '"'), $operation)
        Write-Host "Running the VSIX installer for the $suffix profile of Visual Studio $($instance.installationVersion)..."
        $started = Get-Date
        $install = Start-Process -FilePath $installer -ArgumentList $arguments -WorkingDirectory (Split-Path -Parent $installer) -WindowStyle Hidden -Wait -PassThru
        if (!(Test-Path -LiteralPath $installLog)) {
            $defaultLog = Get-ChildItem -LiteralPath $env:TEMP -Filter 'dd_VSIXInstaller_*.log' -File -ErrorAction SilentlyContinue |
                Where-Object { $_.LastWriteTime -ge $started -and (Select-String -LiteralPath $_.FullName -Pattern "/rootSuffix:$suffix" -SimpleMatch -Quiet) } |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($defaultLog) { Copy-Item -LiteralPath $defaultLog.FullName -Destination $installLog }
        }
        if (Test-Path -LiteralPath $installLog) { Write-Host "Installer log: $installLog" }
        if ($install.ExitCode -ne 0) { throw "The trial installer returned $($install.ExitCode)." }
        if ($remove) {
            if (Test-TrialInstallation) { throw 'The trial extension is still present in the experimental profile.' }
            Write-Host 'The trial extension was uninstalled from the experimental profile.'
            exit 0
        }
        if (!(Test-TrialInstallation)) { throw "The trial package was not found in the expected profile: $profile" }
    }

    $refreshLog = Join-Path $folder "TabMagnet-Refresh-$stamp.xml"
    $console = Join-Path $ideFolder 'devenv.com'
    if (!(Test-Path -LiteralPath $console -PathType Leaf)) { $console = $ide }
    $refreshArguments = @('/RootSuffix', $suffix, '/UpdateConfiguration', '/Log', ('"' + $refreshLog + '"'))
    Write-Host "Refreshing extension registration in $suffix..."
    Write-Host "Configuration log: $refreshLog"
    $refresh = Start-Process -FilePath $console -ArgumentList $refreshArguments -WorkingDirectory $ideFolder -WindowStyle Hidden -Wait -PassThru
    if ($refresh.ExitCode -ne 0) { throw "The experimental configuration refresh returned $($refresh.ExitCode)." }

    $log = Join-Path $folder "TabMagnet-Activity-$stamp.xml"
    $sample = Join-Path $folder 'MagnetSample.h'
    $arguments = @('/NoSplash', '/RootSuffix', $suffix, '/ResetSkipPkgs', ('"' + $sample + '"'), '/Log', ('"' + $log + '"'))
    $env:TABMAGNET_RUN_EXPERIMENT = '1'
    Start-Process -FilePath $ide -WorkingDirectory $ideFolder -ArgumentList $arguments
    exit 0
} catch {
    Write-Host $_.Exception.Message
    exit 1
}

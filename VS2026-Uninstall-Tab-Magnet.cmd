@echo off
setlocal
set "TABMAGNET_RECOVERY_SCRIPT=%~f0"
powershell.exe -NoLogo -NoProfile -Command "$source = [IO.File]::ReadAllText($env:TABMAGNET_RECOVERY_SCRIPT); $marker = '# TABMAGNET-' + 'POWERSHELL'; & ([scriptblock]::Create($source.Substring($source.IndexOf($marker)))); exit $LASTEXITCODE"
set "TABMAGNET_RECOVERY_RESULT=%ERRORLEVEL%"
echo.
pause
exit /b %TABMAGNET_RECOVERY_RESULT%
# TABMAGNET-POWERSHELL
$ErrorActionPreference = 'Stop'
try {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (!(Test-Path -LiteralPath $vswhere -PathType Leaf)) {
        throw 'Visual Studio Installer discovery tool was not found.'
    }

    $instancesJson = & $vswhere -products '*' -prerelease -version '[18.0,19.0)' -format json
    if ($LASTEXITCODE -ne 0) { throw "VS discovery failed with exit code $LASTEXITCODE." }
    $detected = ($instancesJson -join "`n") | ConvertFrom-Json
    $instances = @($detected | Where-Object {
        $_.isComplete -and $_.isLaunchable -and $_.instanceId -match '^[0-9a-zA-Z]+$' -and
        [IO.Path]::GetFileName($_.productPath) -ieq 'devenv.exe'
    })
    if ($instances.Count -eq 0) { throw 'No Visual Studio 2026 IDE installation was found.' }

    $idePaths = @($instances | ForEach-Object { $_.productPath })
    $running = Get-Process -Name devenv -ErrorAction SilentlyContinue | Where-Object {
        !$_.Path -or $_.Path -in $idePaths
    }
    if ($running) { throw 'Save your files and close Visual Studio 2026, then run this launcher again.' }

    $failed = $false
    foreach ($instance in $instances) {
        $ideDirectory = Split-Path -Parent $instance.productPath
        $installer = Join-Path $ideDirectory 'VSIXInstaller.exe'
        if (!(Test-Path -LiteralPath $installer -PathType Leaf)) {
            Write-Host "VSIXInstaller was not found for instance $($instance.instanceId)."
            $failed = $true
            continue
        }

        $log = Join-Path $env:TEMP "TabMagnet-Uninstall-$($instance.instanceId)-$(Get-Date -Format yyyyMMdd-HHmmss).log"
        $arguments = @('/quiet', '/uninstall:VSTabMagnet.cc396934-a14b-4229-a6d5-85af01c64532',
            "/instanceIds:$($instance.instanceId)", ('/logFile:"' + $log + '"'))
        Write-Host "Removing Tab Magnet from Visual Studio 2026 instance $($instance.instanceId)..."
        $result = Start-Process -FilePath $installer -ArgumentList $arguments -WorkingDirectory $ideDirectory -WindowStyle Hidden -Wait -PassThru
        if ($result.ExitCode -eq 0) {
            Write-Host 'Tab Magnet was uninstalled. Start Visual Studio normally.'
        } else {
            Write-Host "VSIXInstaller returned $($result.ExitCode)."
            Write-Host "Installer log: $log"
            $failed = $true
        }
    }
    if ($failed) { exit 1 }
    exit 0
} catch {
    Write-Host $_.Exception.Message
    exit 1
}

param(
    [string]$VisualStudioPath,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts'),
    [string]$SdkRoot,
    [switch]$ExperimentalVS2026,
    [switch]$VS2026
)

$ErrorActionPreference = 'Stop'
if ($ExperimentalVS2026 -and $VS2026) { throw 'Choose either VS2026 or ExperimentalVS2026.' }

if (!$VisualStudioPath) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $VisualStudioPath = & $vswhere -products '*' -version '[17.0,18.0)' -latest -property installationPath
    if (!$VisualStudioPath) {
        throw 'Visual Studio 2022 is required to build the extension.'
    }
}

$ide = Join-Path $VisualStudioPath 'Common7\IDE'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $VisualStudioPath 'MSBuild\Current\Bin\Roslyn\csc.exe'
$msbuild = Join-Path $VisualStudioPath 'MSBuild\Current\Bin\amd64\MSBuild.exe'
$sourceDirectory = Join-Path $PSScriptRoot 'src'
$packagingDirectory = Join-Path $PSScriptRoot 'packaging'
$buildDirectory = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'obj') -Force).FullName
$dll = Join-Path $buildDirectory 'RelatedTabs.dll'
$references = @(
    (Join-Path $ide 'PublicAssemblies\Microsoft.VisualStudio.Shell.15.0.dll'),
    (Join-Path $ide 'PublicAssemblies\Microsoft.VisualStudio.Shell.Framework.dll'),
    (Join-Path $ide 'PublicAssemblies\Microsoft.VisualStudio.Interop.dll'),
    (Join-Path $ide 'PublicAssemblies\Microsoft.VisualStudio.Threading.17.x\Microsoft.VisualStudio.Threading.dll'),
    (Join-Path $framework 'WPF\WindowsBase.dll'),
    (Join-Path $framework 'WPF\PresentationCore.dll'),
    (Join-Path $framework 'WPF\PresentationFramework.dll'),
    (Join-Path $framework 'WPF\UIAutomationTypes.dll'),
    (Join-Path $framework 'WPF\UIAutomationProvider.dll'),
    (Join-Path $framework 'System.Xaml.dll'),
    (Join-Path $framework 'System.Windows.Forms.dll'),
    (Join-Path $framework 'System.Drawing.dll'),
    (Join-Path $framework 'System.Xml.Linq.dll')
)

foreach ($dependency in @($compiler, "$compiler.config", $msbuild) + $references) {
    if (!(Test-Path -LiteralPath $dependency -PathType Leaf)) {
        throw "Missing build dependency: $dependency"
    }
}

$arguments = @('/nologo', '/target:library', '/optimize+', '/deterministic+', '/warnaserror', "/out:$dll")
if ($ExperimentalVS2026) { $arguments += '/define:TABMAGNET_EXPERIMENT' }
if ($VS2026) { $arguments += '/define:TABMAGNET_VS2026' }
$arguments += $references | ForEach-Object { "/reference:$_" }
$arguments += Join-Path $sourceDirectory 'RelatedTabsPackage.cs'
$arguments += Join-Path $sourceDirectory 'TabRules.cs'
$arguments += Join-Path $sourceDirectory 'GroupedTabPresentation.cs'
$arguments += Join-Path $sourceDirectory 'MagnetOptions.cs'
$arguments += Join-Path $sourceDirectory 'TabAppearance.cs'
$arguments += Join-Path $sourceDirectory 'LanguageResources.cs'
$arguments += Join-Path $sourceDirectory 'SuffixColorEditor.cs'
$arguments += Join-Path $sourceDirectory 'TabHeaderTemplate.cs'
$arguments += Join-Path $sourceDirectory 'SettingsPreview.cs'
$englishResource = Join-Path $sourceDirectory 'Languages\en.xml'
$arguments += "/resource:$englishResource,TabMagnet.Languages.en.xml"
& $compiler @arguments
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE."
}

$outputPath = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
if (!$SdkRoot) {
    $sdkVersion = '17.11.439'
    $sdkFolder = Join-Path $buildDirectory "VSSDK.$sdkVersion"
    $SdkRoot = Join-Path $sdkFolder 'tools\vssdk'
    if (!(Test-Path -LiteralPath (Join-Path $SdkRoot 'Microsoft.VsSDK.targets'))) {
        $packagePath = Join-Path $buildDirectory "VSSDK.$sdkVersion.zip"
        $url = "https://api.nuget.org/v3-flatcontainer/microsoft.vssdk.buildtools/$sdkVersion/microsoft.vssdk.buildtools.$sdkVersion.nupkg"
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $packagePath -TimeoutSec 90
        Expand-Archive -LiteralPath $packagePath -DestinationPath $sdkFolder -Force
    }
}
$SdkRoot = (Resolve-Path -LiteralPath $SdkRoot).Path

$manifest = Get-Content -LiteralPath (Join-Path $packagingDirectory 'extension.template.vsixmanifest') -Raw
$registration = Join-Path $packagingDirectory 'RelatedTabs.pkgdef'
$target = 'VS2022'
$versionRange = '[17.0,18.0)'
if ($VS2026) {
    $target = 'VS2026'
    $versionRange = '[18.0,19.0)'
}
if ($ExperimentalVS2026) {
    $target = 'VS2026-Experiment'
    $versionRange = '[18.0,19.0)'
    $releaseId = 'cc396934-a14b-4229-a6d5-85af01c64532'
    $experimentId = 'bb290739-9295-4300-937f-94a948a2c54f'
    $manifest = $manifest.Replace("VSTabMagnet.$releaseId", "VSTabMagnet.Experimental.2026.$experimentId")
    $manifest = $manifest.Replace('<DisplayName>Tab Magnet</DisplayName>', '<DisplayName>Tab Magnet (VS 2026 experiment)</DisplayName>')
    $pkgdef = (Get-Content -LiteralPath $registration -Raw).Replace($releaseId, $experimentId)
    $registration = Join-Path $buildDirectory 'VS2026-Experiment.pkgdef'
    [IO.File]::WriteAllText($registration, $pkgdef)
}
$sourceManifest = Join-Path $buildDirectory "$target.vsixmanifest"
[IO.File]::WriteAllText($sourceManifest, $manifest.Replace('@VersionRange@', $versionRange))
$destination = Join-Path $outputPath "VSTabMagnet-$target.vsix"
$fileManifest = Join-Path $buildDirectory "$target.files.xml"
$project = Join-Path $packagingDirectory 'Package.proj'
& $msbuild $project /nologo /verbosity:minimal "/p:SdkRoot=$SdkRoot" "/p:SourceManifest=$sourceManifest" "/p:FileManifest=$fileManifest" "/p:TargetVsix=$destination" "/p:RegistrationFile=$registration" "/p:ExtensionAssembly=$dll"
if ($LASTEXITCODE -ne 0) {
    throw "VSIX packaging for $target failed with exit code $LASTEXITCODE."
}
Get-Item -LiteralPath $destination

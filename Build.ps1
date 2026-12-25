param(
    [string]$VisualStudioPath,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts'),
    [string]$SdkRoot
)

$ErrorActionPreference = 'Stop'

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
$dll = Join-Path $PSScriptRoot 'RelatedTabs.dll'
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
    (Join-Path $framework 'System.Xml.Linq.dll')
)

foreach ($dependency in @($compiler, "$compiler.config", $msbuild) + $references) {
    if (!(Test-Path -LiteralPath $dependency -PathType Leaf)) {
        throw "Missing build dependency: $dependency"
    }
}

$arguments = @('/nologo', '/target:library', '/optimize+', '/deterministic+', '/warnaserror', "/out:$dll")
$arguments += $references | ForEach-Object { "/reference:$_" }
$arguments += Join-Path $PSScriptRoot 'RelatedTabsPackage.cs'
$arguments += Join-Path $PSScriptRoot 'TabRules.cs'
$arguments += Join-Path $PSScriptRoot 'GroupedTabPresentation.cs'
$arguments += Join-Path $PSScriptRoot 'MagnetOptions.cs'
$arguments += Join-Path $PSScriptRoot 'TabAppearance.cs'
$arguments += Join-Path $PSScriptRoot 'LanguageResources.cs'
$arguments += Join-Path $PSScriptRoot 'SuffixColorEditor.cs'
$arguments += Join-Path $PSScriptRoot 'TabHeaderTemplate.cs'
$arguments += Join-Path $PSScriptRoot 'SettingsPreview.cs'
$englishResource = Join-Path $PSScriptRoot 'Languages\en.xml'
$arguments += "/resource:$englishResource,TabMagnet.Languages.en.xml"
& $compiler @arguments
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE."
}

$buildDirectory = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'obj') -Force).FullName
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

$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'extension.template.vsixmanifest') -Raw
$versions = [ordered]@{
    '2022' = '[17.0,18.0)'
    '2026' = '[18.0,19.0)'
}

foreach ($version in $versions.Keys) {
    $sourceManifest = Join-Path $buildDirectory "VS$version.vsixmanifest"
    [IO.File]::WriteAllText($sourceManifest, $manifest.Replace('@VersionRange@', $versions[$version]))
    $destination = Join-Path $outputPath "VSTabMagnet-VS$version.vsix"
    $fileManifest = Join-Path $buildDirectory "VS$version.files.xml"
    $project = Join-Path $PSScriptRoot 'Package.proj'
    & $msbuild $project /nologo /verbosity:minimal "/p:SdkRoot=$SdkRoot" "/p:SourceManifest=$sourceManifest" "/p:FileManifest=$fileManifest" "/p:TargetVsix=$destination"
    if ($LASTEXITCODE -ne 0) {
        throw "VSIX packaging for Visual Studio $version failed with exit code $LASTEXITCODE."
    }
    Get-Item -LiteralPath $destination
}

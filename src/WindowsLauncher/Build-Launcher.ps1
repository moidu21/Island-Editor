param(
    [Parameter(Mandatory)][string]$Intermediate,
    [Parameter(Mandatory)][string]$SdkDirectory,
    [Parameter(Mandatory)][version]$Version,
    [string]$Packages
)
$ErrorActionPreference = 'Stop'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Install Visual Studio Build Tools with Desktop development with C++ to publish the Windows launcher.' }
$sdkRoot = [IO.Path]::GetFullPath((Join-Path $SdkDirectory '..\..\..'))
$roots = @(Join-Path $sdkRoot 'packs\Microsoft.NETCore.App.Host.win-x64')
if ($Packages) { $roots += Join-Path $Packages 'microsoft.netcore.app.host.win-x64' }
$packs = foreach ($root in $roots) {
    if (Test-Path -LiteralPath $root) { Get-ChildItem -LiteralPath $root -Directory -Filter '8.0.*' }
}
$native = $packs | Where-Object { $_.Name -match '^8\.0\.\d+$' } |
    Sort-Object { [version]$_.Name } -Descending | ForEach-Object { Join-Path $_.FullName 'runtimes\win-x64\native' } |
    Where-Object { Test-Path -LiteralPath (Join-Path $_ 'nethost.dll') } | Select-Object -First 1
if (!$native) { throw 'Microsoft.NETCore.App.Host.win-x64 8.0 is required to build the Windows launcher.' }
$null = New-Item -ItemType Directory -Force -Path $Intermediate
Push-Location -LiteralPath $Intermediate
try {
    $parts = @($Version.Major, $Version.Minor, [Math]::Max(0,$Version.Build), [Math]::Max(0,$Version.Revision))
    @("#define LAUNCHER_VERSION $($parts -join ',')", "#define LAUNCHER_VERSION_STRING `"$Version`"") |
        Set-Content -LiteralPath LauncherVersion.h -Encoding ASCII
    & (Join-Path $PSScriptRoot 'Compile.cmd') (Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat') $native
    if ($LASTEXITCODE -ne 0) { throw 'Windows launcher compilation failed.' }
    Copy-Item -LiteralPath (Join-Path $native 'nethost.dll') -Destination .
} finally { Pop-Location }

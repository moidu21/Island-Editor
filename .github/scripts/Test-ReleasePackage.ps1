param([Parameter(Mandatory)][string]$Path)

$ErrorActionPreference = 'Stop'

function Read-EntryBytes([IO.Compression.ZipArchiveEntry]$Entry) {
    $stream = $Entry.Open()
    $copy = [IO.MemoryStream]::new()
    try {
        $stream.CopyTo($copy)
        return ,$copy.ToArray()
    } finally { $stream.Dispose(); $copy.Dispose() }
}

function Assert-NoRuntime([IO.Compression.ZipArchive]$Archive) {
    # A .NET apphost stores an eight-byte bundle header offset immediately before this marker.
    # An ordinary framework-dependent apphost has a zero offset.
    $encoding = [Text.Encoding]::Latin1
    $marker = $encoding.GetString([Convert]::FromHexString('8B1202B96A612038727B930214D7A03213F5B9E6EFAE3318EE3B2DCE24B36AAE'))
    foreach ($entry in $Archive.Entries) {
        if ($entry.Name -in @('coreclr.dll','clrjit.dll','hostfxr.dll','hostpolicy.dll','System.Private.CoreLib.dll','PresentationFramework.dll','dotnet.exe') -or
            $entry.Name -match '^(windowsdesktop-runtime|dotnet-runtime|dotnet-sdk|aspnetcore-runtime)-.*\.(exe|msi|zip)$') {
            throw "Composant .NET embarqué dans $($entry.FullName)."
        }
        if ($entry.Name -notlike '*.exe') { continue }
        $bytes = Read-EntryBytes $entry
        $image = $encoding.GetString($bytes)
        $offset = $image.IndexOf($marker, [StringComparison]::Ordinal)
        if ($offset -lt 8) { continue }
        $header = [BitConverter]::ToInt64($bytes, $offset - 8)
        if ($header -eq 0) { continue }
        if ($header -lt 0 -or $header -ge $bytes.Length) { throw "En-tête de bundle illisible dans $($entry.FullName)." }
        if ($image.IndexOf('System.Private.CoreLib.dll', [int]$header, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "Runtime .NET intégré à l’exécutable $($entry.FullName)."
        }
    }
}

function Assert-SharedFramework([IO.Compression.ZipArchive]$Archive, [string]$App, [string]$Framework) {
    $configs = @($Archive.Entries | Where-Object Name -eq "$App.runtimeconfig.json")
    if ($configs.Count -ne 1) { throw "Configuration .NET manquante ou ambiguë pour $App." }
    $config = $configs[0]
    $options = ([Text.Encoding]::UTF8.GetString((Read-EntryBytes $config)) | ConvertFrom-Json).runtimeOptions
    $refs = @($options.framework) + @($options.frameworks)
    if ($options.includedFrameworks -or !($refs | Where-Object { $_.name -eq $Framework -and $_.version -like '8.0.*' })) {
        throw "$App doit référencer le framework partagé $Framework 8.0."
    }
    return $config.FullName.Substring(0, $config.FullName.Length - $config.Name.Length)
}

$package = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Path).Path)
try {
    Assert-NoRuntime $package
    $root = Assert-SharedFramework $package 'Anno1800IslandTool.UI' 'Microsoft.WindowsDesktop.App'
    foreach ($name in 'Anno1800IslandTool.UI.exe','Anno1800IslandTool.UI.dll','nethost.dll','Anno1800IslandTool.Pipeline.dll') {
        if (!$package.GetEntry($root + $name)) { throw "$name manque dans le ZIP de release." }
    }
    # Inspect the copy of the tool that the published editor actually installs.
    $pipeline = [Reflection.Assembly]::Load((Read-EntryBytes ($package.GetEntry($root + 'Anno1800IslandTool.Pipeline.dll'))))
    $stream = $pipeline.GetManifestResourceStream('Anno1800IslandTool.Pipeline.Resources.RdaConsole-win-x64.zip')
    if (!$stream) { throw 'Archive RdaConsole introuvable dans la DLL publiée.' }
    try {
        $rda = [IO.Compression.ZipArchive]::new($stream)
        try {
            Assert-NoRuntime $rda
            $null = Assert-SharedFramework $rda 'RdaConsole' 'Microsoft.NETCore.App'
        } finally { $rda.Dispose() }
    } finally { $stream.Dispose() }
} finally { $package.Dispose() }

Write-Host "ZIP vérifié : l’éditeur et RdaConsole utilisent le runtime .NET 8 du poste."

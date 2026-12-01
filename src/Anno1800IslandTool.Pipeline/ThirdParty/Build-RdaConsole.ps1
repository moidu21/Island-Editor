# Rebuild the framework-dependent RDA helper from the upstream v1.2 checkout.
param([Parameter(Mandatory)][string]$SourceDirectory, [Parameter(Mandatory)][string]$WorkDirectory)
$ErrorActionPreference = 'Stop'
$revision = git -C $SourceDirectory rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $revision -ne '4c284ca885e0429d6490b8ab6dc950f4d2f738d8') { throw 'Expected anno-mods/RdaConsole v1.2.' }
$upstream = Join-Path $SourceDirectory 'RdaConsole'
$work = New-Item -ItemType Directory -Path $WorkDirectory
Copy-Item -Path (Join-Path $upstream '*.cs') -Destination $work
Copy-Item -LiteralPath (Join-Path $upstream 'lib') -Destination $work -Recurse
[xml]$project = Get-Content -LiteralPath (Join-Path $upstream 'RdaConsole.csproj') -Raw
$project.Project.PropertyGroup.TargetFramework = 'net8.0'
$references = $project.SelectSingleNode('//ItemGroup[Reference]')
$zip = $project.CreateElement('Reference')
$zip.SetAttribute('Include','ICSharpCode.SharpZipLib')
$hint = $project.CreateElement('HintPath')
$hint.InnerText = 'lib\ICSharpCode.SharpZipLib.dll'
[void]$zip.AppendChild($hint)
[void]$references.AppendChild($zip)
$file = Join-Path $work 'RdaConsole.csproj'
$project.Save($file)
$output = Join-Path $work 'publish'
& dotnet publish $file -c Release -r win-x64 --self-contained false -o $output -p:DebugType=None -p:NuGetAudit=false -m:1 -nr:false
if ($LASTEXITCODE -ne 0) { throw 'RdaConsole build failed.' }
$archive = Join-Path $work 'RdaConsole-win-x64.zip'
Compress-Archive -Path (Join-Path $output '*') -DestinationPath $archive
Get-FileHash $archive

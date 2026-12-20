# Makes the Microsoft Store package (MSIX) from the folder that tools/package.ps1 made. The Store signs it.
# Use: pwsh tools/package-store.ps1 -Version 0.2.0 [-Out folder]
# STORE_IDENTITY_NAME, STORE_PUBLISHER and STORE_PUBLISHER_NAME come from Partner Center, under Product identity.
# Without them it makes a test package, which the Store refuses.
param([Parameter(Mandatory)][string]$Version, [string]$Out = "$PSScriptRoot/../artifacts/package")
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/.."
$folder = Join-Path $Out "Tapewright-$Version-portable-win-x64"
if (-not (Test-Path "$folder/Tapewright.exe")) { throw "Run tools/package.ps1 -Version $Version first." }

# The Store wants three numbers that only go up, the first not 0, and a last one of 0. So 0.2.1-beta.3 becomes 1.2.1303.0.
if ($Version -notmatch '^(\d+)\.(\d+)\.(\d+)(?:-(alpha|beta|rc|dev)(?:\.(\d+))?)?$') { throw "$Version cannot be made into a Store version" }
$stage = $Matches[4] ? @{ dev = 0; alpha = 0; beta = 300; rc = 600 }[$Matches[4]] + [int]$Matches[5] : 999
if ([int]$Matches[5] -gt 299 -or [int]$Matches[3] -gt 64) { throw "$Version does not fit in a Store version" }
$number = "$([int]$Matches[1] + 1).$($Matches[2]).$([int]$Matches[3] * 1000 + $stage).0"

$given = @($env:STORE_IDENTITY_NAME, $env:STORE_PUBLISHER, $env:STORE_PUBLISHER_NAME | Where-Object { $_ }).Count
if ($given -notin 0, 3) { throw 'Set all three of STORE_IDENTITY_NAME, STORE_PUBLISHER and STORE_PUBLISHER_NAME, or none.' }
$words = $given ? @{ IDENTITY = $env:STORE_IDENTITY_NAME; PUBLISHER = $env:STORE_PUBLISHER; PUBLISHERNAME = $env:STORE_PUBLISHER_NAME; NAME = 'Tapewright' } :
    @{ IDENTITY = 'Tapewright.Test'; PUBLISHER = 'CN=Tapewright Test'; PUBLISHERNAME = 'Tapewright Test'; NAME = 'Tapewright (test)' }
$words.VERSION = $number

$kit = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/10.*/x64/makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $kit) { throw 'The Windows SDK is missing.' }
$layout = Join-Path $Out "store-$Version"
if (Test-Path $layout) { throw "$layout already exists. Remove it first." }
Copy-Item $folder $layout -Recurse
Copy-Item "$root/packaging/images" $layout -Recurse
$manifest = Get-Content "$root/packaging/AppxManifest.xml" -Raw
foreach ($word in $words.GetEnumerator()) { $manifest = $manifest.Replace("#$($word.Key)#", [Security.SecurityElement]::Escape($word.Value)) }
Set-Content "$layout/AppxManifest.xml" $manifest

$config = Join-Path $Out 'priconfig.xml'
& "$($kit.Directory)/makepri.exe" createconfig /cf $config /dq en-US /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri failed' }
# Only the pictures have variants. One index for all of them, not one per language or scale.
$index = [xml](Get-Content $config)
$index.SelectNodes('//packaging') | ForEach-Object { [void]$_.ParentNode.RemoveChild($_) }
$index.Save($config)
& "$($kit.Directory)/makepri.exe" new /pr $layout /cf $config /mn "$layout/AppxManifest.xml" /of "$layout/resources.pri" /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri failed' }

$package = Join-Path $Out ($given ? "Tapewright-$Version-store-x64.msix" : "Tapewright-$Version-test-x64.msix")
& $kit.FullName pack /d $layout /p $package /o | Select-Object -Last 2
if ($LASTEXITCODE) { throw 'makeappx failed' }
Remove-Item $layout -Recurse
Remove-Item $config
"$package  version $number  $([math]::Round((Get-Item $package).Length / 1MB)) MB"

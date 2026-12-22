# Makes a folder and a zip that run on any 64-bit Windows 10 or 11, with nothing to install.
# Use: pwsh tools/package.ps1 [-Out folder] [-Version 0.2.0] [-Complete] [-Only Folder|Zip]
# With -Complete it stops if an optional part is missing. With -Only the two halves run apart, to sign the folder in between.
param([string]$Out = "$PSScriptRoot/../artifacts/package", [string]$Version, [switch]$Complete, [ValidateSet('Folder', 'Zip')][string]$Only)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/.."
if (-not $Version) { $Version = ([xml](Get-Content "$root/Directory.Build.props")).Project.PropertyGroup.Version }
$name = "Tapewright-$Version-portable-win-x64"
$folder = Join-Path $Out $name

function Compress-Folder {
    $zip = "$folder.zip"
    Compress-Archive $folder $zip -Force
    "{0}  {1}`n" -f (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower(), (Split-Path $zip -Leaf) | Set-Content "$zip.sha256" -NoNewline # sha256sum cannot read Windows line ends.
    "$zip  $([math]::Round((Get-Item $zip).Length / 1MB)) MB"
}

if ($Only -eq 'Zip') { Compress-Folder; return }
if (Test-Path $folder) { throw "$folder already exists. Remove it first." }

foreach ($project in 'Tapewright.Recorder', 'Tapewright.App', 'Tapewright.Cli') {
    dotnet publish "$root/src/$project" -c Release -r win-x64 --self-contained -o $folder --artifacts-path "$Out/build" -p:Version=$Version -p:DebugType=none -p:SatelliteResourceLanguages=en
    if ($LASTEXITCODE) { throw "$project could not be published" }
}

if ($Complete -and -not ((Test-Path "$folder/upscaler.onnx") -and (Test-Path "$folder/movies.db"))) { throw 'The upscaler or the film list is missing.' }
if (-not (Test-Path "$folder/upscaler.onnx")) { Write-Warning 'The upscaler is missing. Run tools/get-upscaler.ps1 first.' }
if (-not (Test-Path "$folder/movies.db")) { Write-Warning 'The film list is missing. Run tools/build-catalogue.py first.' }

# Lists every package that is really shipped, from the list the build itself made.
$home_ = $env:NUGET_PACKAGES ? $env:NUGET_PACKAGES : "$HOME/.nuget/packages"
$shipped = Get-ChildItem $folder -Filter *.deps.json | ForEach-Object { (Get-Content $_ -Raw | ConvertFrom-Json -AsHashtable).libraries.GetEnumerator() } |
    Where-Object { $_.Value.type -in 'package', 'runtimepack' } | ForEach-Object { $_.Key -replace '^runtimepack\.', '' } | Sort-Object -Unique
$notices = @("Tapewright is made with the packages below. Their licences follow.", "")
$texts = [ordered]@{}
foreach ($package in $shipped) {
    $id, $number = $package -split '/'
    $path = "$home_/$($id.ToLower())/$number"
    $spec = Get-ChildItem $path -Filter *.nuspec -ErrorAction Ignore | Select-Object -First 1
    if (-not $spec) { throw "No licence found for $package" }
    $data = ([xml](Get-Content $spec -Raw)).package.metadata
    $licence = $data.license.'#text' ?? $data.licenseUrl
    if (-not $licence) { throw "No licence found for $package" }
    $notices += "$id $number`n  $licence`n  $($data.copyright ?? $data.authors)`n  $($data.projectUrl)"
    # Many packages only name their licence. The text itself then comes from packaging/licenses.
    $files = @(Get-ChildItem $path -File | Where-Object Name -Match '^(license|notice|third.?party)') +
        @(Get-ChildItem "$root/packaging/licenses" | Where-Object { "$id." -like "$($_.BaseName).*" })
    if (-not ($files | Where-Object { $_.Name -match '^license' -or $_.Directory.Name -eq 'licenses' })) { throw "Add the licence text of $id to packaging/licenses" }
    foreach ($file in $files) {
        $text = (Get-Content $file -Raw).Trim()
        if ($texts.Values -notcontains $text) { $texts["$id, $($file.Name)"] = $text }
    }
}
foreach ($entry in $texts.GetEnumerator()) { $notices += "`n$('=' * 80)`n$($entry.Key)`n$('=' * 80)`n$($entry.Value)" }
Set-Content "$folder/THIRD-PARTY-NOTICES.txt" $notices
Copy-Item "$root/LICENSE" "$folder/LICENSE.txt"
Copy-Item "$root/TRADEMARKS.md" "$folder/TRADEMARKS.txt"
Copy-Item "$root/PRIVACY.md" "$folder/PRIVACY.txt"
Set-Content "$folder/SOURCE.txt" "The source code of this version can be read at https://github.com/tapewrightapp/desktop/tree/$($Version -match "-dev" ? "main" : "v$Version")"

Remove-Item "$folder/*.pdb"
if ($Only -ne 'Folder') { Compress-Folder }

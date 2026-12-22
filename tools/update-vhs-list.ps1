# Copies the checked records of Tapewright's VHS list into the app, from one commit of tapewrightapp/vhs-database.
# Use: pwsh tools/update-vhs-list.ps1 -Commit <sha>
# Only "verified" rows are kept: a guess must never pass for a match. The data is public domain (CC0).
param([Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{7,40}$')][string]$Commit)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$text = gh api "repos/tapewrightapp/vhs-database/contents/releases.csv?ref=$Commit" -H 'Accept: application/vnd.github.raw'
if ($LASTEXITCODE) { throw "Could not read releases.csv at $Commit" }
$rows = $text | ConvertFrom-Csv
$columns = 'id', 'upc', 'wikidata_id', 'title', 'vhs_year', 'edition', 'studio', 'catalog_number', 'status'
foreach ($column in $columns) {
    if ($column -notin $rows[0].PSObject.Properties.Name) { throw "releases.csv has no $column column. Has its format changed?" }
}
$checked = @($rows | Where-Object { $_.status -eq 'verified' -and $_.upc -match '^\d{12}$' })
$csv = if ($checked) { $checked | Select-Object $columns | ConvertTo-Csv -UseQuotes AsNeeded } else { $columns -join ',' }
[IO.File]::WriteAllLines("$root/packaging/vhs-releases.csv", [string[]]$csv, [Text.UTF8Encoding]::new($false))
$full = gh api "repos/tapewrightapp/vhs-database/commits/$Commit" --jq .sha
Set-Content "$root/packaging/vhs-releases.commit" $full -NoNewline
"$($checked.Count) checked editions from $($rows.Count) records, at $full"

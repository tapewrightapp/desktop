# Prints the changelog of one version, with what everyone should know about the portable build.
# Use: pwsh tools/release-notes.ps1 -Version 0.2.0-beta.1
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$text = (Get-Content "$PSScriptRoot/../CHANGELOG.md" -Raw) -replace "`r`n", "`n"
$found = [regex]::Match($text, "(?ms)^## \[$([regex]::Escape($Version))\][^\n]*\n(.*?)(?=^## \[|\z)")
if (-not $found.Success) { throw "CHANGELOG.md has no heading for $Version" }
$found.Groups[1].Value.Trim()
$signed = $env:SIGNING_ACCOUNT ? 'Its programs are signed.' : 'Windows may warn about it, because it is not signed.'
@'

---

**Portable build for 64-bit Windows 10 and 11.** Unpack it and start `Tapewright.exe`. It has every feature. It does not
install or update itself. SIGNED On first run it offers to download FFmpeg, which it needs. `THIRD-PARTY-NOTICES.txt` lists the licences of what is inside.
'@.Replace('SIGNED', $signed)

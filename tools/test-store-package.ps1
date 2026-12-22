# Installs the Store package, starts it, checks where it keeps its data, and removes it again.
# Use: pwsh tools/test-store-package.ps1 -Package file.msix [-Certify]
# As an administrator it signs a copy with a throwaway certificate. Otherwise Windows must be in developer mode.
param([Parameter(Mandatory)][string]$Package, [switch]$Certify)
$ErrorActionPreference = 'Stop'
Import-Module Appx -UseWindowsPowerShell -WarningAction Ignore
$work = (New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) "tapewright-$([guid]::NewGuid())")).FullName
$kit = (Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/10.*/x64/makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1).Directory
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
& "$kit/makeappx.exe" unpack /p $Package /d "$work/app" /o | Out-Null
if ($LASTEXITCODE) { throw 'The package could not be read' }
$identity = ([xml](Get-Content "$work/app/AppxManifest.xml")).Package.Identity
if (Get-AppxPackage $identity.Name) { throw "$($identity.Name) is already installed. Remove it first." }
$data = Join-Path ([Environment]::GetFolderPath('MyVideos')) 'Tapewright/App data'
$before = Test-Path $data
$certificate = $null
try {
    if ($admin) {
        $certificate = New-SelfSignedCertificate -Type Custom -Subject $identity.Publisher -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
        Export-Certificate -Cert $certificate -FilePath "$work/test.cer" | Out-Null
        Import-Certificate -FilePath "$work/test.cer" -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
        $signed = "$work/$(Split-Path $Package -Leaf)"
        Copy-Item $Package $signed
        & "$kit/signtool.exe" sign /fd SHA256 /sha1 $certificate.Thumbprint $signed | Out-Null
        if ($LASTEXITCODE) { throw 'The test copy could not be signed' }
        Add-AppxPackage $signed
    } else {
        Add-AppxPackage -Register "$work/app/AppxManifest.xml"
    }

    $installed = Get-AppxPackage $identity.Name
    # The publisher's short code would otherwise show in the public build log.
    if ($env:GITHUB_ACTIONS) { "::add-mask::$($installed.PublisherId)" }
    Start-Process explorer.exe "shell:AppsFolder\$($installed.PackageFamilyName)!App"
    $mine = { Get-Process Tapewright -ErrorAction Ignore | Where-Object { $_.Path -like "$($installed.InstallLocation)*" } }
    $end = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $end -and -not ((& $mine | Where-Object MainWindowHandle) -and (Test-Path "$data/library.db"))) { Start-Sleep 1 }
    $app = & $mine
    if (-not ($app | Where-Object MainWindowHandle)) { throw 'The installed app did not open a window' }
    if (-not (Test-Path "$data/library.db")) { throw 'The library is not beside the tapes, so removing the app would lose it' }
    Start-Sleep 5
    if ((& $mine).Count -eq 0) { throw 'The installed app closed by itself' }
    "Installed $($installed.PackageFullName), opened it, and found the library in $data"
    $app | Stop-Process
    $app | Wait-Process -Timeout 20 -ErrorAction Ignore

    $said = & "$env:LOCALAPPDATA/Microsoft/WindowsApps/tapewright-cli.exe" tapes --json
    if ($LASTEXITCODE -or ($said -join '') -notmatch '^\[') { throw "The command line did not work: $said" }
    'The command line works from any terminal.'

    Remove-AppxPackage $installed.PackageFullName
    if (-not (Test-Path "$data/library.db")) { throw 'Removing the app also removed the library' }
    'Removed the app. The library is still there.'

    if ($Certify) {
        & "${env:ProgramFiles(x86)}/Windows Kits/10/App Certification Kit/appcert.exe" reset | Out-Null
        & "${env:ProgramFiles(x86)}/Windows Kits/10/App Certification Kit/appcert.exe" test -appxpackagepath $signed -reportoutputpath "$work/report.xml" | Out-Null
        $report = [xml](Get-Content "$work/report.xml")
        $report.SelectNodes('//TEST') | ForEach-Object { "$($_.RESULT.InnerText)  $($_.NAME)$($_.OPTIONAL -eq 'TRUE' ? ' (optional)' : '')"; $_.SelectNodes('.//MESSAGE') | Select-Object -First 5 | ForEach-Object { "    $($_.TEXT)" } }
        "Windows App Certification Kit: $($report.REPORT.OVERALL_RESULT)"
        if ($report.REPORT.OVERALL_RESULT -eq 'FAIL') { throw 'The Windows App Certification Kit found a fault' }
    }
} finally {
    Get-AppxPackage $identity.Name | Remove-AppxPackage
    if ($certificate) { Get-ChildItem Cert:\CurrentUser\My, Cert:\LocalMachine\TrustedPeople | Where-Object Thumbprint -EQ $certificate.Thumbprint | Remove-Item }
    if (-not $before -and (Test-Path $data)) {
        Remove-Item $data -Recurse
        $parent = Split-Path $data
        if (-not (Get-ChildItem $parent)) { Remove-Item $parent }
    }
    Remove-Item $work -Recurse -Force -ErrorAction Ignore
}

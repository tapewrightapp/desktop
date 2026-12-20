# Sends the Store package of a version to Partner Center. Run by .github/workflows/store.yml.
# It stays a draft there unless STORE_SUBMIT is "true". See docs/store.md.
param([Parameter(Mandatory)][string]$Tag)
$ErrorActionPreference = 'Stop'
if ($Tag -notmatch '^v\d+\.\d+\.\d+$') { throw "$Tag is not a finished version. Test versions do not go to the Store." }
foreach ($name in 'PRODUCT_ID', 'PRICE_ID', 'TENANT_ID', 'SELLER_ID', 'CLIENT_ID', 'CLIENT_SECRET') {
    if (-not (Get-Item "env:STORE_$name" -ErrorAction Ignore).Value) { throw "STORE_$name is not set" }
}
# An update always sets the price again, and without a valid one the Store makes the app free.
if ($env:STORE_PRICE_ID -cnotmatch '^Tier\d+$') { throw 'STORE_PRICE_ID must be a price tier, such as Tier1072' }

# The MPL lets us sell the program only if its source is there for everyone who gets it.
if ((gh repo view --json visibility --jq .visibility) -ne 'PUBLIC') { throw 'The source code is not public, so this version may not be sold yet.' }

$work = (New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) "store-$([guid]::NewGuid())")).FullName
$run = gh run list --workflow release.yml --branch $Tag --event push --status success --limit 1 --json databaseId --jq '.[0].databaseId'
if (-not $run) { throw "No finished release build for $Tag. Run the Release workflow of that tag again." }
gh run download $run --name store --dir "$work/package"
if ($LASTEXITCODE) { throw "The Store package of $Tag is gone. Run the Release workflow of that tag again." }
$package = Get-Item "$work/package/*-store-x64.msix" -ErrorAction Ignore
if (-not $package) { throw 'That build is only a test package. Set the STORE_ identity variables, then build the tag again.' }

$tool = "$work/msstore.zip"
Invoke-WebRequest 'https://github.com/microsoft/msstore-cli/releases/download/v0.4.5/MSStoreCLI-win-x64.zip' -OutFile $tool
if ((Get-FileHash $tool).Hash -ne 'a47aac4fc8e48ea7a46d9ac6e99988a881000eb9750ecdc9632b90cd05389060') { throw 'The Store tool is not the expected file' }
Expand-Archive $tool "$work/msstore"
$store = (Get-ChildItem "$work/msstore" -Recurse -Filter msstore.exe | Select-Object -First 1).FullName

& $store reconfigure --tenantId $env:STORE_TENANT_ID --sellerId $env:STORE_SELLER_ID --clientId $env:STORE_CLIENT_ID --clientSecret $env:STORE_CLIENT_SECRET
if ($LASTEXITCODE) { throw 'Could not sign in to Partner Center' }
& $store publish $package.FullName --appId $env:STORE_PRODUCT_ID --priceId $env:STORE_PRICE_ID --noCommit
if ($LASTEXITCODE) { throw 'The package could not be sent' }

$draft = (& $store submission get $env:STORE_PRODUCT_ID | Out-String | ConvertFrom-Json)
if ($draft.pricing.priceId -cne $env:STORE_PRICE_ID) { throw "The draft has price $($draft.pricing.priceId), not $env:STORE_PRICE_ID. Nothing was submitted." }
if ($env:STORE_SUBMIT -ne 'true') {
    "$Tag is a draft in Partner Center. Set STORE_SUBMIT to true to submit by itself."
    return
}
& $store submission publish $env:STORE_PRODUCT_ID
if ($LASTEXITCODE) { throw 'The draft could not be submitted' }
"$Tag was submitted for certification."

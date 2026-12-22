# The Microsoft Store app

The Store app is the same program as the portable zip, in an MSIX package. Microsoft signs it, installs it and keeps it
up to date. [ADR 13](adr/0013-microsoft-store.md) has the reasons and sources.

## What happens by itself

1. Pushing a version tag builds the portable zip and the Store package. The build installs the package, opens it, runs
   the Windows App Certification Kit on it, removes it, and checks that the library survived.
2. Publishing the draft release on GitHub starts the **Microsoft Store** workflow. It sends that same package to Partner
   Center, checks the price, and submits it. Microsoft then certifies it and updates everyone.

Test versions, such as `0.2.0-beta.1`, never go to the Store. Until the settings below exist, step 1 makes a test package
called "Tapewright (test)" and step 2 is skipped.

## Setting it up, once

Only the owner can do these, in this order.

- [ ] Make the source code public. Every version sold can be read, as promised, and the workflow refuses to submit before that.
- [x] Register at [storedeveloper.microsoft.com](https://storedeveloper.microsoft.com). Done in December 2026, as an individual developer with the publisher name
      Tapewright. Policy 10.14 wants a company account if people would take the name for a business, so never write as if a
      company is behind it.
- [x] Fill in the payout and tax forms. Done in December 2026.
- [x] Reserve the name Tapewright, and copy three values from *Product identity*: `STORE_IDENTITY_NAME`
      (Package/Identity/Name) and `STORE_PUBLISHER` (the one starting with `CN=`) as repository secrets, which keeps them out
      of the public build logs, and `STORE_PUBLISHER_NAME` as a variable. Customers see the last one. The Store ID is `9N442CK2B3LJ`.
- [ ] Push a version tag. Download the `store` artifact of its Release run.
- [ ] Make the first submission by hand with that file and [the listing below](#the-first-submission). Microsoft does not allow the first one
      to be automated.
- [ ] Under *Account settings*, *Tenants*, create or connect a Microsoft Entra tenant. Under *Users*, add an Entra application with the
      Manager role and make a key.
- [ ] On GitHub, make an environment called `store` with the secrets `STORE_TENANT_ID`, `STORE_SELLER_ID`,
      `STORE_CLIENT_ID` and `STORE_CLIENT_SECRET`. Add yourself as required reviewer if you want a last look. The key expires, so note the date.
- [ ] After the first submission, add the variables `STORE_PRODUCT_ID` (the Store ID) and `STORE_PRICE_ID`. $6.99 is `Tier1072` and $9.99 is `Tier1102`.
- [ ] Publish one version and look at the draft in Partner Center. If it is right, set the variable `STORE_SUBMIT` to `true`.

**About the price.** The Store's interface cannot keep a price that was set in Partner Center's newer price page. Each update
sets the tier in `STORE_PRICE_ID` again, which also replaces separate prices per country and fails during a planned sale.
To change the price, change the variable.

## The first submission

**Description.** The first paragraph must stay first, because Store policy 10.2.4 wants dependencies there:

> Needs a VCR and a USB video capture device, which are not included. Tapewright also uses FFmpeg, a separate free
> program. If you do not have it, Tapewright offers to download it when you first start, and asks before doing so.
>
> Tapewright records VHS tapes on your PC. Connect the VCR, press Play, and it makes a lossless recording, checks every
> frame, and can make a smaller copy for watching. Your recordings stay on your computer.
>
> Tested with the I-O DATA GV-USB2. Other capture devices may work but have not been tested.
>
> Tapewright is made by an independent developer, and its source code can be read at github.com/tapewrightapp/desktop. A free portable copy for
> non-commercial use is there too. The Store version is installed and updated for you, and may be used for anything, business included.
>
> Record only tapes that you have the right to copy.

**Licence terms.** Do not leave this empty. The Store copy may be used for business too, which the code's licence alone
does not allow. Use:

> You may install and use this copy of Tapewright on your devices for any purpose, personal or business. You may not
> sell, share or change it. Its source code can be read at https://github.com/tapewrightapp/desktop, under the PolyForm
> Strict License 1.0.0, which does not limit this licence. Other components have their own licences, listed in the app
> under Settings, About Tapewright, Third-party notices. The app comes as is, without warranty, as far as the law allows.

**Privacy policy.** Required for every desktop app, and it must name the [anonymous statistics](adr/0014-anonymous-statistics.md). Link to the published copy of [PRIVACY.md](../PRIVACY.md).

**Restricted capability.** `runFullTrust`: "This is a desktop application. It runs a separate recorder process and reads a
USB video capture device through DirectShow, so that nothing in the window can interrupt a recording."

**Notes for certification.**

> Without a capture device the app opens, shows that none is connected, and everything else can be tried: the library, the
> film search and all settings. Windows asks for camera and microphone access because it treats capture devices as such.
> If the computer has no suitable FFmpeg, it is downloaded from github.com/GyanD/codexffmpeg only after the user agrees, is checked against a known SHA-256,
> and is run as a separate program. The app installs no drivers or services. The capture device's own driver comes from its maker.

**Also needed:** category *Photo & video*, the age-rating questions, and screenshots from `docs/screenshots`. Check those for
film pictures first: everything shown must be ours or licensed. Use at most seven search terms, with no other product's
name and no price.

## Licences

| Part | Licence | In the package |
|---|---|---|
| Tapewright | PolyForm Strict 1.0.0, and the Store terms above for the Store copy | `LICENSE.txt`, and `SOURCE.txt` with where to read the source |
| .NET, Avalonia, Skia, SQLite and the other libraries | Mostly MIT, Apache 2.0 and BSD | Every one in `THIRD-PARTY-NOTICES.txt`, made from what is really shipped |
| Inter typeface | SIL Open Font License 1.1 | The same file |
| ONNX Runtime, Real-ESRGAN | MIT, BSD 3-Clause | Their own files |
| Film list | Wikidata, CC0 | Named in the app |
| FFmpeg | GPL 3 | Not included. Downloaded with its licence after the user agrees |

The build stops if a component has no licence text.

Every online source must allow a paid app without a monthly fee. UPCitemdb and MusicBrainz were dropped for that
reason (ADR 6).

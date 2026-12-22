# Signing

| | Who signs it | What to register for |
|---|---|---|
| Microsoft Store app | Microsoft, at no cost, after certification | Only the [Store account](store.md) |
| Portable zip | Nobody yet. The release workflow signs it once the settings below exist | Azure Artifact Signing, $9.99 a month |

A signature shows who made the program and that nobody changed it. It does not remove the SmartScreen warning at once: Microsoft
says new files [can still get one](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) until enough people have used them.

**Windows shows the verified name.** For an individual that is the legal name on a government ID, for everyone to see. To show a
company name instead, the company itself has to be verified.

## Setting up Azure Artifact Signing

Only the owner can do these. [Microsoft's instructions](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart) have the details.

- [ ] Decide between an individual and a company. Individuals must be in the US or Canada.
- [ ] Make an Azure account with a pay-as-you-go subscription. For an individual, the billing account must be of the type
      *Individual*, with the name and address that are on the ID.
- [ ] Register the resource provider `Microsoft.CodeSigning`, and make an Artifact Signing account with the Basic plan.
- [ ] Give yourself the role *Artifact Signing Identity Verifier*, and complete the identity validation in the Azure portal.
- [ ] Make a certificate profile of the type *Public Trust*.
- [ ] Under Microsoft Entra ID, *App registrations*, make an application with a client secret. Give it the role *Artifact Signing
      Certificate Profile Signer* on that profile, and nothing else. The secret expires, so note the date.
- [ ] On GitHub, add the repository secrets `SIGNING_TENANT_ID`, `SIGNING_CLIENT_ID` and `SIGNING_CLIENT_SECRET`.
- [ ] Add the repository variables `SIGNING_ENDPOINT` (the address of the region, such as `https://eus.codesigning.azure.net/`),
      `SIGNING_ACCOUNT` and `SIGNING_PROFILE`. `SIGNING_ACCOUNT` turns signing on. Variables show in the public build logs. These names are
      also in every signed program's certificate, so that is harmless.

The next release then signs our own programs, stops if a signature is not valid, and says so in its notes. The programs of
others in the zip stay as their makers shipped them.

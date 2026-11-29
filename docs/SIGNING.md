# Code signing

Poise is **not signed yet**. Nothing in the repository pretends otherwise: a build made without a certificate
is named `poise-<version>-unsigned`, carries `UNSIGNED-NOTICE.txt`, and says `poise:signed = false` in its SBOM.

## What the owner has to provide

1. **A code-signing certificate** for the publisher name that should appear in Windows ("Verified publisher").
   Either
   - an OV or EV certificate from a certificate authority. Since June 2023 the private key must live on
     hardware (a token or an HSM) or in a cloud signing service; or
   - a cloud signing service such as Azure Trusted Signing, which issues short-lived certificates.
2. **A machine that can use it.** `Build.ps1` signs with `signtool.exe` (Windows SDK) and a certificate that is
   in the current user's or the machine's certificate store, selected by thumbprint:

   ```
   $env:POISE_SIGN_CERT_THUMBPRINT = '<SHA-1 thumbprint of the certificate>'
   ./Build.ps1 -Test -Publish
   ```

   With the variable set, `Poise.exe` is signed before it is zipped and embedded in the installer, and each
   `Poise-Setup.exe` is signed afterwards (SHA-256 digest, RFC 3161 timestamp from `timestamp.digicert.com`).
   A signing failure stops the build. With the variable unset, nothing is signed and the build says so.
3. **A decision on where signing runs.** GitHub's hosted runners have no certificate. The options are a
   self-hosted Windows runner with the token attached, or a cloud signing service called from the workflow
   with a repository secret. Neither is set up, and no secret has been added: the workflow builds unsigned.
   If a cloud service is chosen, `Invoke-Sign` in `Build.ps1` is the one place to change.

## After signing is set up

- Build on Windows with the variable set; check `Get-AuthenticodeSignature artifacts\release\Poise-Setup-x64.exe`
  reports `Valid` for both installers and for the `Poise.exe` inside each zip.
- Publish `SHA256SUMS.txt` and `Poise-<version>.cdx.json` next to the installers. On GitHub the workflow also
  records a build provenance attestation for every file in the release folder; verify one with
  `gh attestation verify Poise-Setup-x64.exe --repo yomiade1/poise`.
- SmartScreen reputation builds with downloads for an OV certificate; an EV certificate or Trusted Signing
  starts with it. Either way, run the installer once from a browser download on a clean Windows 11 PC before
  announcing a release (docs/RELEASE-CHECKLIST.md).

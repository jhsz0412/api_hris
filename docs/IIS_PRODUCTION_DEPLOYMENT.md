# Production deployment on Windows IIS

## Hosting prerequisites

- Confirm that the MonsterASP plan supports the ASP.NET Core .NET 10 Hosting Bundle and IIS ASP.NET Core Module for a framework-dependent publish. Use the generated publish `web.config` and an HTTPS binding with a trusted TLS certificate. IIS must present the original HTTPS scheme to ASP.NET Core so transport enforcement accepts requests.
- Use `AesGcm` on restricted MonsterASP plans that support application secrets but cannot import a PFX or use user-scoped DPAPI. It uses .NET AES-256-GCM and requires a dedicated secret for the ring. Supply the same secret and persistent ring to every worker serving the application.
- Provision a private, absolute key directory that survives app updates, publish cleanup, and pool recycles. Grant the worker identity permission to list, read, create, modify, rename, and delete files there. Keep the directory outside the web root and deployment target, and restrict access to the worker and authorized operators. Startup tests directory write access. Persistence across deployments is a hosting prerequisite.
- Use HTTPS hostnames on the same site for the frontend and API, for example `https://hr.example.com` and `https://api.example.com`. The refresh cookie uses `SameSite=Strict`, so the browser must consider calls to the API same-site. Verify this with the actual hostnames before go-live.
- `CertificateFile` remains available when the IIS worker can read a private PFX and import its private key in memory. `Certificate` uses the IIS identity's Windows certificate store. Use `WindowsDpapi` only on a single Windows server with a stable app pool identity and loaded user profile.

## MonsterASP environment variables

Set these in the host's application environment, for example through provider settings or an IIS configuration supported by the provider. Keep secrets out of source control and published files. ASP.NET Core environment variable keys use double underscores.

| Variable | Example or required value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production`. If `DOTNET_ENVIRONMENT` is also configured, set it to `Production`. |
| `Cors__Origin` | `https://hr.example.com`. Use the exact frontend HTTPS origin with no trailing slash or path. |
| `Jwt__SecretKey` | A stable, randomly generated secret with at least 32 UTF-8 bytes. Supply it through the hosting secret configuration. |
| `ConnectionStrings__HrisSys` | `Server=<sql-host>;Database=<db>;User ID=<api-user>;Password=<secret>;Encrypt=True;TrustServerCertificate=False`. Use the provider's SQL endpoint with a trusted server certificate and a least-privilege runtime login. |
| `DataProtection__EncryptionMode` | `AesGcm` |
| `DataProtection__MasterKey` | A dedicated 32-byte random secret encoded as standard Base64. Set it through the host's application secret settings. |
| `DataProtection__KeyDirectory` | An absolute private, persistent, writable directory, for example `D:\Sites\site123570\private\keys-aesgcm` if the provider makes this location available. See the migration steps before pointing at an existing ring. |
| `Documents__StoragePath` | Set a private, persistent, writable path for employee files and company logos if the default `App_Data/employee-documents` location is subject to publish cleanup. |

`Jwt__Issuer` defaults to `HrisSys.Api`, `Jwt__Audience` defaults to `ui_hris`, and `Jwt__AccessTokenMinutes` defaults to 15 and accepts values from 1 to 60. Keep issuer and audience nonempty if overriding them. Keep the shipped Identity and Documents limits unless you need to tune them. Identity requires session hours from 1 to 168, refresh minutes from 1 to 1440, recent-authentication minutes from 1 to 60, minimum password length of at least 8, maximum password length between the minimum and 128, and client metadata retention from 1 to 365 days. Document limits are 1 KB to 100 MB and 1 to 500 versions.

SSO and account recovery are disabled by default. If enabling SSO, configure at least one enabled `Sso__Providers__<key>` registration with a name, HTTPS authority, client ID, and secret reference. Supply the client secret through `SsoSecrets__<reference>` and register the API's HTTPS callback `/api/sso/callback/<key>` with the identity provider. If enabling `Identity__Recovery__Enabled`, supply `Identity__Recovery__FrontendOrigin` (HTTPS), `Identity__Recovery__From`, and the SMTP host, port, username, and password under `Identity__Recovery`. The port defaults to 587. Leave the default account-link lifetimes unless you need to tune them.

## Configure AES-GCM on MonsterASP

1. Provision the private key directory through the provider and grant the IIS worker read and write access. Keep it outside `wwwroot`, IIS virtual directories, and the publish target.
2. Generate the master key once per ring. On a trusted Windows workstation with clipboard history and sync disabled, the following PowerShell command copies a fresh Base64 key to the clipboard without printing it.

   ```powershell
   $keyBytes = New-Object byte[] 32
   $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
   try {
       $rng.GetBytes($keyBytes)
       Set-Clipboard -Value ([Convert]::ToBase64String($keyBytes))
   } finally {
       [Array]::Clear($keyBytes, 0, $keyBytes.Length)
       $rng.Dispose()
   }
   ```

3. Paste the key directly into `DataProtection__MasterKey` in the hosting secret configuration and save it in a secure password manager for recovery. Clear the clipboard afterward with `Set-Clipboard -Value ' '`. Use a separate key from the JWT signing secret. Keep the key out of source, published files, console transcripts, and logs.
4. Set `DataProtection__EncryptionMode=AesGcm` and `DataProtection__KeyDirectory` to the approved path. Leave `DataProtection__MasterKeyId` unset on first deployment to use `default`. Publish, recycle the app pool, then run the checks below. Keep the same secret and key directory across redeployments.

### Move from an existing key ring

- Back up the original ring and preserve its decryption prerequisites before switching. Certificate keys need the original private key. DPAPI keys need the original compatible Windows identity and profile. `AesGcm` requires a dedicated ring and rejects legacy or plaintext entries. It neither converts nor deletes them.
- If the old directory has no keys, use it for the initial AES-GCM setup. If it contains keys, keep it intact and provision a separate empty directory for a planned cutover. Data protected with the old ring, including stored MFA seeds and in-flight SSO state, cannot be opened with a new ring. Plan administrator access, MFA reset and re-enrollment through existing authorized recovery flows, and a fresh SSO sign-in. Verify the cutover in staging with representative data.
- If existing protected data must remain readable, keep the old mode and ring on a host where the original keys can be decrypted until a separately tested migration can preserve that data. Keep a rollback copy of the original settings, secrets, and ring. Validate recovery or rollback before changing production, including how to handle MFA enrollments created after the cutover.

### Rotate the AES-GCM master key

1. Generate a new independent 32-byte key. Keep the outgoing secret under `DataProtection__PreviousMasterKeys__default`, substituting its actual ID if different.
2. In the same configuration update, change `DataProtection__MasterKeyId` to a new ID such as `key-2027-02` and set `DataProtection__MasterKey` to the new secret. IDs use 1–64 lowercase letters, digits or hyphens. Keep the same directory. On multiple workers, first deploy the new secret as a previous key on all workers so they can read new entries during the rollout. Remove that staging entry when promoting it to active.
3. Restart and verify old MFA data. Newly written Data Protection keys use the new master key. Existing XML keeps its original encryption, so retain all referenced previous master keys and their backups, including for expired Data Protection keys that still protect data. A missing or incorrect master key fails startup. Restore the matching secret or a known-good backup when validation fails.

## Generate and deploy a dedicated PFX

Use this section when keeping `CertificateFile` mode. Set `DataProtection__EncryptionMode=CertificateFile`, `DataProtection__CertificatePath` to the absolute private PFX path, and `DataProtection__CertificatePassword` to its export password in the hosting secret configuration. Keep the existing private `DataProtection__KeyDirectory`.

Run these commands in Windows PowerShell on a trusted administrative workstation. Use a strong, unique password generated and retained in a password manager. Enter it at the masked prompt. Keep the local directory private to authorized operators.

```powershell
$pfxDirectory = Join-Path $env:LOCALAPPDATA 'HrisSys\DataProtection'
New-Item -ItemType Directory -Path $pfxDirectory -Force | Out-Null
$pfxPath = Join-Path $pfxDirectory 'hris-dataprotection.pfx'
$pfxPassword = Read-Host 'Enter the dedicated PFX password' -AsSecureString
$certificate = New-SelfSignedCertificate -Type Custom `
    -Subject 'CN=HrisSys Data Protection' -CertStoreLocation 'Cert:\CurrentUser\My' `
    -Provider 'Microsoft Software Key Storage Provider' `
    -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 `
    -KeyUsage KeyEncipherment,DataEncipherment -KeyUsageProperty Decrypt,Sign -KeyExportPolicy ExportableEncrypted `
    -NotAfter (Get-Date).AddYears(2)
Export-PfxCertificate -Cert $certificate -FilePath $pfxPath -Password $pfxPassword `
    -ChainOption EndEntityCertOnly -CryptoAlgorithmOption AES256_SHA256 -NoClobber
Remove-Variable pfxPassword
```

Upload the PFX directly to the provider-approved private path using its secure file-transfer mechanism. Grant the app pool identity read access to the PFX and keep the file out of Web Deploy artifacts. Publish the API, restart IIS, and run the checks below. The self-signed PFX is dedicated to Data Protection. Keep the existing trusted certificate for the public HTTPS binding.

For a JSON configuration example, supply the password separately through the host's environment.

```json
{
  "DataProtection": {
    "EncryptionMode": "CertificateFile",
    "KeyDirectory": "D:\\Sites\\site123570\\private\\keys",
    "CertificatePath": "D:\\Sites\\site123570\\private\\certificates\\hris-dataprotection.pfx"
  }
}
```

### Verify a PFX with .NET 10

From the backend checkout with the .NET 10 SDK installed, pass the absolute path to the PFX you uploaded. Enter its export password at the hidden prompt. The verifier prints the .NET runtime version and reports either success or the import HRESULT. It exercises the API's byte-array `X509CertificateLoader.LoadPkcs12` call with `EphemeralKeySet`. The API also checks certificate dates and RSA key usability during startup.

```powershell
$pfxPath = Join-Path $env:LOCALAPPDATA 'HrisSys\DataProtection\hris-dataprotection.pfx'
dotnet run --file tools/VerifyDataProtectionPfx.cs -- "$pfxPath"
```

The Windows PowerShell export above uses `AES256_SHA256`. `Export-PfxCertificate` also supports the legacy `TripleDES_SHA1` format. Keep the explicit AES export and verify the resulting file with the .NET command. Export encryption protects the PFX itself. Successful `Get-PfxData` output verifies that PowerShell can read the archive, while .NET's import also depends on the Windows cryptographic provider's ability to open the private key in memory. Compatibility can vary with the Windows version, provider, .NET patch level, and export format.

- If the verifier fails locally, check the exact export password and use a trusted local copy of the uploaded file. For example, the Windows loader returned `0x80070056` in a local wrong-password test. Re-export the same certificate with its RSA private key using the command above if the archive is damaged or from a different exporter. Preserve the existing PFX and key ring for recovery.
- If local verification succeeds and IIS fails, compare SHA-256 file hashes privately before and after upload. Confirm the application received the exact password as a secret, including any special characters, and recycle the app pool after updating it.
- If the failure persists, capture the API startup HRESULT and inner exception type and message. Ask the provider to confirm the Windows version and .NET 10 patch level used by the worker and whether its cryptographic provider supports ephemeral private-key import for that PFX. Share the diagnostic details through the provider's support channel while keeping the password, PFX, and private key in private storage.

### Certificate-store configuration example

Certificate is the default mode for existing deployments. For a top-level JSON configuration override, use the following values. For environment variables use `DataProtection__EncryptionMode`, `DataProtection__KeyDirectory`, and `DataProtection__CertificateThumbprint`.

```json
{
  "DataProtection": {
    "EncryptionMode": "Certificate",
    "KeyDirectory": "D:\\private\\hris\\keys",
    "CertificateThumbprint": "<installed-certificate-thumbprint>"
  }
}
```

Install a currently valid certificate with an accessible private key in the API identity's `CurrentUser\My` store. For multiple API instances, make the same persistent ring and the required certificate private keys accessible to every instance. The IIS TLS binding and the Data Protection certificate are configured separately. `WindowsDpapi` does not require a certificate thumbprint for new keys.

## Retain keys and rotate certificates

- Back up the key ring, PFX files, and their passwords securely. Keep the existing ring when changing mode or rotating a certificate. Existing XML keys retain their original encryption. They can be required for long-lived MFA enrollment data and SSO. A DPAPI-protected entry still requires the original compatible Windows identity and profile. A PFX cannot decrypt that entry.
- Before the active PFX expires, generate a replacement with a different filename, upload it to private storage, and promote it using `DataProtection__CertificatePath` and `DataProtection__CertificatePassword`. In the same configuration update, retain the outgoing PFX as `DataProtection__PreviousCertificates__0__Path` with `DataProtection__PreviousCertificates__0__Password`. Use indexes `1`, `2`, and so on for older PFX files, including a PFX export of an old store certificate if the worker cannot access its store. The active file must be currently valid. Previous files can be expired and are used for decryption only.
- On multiple workers, give each worker access to the same key ring and private certificate files. Before promoting the new PFX, stage it as a previous certificate on every worker so all workers can read keys created during a rolling deployment. Restart and verify existing MFA or SSO data after promotion. New keys use the active PFX as the ring renews. Keep each old PFX and password until no required ring entry depends on it.

## Deploy and verify

1. Publish the API from the backend root with `dotnet publish src/HrisSys.Api -c Release -o artifacts/api`. Deploy the published API files to the IIS application. Keep the setup console outside the web root.
2. Back up the database and initialize or upgrade it separately with the published DatabaseSetup console and a login with migration rights. For an already initialized database, `--reference-only` applies migrations and skips sample accounts. Fresh administrator bootstrap uses the full setup with `HRIS_ADMIN_PASSWORD`. That run also creates default employee accounts, which must be disabled or assigned unique credentials and reviewed before exposing the API. Confirm database connectivity and schema permissions with the runtime SQL login. API startup applies no migrations. [Migration and database setup](FRESH_MIGRATION_AND_DATABASE_SETUP.md)
3. Keep the existing key directory and its backups when redeploying. Before changing modes, follow the migration steps above and retain the old ring and its decryption prerequisites. Confirm recovery with the provider before using DPAPI where site restoration can move the application to another machine.
4. Restart the IIS application and request the API's HTTPS `/health` endpoint. For startup failures, inspect IIS/ASP.NET Core startup logs for the configuration setting named in the error. An HTTP 200 from health checks the web process. Follow it with a real database-backed login, any configured MFA and SSO, a token refresh from the deployed frontend, and logout.
5. Recycle the pool and repeat the login and MFA checks. Verify that the key files survive redeployment and that existing protected data still works. Back up the ring and preserve the corresponding decryption prerequisites together.

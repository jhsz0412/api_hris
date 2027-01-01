# Production deployment on Windows IIS

## Hosting prerequisites

- Confirm that the MonsterASP plan supports the ASP.NET Core .NET 10 Hosting Bundle and IIS ASP.NET Core Module for a framework-dependent publish. Use the generated publish `web.config` and an HTTPS binding with a trusted TLS certificate. IIS must present the original HTTPS scheme to ASP.NET Core so transport enforcement accepts requests.
- Use `CertificateFile` for MonsterASP plans where user-scoped DPAPI fails. Confirm that the plan gives the IIS worker read access to an absolute private path outside the IIS physical root, publish target, and any IIS virtual directory that serves files. The worker needs read access to the PFX and access to its password through the application environment. The PFX private key is loaded in memory for the life of the process.
- Provision a private, absolute key directory that survives app updates, publish cleanup, and pool recycles. Grant the worker identity permission to list, read, create, modify, rename, and delete files there. Keep the directory outside the web root and deployment target, and restrict access to the worker and authorized operators. Startup tests directory write access. Persistence across deployments is a hosting prerequisite.
- Use HTTPS hostnames on the same site for the frontend and API, for example `https://hr.example.com` and `https://api.example.com`. The refresh cookie uses `SameSite=Strict`, so the browser must consider calls to the API same-site. Verify this with the actual hostnames before go-live.
- Use `WindowsDpapi` only on a single Windows server with a stable app pool identity and loaded user profile. Ask the provider about `Load User Profile = True` and whether the identity and profile survive recycles and redeployments. The API tests user-scoped DPAPI at startup. `Certificate` mode uses the IIS identity's Windows certificate store.

## MonsterASP environment variables

Set these in the host's application environment, for example through provider settings or an IIS configuration supported by the provider. Keep secrets out of source control and published files. ASP.NET Core environment variable keys use double underscores.

| Variable | Example or required value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production`. If `DOTNET_ENVIRONMENT` is also configured, set it to `Production`. |
| `Cors__Origin` | `https://hr.example.com`. Use the exact frontend HTTPS origin with no trailing slash or path. |
| `Jwt__SecretKey` | A stable, randomly generated secret with at least 32 UTF-8 bytes. Supply it through the hosting secret configuration. |
| `ConnectionStrings__HrisSys` | `Server=<sql-host>;Database=<db>;User ID=<api-user>;Password=<secret>;Encrypt=True;TrustServerCertificate=False`. Use the provider's SQL endpoint with a trusted server certificate and a least-privilege runtime login. |
| `DataProtection__EncryptionMode` | `CertificateFile` for the shared IIS deployment above. |
| `DataProtection__CertificatePath` | Absolute path to the uploaded PFX, for example `D:\Sites\site123570\private\certificates\hris-dataprotection.pfx` if the provider makes this directory available. |
| `DataProtection__CertificatePassword` | The exact PFX export password. Set it through the host's application environment or secret settings. |
| `DataProtection__KeyDirectory` | Keep the existing private, persistent key-ring path, for example `D:\Sites\site123570\private\keys` if the provider makes this directory available. |
| `Documents__StoragePath` | Set a private, persistent, writable path for employee files and company logos if the default `App_Data/employee-documents` location is subject to publish cleanup. |

`Jwt__Issuer` defaults to `HrisSys.Api`, `Jwt__Audience` defaults to `ui_hris`, and `Jwt__AccessTokenMinutes` defaults to 15 and accepts values from 1 to 60. Keep issuer and audience nonempty if overriding them. Keep the shipped Identity and Documents limits unless you need to tune them. Identity requires session hours from 1 to 168, refresh minutes from 1 to 1440, recent-authentication minutes from 1 to 60, minimum password length of at least 8, maximum password length between the minimum and 128, and client metadata retention from 1 to 365 days. Document limits are 1 KB to 100 MB and 1 to 500 versions.

SSO and account recovery are disabled by default. If enabling SSO, configure at least one enabled `Sso__Providers__<key>` registration with a name, HTTPS authority, client ID, and secret reference. Supply the client secret through `SsoSecrets__<reference>` and register the API's HTTPS callback `/api/sso/callback/<key>` with the identity provider. If enabling `Identity__Recovery__Enabled`, supply `Identity__Recovery__FrontendOrigin` (HTTPS), `Identity__Recovery__From`, and the SMTP host, port, username, and password under `Identity__Recovery`. The port defaults to 587. Leave the default account-link lifetimes unless you need to tune them.

## Generate and deploy a dedicated PFX

Run these commands in Windows PowerShell on a trusted administrative workstation. Use a strong, unique password generated and retained in a password manager. Enter it at the masked prompt. Keep the local directory private to authorized operators.

```powershell
$pfxDirectory = Join-Path $env:LOCALAPPDATA 'HrisSys\DataProtection'
New-Item -ItemType Directory -Path $pfxDirectory -Force | Out-Null
$pfxPath = Join-Path $pfxDirectory 'hris-dataprotection.pfx'
$pfxPassword = Read-Host 'Enter the dedicated PFX password' -AsSecureString
$certificate = New-SelfSignedCertificate -Type Custom `
    -Subject 'CN=HrisSys Data Protection' -CertStoreLocation 'Cert:\CurrentUser\My' `
    -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 `
    -KeyUsage KeyEncipherment,DataEncipherment -KeyUsageProperty Decrypt,Sign -KeyExportPolicy ExportableEncrypted `
    -NotAfter (Get-Date).AddYears(2)
Export-PfxCertificate -Cert $certificate -FilePath $pfxPath -Password $pfxPassword `
    -ChainOption EndEntityCertOnly -CryptoAlgorithmOption AES256_SHA256 -NoClobber
Remove-Variable pfxPassword
```

Upload the PFX directly to the provider-approved private path using its secure file-transfer mechanism. Grant the app pool identity read access to the PFX and keep the file out of Web Deploy artifacts. Set the three `CertificateFile` settings in the table and keep the existing key directory. Publish the API, restart IIS, and run the checks below. The self-signed PFX is dedicated to Data Protection. Keep the existing trusted certificate for the public HTTPS binding.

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
3. Keep the existing key directory and its backups when redeploying or changing mode. The mode controls encryption for newly generated keys. Existing keys keep their original protection and can still be needed by stored MFA credentials and SSO. Retain the certificates and private keys needed by older certificate-protected entries, or the same Windows host, identity, and profile needed by DPAPI-protected entries. Confirm recovery with the provider before using DPAPI where site restoration can move the application to another machine.
4. Restart the IIS application and request the API's HTTPS `/health` endpoint. For startup failures, inspect IIS/ASP.NET Core startup logs for the configuration setting named in the error. An HTTP 200 from health checks the web process. Follow it with a real database-backed login, any configured MFA and SSO, a token refresh from the deployed frontend, and logout.
5. Recycle the pool and repeat the login and MFA checks. Verify that the key files survive redeployment and that existing protected data still works. Back up the ring and preserve the corresponding decryption prerequisites together.

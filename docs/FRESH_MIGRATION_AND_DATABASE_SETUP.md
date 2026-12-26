# Fresh Migration and Database Setup

This guide records the clean-reset procedure for the **HrisSys** backend: dropping the local database, optionally regenerating the baseline migrations from scratch, verifying the model, and applying migrations plus seed data.

> **Warning:** These steps permanently delete `HrisSysDb` and reset all Organization, Identity and Navigation data. Use this for local development only. Never run this against a database with data you need to keep.

## Prerequisites

- Windows CMD, run from the repository root (`C:\Development\HrisSys`).
- .NET 10 SDK.
- SQL Server on `localhost` with Windows authentication (default connection):
  `Server=localhost;Database=HrisSysDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True`
- EF Core CLI 10 for the migration commands (`dotnet tool install --global dotnet-ef --version 10.0.16`).
- The API JWT signing key configured in user secrets. On a fresh checkout:

```cmd
cd /d C:\Development\HrisSys
node -e "process.stdout.write(JSON.stringify({Jwt:{SecretKey:require('node:crypto').randomBytes(48).toString('base64')}}))" | dotnet user-secrets set --project src\HrisSys.Api
```

If you use a different SQL Server/database, set `ConnectionStrings__HrisSys` in the same CMD window for both setup and API.

## 1. Stop the API and drop the database

Stop any running `HrisSys.Api` process first, then drop `HrisSysDb` with `sqlcmd` (or SSMS):

```cmd
sqlcmd -S localhost -E -Q "IF DB_ID(N'HrisSysDb') IS NOT NULL BEGIN ALTER DATABASE [HrisSysDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [HrisSysDb]; END"
```

Confirm it no longer exists:

```cmd
sqlcmd -S localhost -E -h -1 -Q "SET NOCOUNT ON; SELECT CASE WHEN DB_ID(N'HrisSysDb') IS NULL THEN 'HrisSysDb dropped' ELSE 'HrisSysDb still exists' END"
```

Dropping is required before applying a freshly regenerated baseline migration, because the existing `__EFMigrationsHistory` contains the old migration IDs and the existing tables conflict with the new `CREATE TABLE` steps.

## 2. Regenerate baseline migrations (only when doing a full migration reset)

Skip this entire step during a normal database reset when the migration files already exist. Do **not** run `dotnet ef migrations add` against existing migrations.

When intentionally deleting the old migration history and starting from a clean baseline, delete all migration files for the three contexts:

```cmd
for %m in (Organization Identity Navigation) do @(if exist src\Modules\%m\%m.Infrastructure\Persistence\Migrations del /q src\Modules\%m\%m.Infrastructure\Persistence\Migrations\*.cs)
```

Generate the fresh initial migrations in dependency order (Organization, then Identity, then Navigation):

```cmd
dotnet ef migrations add InitialOrganization --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure\Organization.Infrastructure.csproj -s src\HrisSys.Api\HrisSys.Api.csproj -o Persistence\Migrations

dotnet ef migrations add InitialIdentity --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure\Identity.Infrastructure.csproj -s src\HrisSys.Api\HrisSys.Api.csproj -o Persistence\Migrations

dotnet ef migrations add InitialNavigation --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure\Navigation.Infrastructure.csproj -s src\HrisSys.Api\HrisSys.Api.csproj -o Persistence\Migrations
```

This creates `<timestamp>_InitialOrganization.cs`, `<timestamp>_InitialOrganization.Designer.cs`, and `OrganizationDbContextModelSnapshot.cs` under `src\Modules\Organization\Organization.Infrastructure\Persistence\Migrations`, the equivalent Identity files under `src\Modules\Identity\Identity.Infrastructure\Persistence\Migrations`, and the Navigation files under `src\Modules\Navigation\Navigation.Infrastructure\Persistence\Migrations`.

### Restore the cross-schema employee foreign key

EF Core cannot scaffold a foreign key that spans two `DbContext`s. The Identity migration must include this hand-written SQL at the end of `Up()` in `<timestamp>_InitialIdentity.cs` (right before the closing brace of `Up`, after the last `CreateIndex`):

```csharp
migrationBuilder.Sql("""
    ALTER TABLE [Identity].[Users] WITH CHECK ADD CONSTRAINT [FK_Users_Employees_EmployeeId]
        FOREIGN KEY ([EmployeeId]) REFERENCES [Organization].[Employees] ([Id]) ON DELETE NO ACTION;
    """);
```

This links `Identity.Users.EmployeeId` to `Organization.Employees.Id`. The Organization migration must be applied before the Identity migration; `HrisSys.DatabaseSetup` already does that. The Navigation migration creates the independent `Navigation` schema and follows Identity; it has no cross-context foreign keys.

### Check tests after regenerating migrations

If migrations were deleted and recreated, make sure tests do not reference removed migration IDs or the old legacy upgrade path:

- `tests\HrisSys.IntegrationTests\PersistenceTests.cs`, `NavigationPersistenceTests.cs` — fresh-schema and navigation model/migration checks (`SqlServerMigrationMatchesModelAndProducesIdempotentSql`, etc.) should assert the fresh SQL schema, not old upgrade SQL.
- `tests\HrisSys.IntegrationTests\SqlServerTests.cs`, `NavigationSqlServerTests.cs` — must not reference old migration IDs (such as `20261223114532_AccountFoundation`) or the obsolete legacy upgrade test. SQL tests use disposable LocalDB databases named `HrisSys_<Context>Test_<guid>`, not `HrisSysDb`.

## 3. Verify before applying

```cmd
cd /d C:\Development\HrisSys
dotnet build HrisSys.slnx -c Release

dotnet ef migrations has-pending-model-changes --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure\Organization.Infrastructure.csproj -s src\HrisSys.Api\HrisSys.Api.csproj

dotnet ef migrations has-pending-model-changes --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure\Identity.Infrastructure.csproj -s src\HrisSys.Api\HrisSys.Api.csproj

dotnet ef migrations has-pending-model-changes --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure\Navigation.Infrastructure.csproj -s src\HrisSys.Api\HrisSys.Api.csproj
```

Expected:

- Build succeeds with 0 warnings and 0 errors.
- All three EF commands print `No changes have been made to the model since the last migration.`

Run the test suites:

```cmd
dotnet test HrisSys.slnx -c Release --no-build --filter "Category!=SqlServer"

dotnet test tests\HrisSys.IntegrationTests\HrisSys.IntegrationTests.csproj -c Release --no-build --filter "Category=SqlServer"
```

The `Category=SqlServer` tests create and delete their own disposable LocalDB databases and also exercise the fresh Organization/Identity migrations and cross-schema foreign key. They do not touch `HrisSysDb`.

## 4. Apply migrations and seed the fresh database

```cmd
cd /d C:\Development\HrisSys
set "HRIS_ADMIN_PASSWORD=<your-unique-password>"
dotnet run --project src\HrisSys.DatabaseSetup\HrisSys.DatabaseSetup.csproj
set "HRIS_ADMIN_PASSWORD="
```

Use a password of **12 to 128 characters** (the defaults from `IdentitySettings`). The setup program:

1. Creates `HrisSysDb` if it does not exist.
2. Applies Organization migrations first, then Identity migrations, then Navigation migrations.
3. Seeds Organization reference data (departments, positions, department-position assignments, employment types, employment statuses and their default transitions, work locations, separation reasons and document types).
4. Creates the `System Administrator` role with all 30 initial permission codes (including `employees.private`, `employees.identifiers.read`, `employees.history.read`, `employees.documents.read`, `employees.documents.manage`, `positions.read`, `positions.manage`, `employment.read`, `employment.manage`, `navigation.menus.read`, `navigation.menus.manage`, `navigation.sections.manage`, `navigation.preview.read` and `navigation.audit.read`), creates the `ADMINISTRATOR` account with no employee link, and assigns the role with `Organization` scope.
5. Seeds the Navigation `Workspace` and `Administration` sections and their 12 default menu items, including the protected system menus. Seeding is idempotent and does not overwrite existing menu customizations.
6. Clears nothing automatically: remove `HRIS_ADMIN_PASSWORD` in your CMD window after setup as shown above.

Expected output:

```text
Initializing HrisSysDb.
Navigation menus initialized.
Identity initialization complete.
```

Notes:

- **Do not** run `dotnet ef migrations add` here; it is only for step 2 when intentionally recreating the baseline.
- Separate `dotnet ef database update` commands are **not needed**; `HrisSys.DatabaseSetup` calls `MigrateAsync` for all three contexts and then seeds. If you apply migrations manually instead, run Organization first, then Identity, then Navigation, and still run `HrisSys.DatabaseSetup` with `HRIS_ADMIN_PASSWORD` to seed the first administrator and Navigation menus.
- `--reference-only` synchronizes permissions, ensures the System Administrator role is active with full access to all registered permissions, and idempotently seeds Navigation menus, but does **not** create the administrator account. It is for databases where the administrator already exists. Its output is `Identity registry and administrator role synchronized.` followed by `Navigation menus synchronized.`.
- Rerunning setup on an existing database applies pending migrations, restores full System Administrator access and missing Navigation seed entries without overwriting the existing administrator password, custom permission metadata/state or customized menus.

## 5. Start the API

```cmd
dotnet run --project src\HrisSys.Api\HrisSys.Api.csproj
```

Expected: API listens on `http://localhost:5068`, `GET http://localhost:5068/health` returns HTTP 200, and you can sign in as `administrator` with the password set in step 4.

## Quick reference: reset database with existing migrations

When you only need a fresh database and did not touch the migration files:

```cmd
cd /d C:\Development\HrisSys
sqlcmd -S localhost -E -Q "IF DB_ID(N'HrisSysDb') IS NOT NULL BEGIN ALTER DATABASE [HrisSysDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [HrisSysDb]; END"
set "HRIS_ADMIN_PASSWORD=<your-unique-password>"
dotnet run --project src\HrisSys.DatabaseSetup\HrisSys.DatabaseSetup.csproj
set "HRIS_ADMIN_PASSWORD="
dotnet run --project src\HrisSys.Api\HrisSys.Api.csproj
```

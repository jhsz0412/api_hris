# Migration and database setup

Use the existing additive migrations for both a fresh database and an upgrade. Never delete applied migrations, regenerate the baseline, or drop an existing database to install multi-company support. API startup does not apply migrations.

## Prerequisites

Use Windows CMD, the .NET 10 SDK from `global.json`, EF Core CLI 10, and SQL Server. Run commands from `C:\Development\HrisSys`. Configure the API signing key using the backend README. The setup console uses environment variables and its copied appsettings; verify its connection target separately from API user secrets.

For an existing installation, back up the database and verify recovery before the maintenance window. Stop application writes during the upgrade. Review the generated SQL before execution.

## Review schema changes without applying them

```cmd
cd /d C:\Development\HrisSys
dotnet build HrisSys.slnx -c Release
if not exist artifacts mkdir artifacts
dotnet ef migrations script --idempotent --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure -s src\HrisSys.Api -o artifacts\organization-upgrade.sql
dotnet ef migrations script --idempotent --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure -s src\HrisSys.Api -o artifacts\identity-upgrade.sql
dotnet ef migrations script --idempotent --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure -s src\HrisSys.Api -o artifacts\navigation-upgrade.sql
```

Scripts are review artifacts; generating them does not connect to or migrate the target database. Organization must precede Identity because Identity references Organization employee records. Navigation follows Identity.

## Upgrade an existing installation

Set the intended connection in this CMD window, then run the existing setup program. The following command applies migrations and synchronizes reference data; it is provided for an operator to execute after review.

```cmd
cd /d C:\Development\HrisSys
set "ConnectionStrings__HrisSys=Server=localhost;Database=HrisSysDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"
dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only
```

The default-company backfill preserves existing primary keys, employee links, documents and history. Legacy company-owned records and role grants map to company `11111111-1111-1111-1111-111111111111`. Organization scope now means the selected company, never all companies. The System Administrator role is synchronized to every registered permission, including `identity.group.read` and `identity.group.write` group oversight, so the bootstrap administrator has full access to active companies. Legacy grants on other roles remain company-scoped and are not widened into group oversight. Repeating setup must not duplicate memberships. Seeding is additive, so an existing database keeps any additional departments, positions, employees or reference customizations already present; only a fresh database receives the minimal default organization. See [multi-company boundaries](MULTI_COMPANY.md) for compatibility and permission rules.

Do not use a fresh initial migration to upgrade an existing database. EF migration history controls which additive operations run; the backfill also guards existing rows.

Group administration is part of the default System Administrator role. Normal seeding and `--reference-only` grant `identity.group.read` and `identity.group.write` alongside all other registered permissions, giving the bootstrap administrator full access across active companies. Company administrators remain company-scoped unless oversight is explicitly assigned. The following flag is retained for compatibility with existing scripts; it performs the same idempotent synchronization and is no longer required:

```cmd
dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only --grant-group-administrator
```

## Initialize a fresh database

Use a new database name in the connection string. Existing migrations create the complete schema in dependency order; no migration files need to be regenerated.

```cmd
cd /d C:\Development\HrisSys
set "HRIS_ADMIN_PASSWORD=<your-unique-password>"
dotnet run --project src\HrisSys.DatabaseSetup
set "HRIS_ADMIN_PASSWORD="
```

The password is required only when creating the first administrator. Setup seeds default-company reference records plus one connected minimal organization: company `DEFAULT` (Default Company), department `ADMIN` (Administration), position `MANAGER` (Manager) linked to it, employee `ADMIN-001` (System Administrator) with its initial assignment and status history, one System Administrator role with all registered permissions including group oversight, and one `ADMINISTRATOR` user connected to that employee and default company. It also seeds Navigation menus. Reruns preserve existing passwords, custom permissions, metadata and menu customizations.

## Verify

```cmd
dotnet ef migrations has-pending-model-changes --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure -s src\HrisSys.Api
dotnet test HrisSys.slnx -c Release --no-build --filter "Category!=SqlServer"
```

SQL Server tests are separate and create disposable LocalDB databases. They must never target the application database:

```cmd
dotnet test tests\HrisSys.IntegrationTests -c Release --no-build --filter "Category=SqlServer"
```

After deployment, sign in, select the default company, verify administrator access and record counts, and check a second company's isolation before granting staff access. Rollback requires the reviewed recovery plan; a schema downgrade can discard newly created company/employment data.

using Approvals.Infrastructure.Persistence;
using Identity.Application.Interfaces;
using Leave.Infrastructure.Persistence;
using Scheduling.Infrastructure;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Navigation.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;
using Timekeeping.Application;
using Timekeeping.Infrastructure;
using Timekeeping.Infrastructure.Persistence;
using Timekeeping.Infrastructure.Repositories;
using EmployeeRelations.Infrastructure.Persistence;
using Recruitment.Infrastructure.Persistence;
using Onboarding.Infrastructure.Persistence;
using Offboarding.Infrastructure.Persistence;
using Performance.Infrastructure;
using Benefits.Infrastructure;
using Overtime.Infrastructure;

var config = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json").AddEnvironmentVariables().Build();
var connection = config.GetConnectionString("HrisSys") ?? throw new InvalidOperationException("Missing database connection.");
await using var organization = new OrganizationDbContext(
    new DbContextOptionsBuilder<OrganizationDbContext>().UseSqlServer(connection).Options);
await using var identity = new IdentityDbContext(
    new DbContextOptionsBuilder<IdentityDbContext>().UseSqlServer(connection).Options);
await using var navigation = new NavigationDbContext(
    new DbContextOptionsBuilder<NavigationDbContext>().UseSqlServer(connection).Options);
await using var approvals = new ApprovalsDbContext(
    new DbContextOptionsBuilder<ApprovalsDbContext>().UseSqlServer(connection).Options);
await using var leave = new LeaveDbContext(
    new DbContextOptionsBuilder<LeaveDbContext>().UseSqlServer(connection).Options);
Console.WriteLine($"Initializing {identity.Database.GetDbConnection().Database}.");
await organization.Database.MigrateAsync();
await identity.Database.MigrateAsync();
await navigation.Database.MigrateAsync();
await approvals.Database.MigrateAsync();
await leave.Database.MigrateAsync();
await using var scheduling = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>().UseSqlServer(connection).Options);
await scheduling.Database.MigrateAsync();
await using var timekeeping = new TimekeepingDbContext(new DbContextOptionsBuilder<TimekeepingDbContext>().UseSqlServer(connection).Options);
await timekeeping.Database.MigrateAsync();
await using var personnel = new PersonnelManagementDbContext(
    new DbContextOptionsBuilder<PersonnelManagementDbContext>().UseSqlServer(connection).Options);
await personnel.Database.MigrateAsync();
await using var employeeRelations = new EmployeeRelationsDbContext(
    new DbContextOptionsBuilder<EmployeeRelationsDbContext>().UseSqlServer(connection).Options);
await employeeRelations.Database.MigrateAsync();
await using var recruitment = new RecruitmentDbContext(
    new DbContextOptionsBuilder<RecruitmentDbContext>().UseSqlServer(connection).Options);
await recruitment.Database.MigrateAsync();
await using var onboarding = new OnboardingDbContext(new DbContextOptionsBuilder<OnboardingDbContext>()
    .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "onboarding")).Options);
await onboarding.Database.MigrateAsync();
await using var offboarding = new OffboardingDbContext(new DbContextOptionsBuilder<OffboardingDbContext>()
    .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "offboarding")).Options);
await offboarding.Database.MigrateAsync();
var performanceOptions = new DbContextOptionsBuilder<PerformanceDbContext>();
PerformanceDbContext.Configure(performanceOptions, connection);
await using var performance = new PerformanceDbContext(performanceOptions.Options);
await performance.Database.MigrateAsync();
var benefitsOptions = new DbContextOptionsBuilder<BenefitsDbContext>();
BenefitsDbContext.Configure(benefitsOptions, connection);
await using var benefits = new BenefitsDbContext(benefitsOptions.Options);
await benefits.Database.MigrateAsync();
var overtimeOptions = new DbContextOptionsBuilder<OvertimeDbContext>();
OvertimeDbContext.Configure(overtimeOptions, connection);
await using var overtime = new OvertimeDbContext(overtimeOptions.Options);
await overtime.Database.MigrateAsync();
var organizationSeeder = new OrganizationSeeder(organization);
await organizationSeeder.SeedAsync();
IReadOnlyList<(Guid CompanyId, string CompanyCode, Guid EmployeeId, string Username, string Email)> defaultAccounts = [];
if (!args.Contains("--reference-only"))
    defaultAccounts = await new OrganizationDefaultDataSeeder(organization).SeedAsync();
var companyIds = await organization.Companies.IgnoreQueryFilters().Select(company => company.Id).ToArrayAsync();
await new PersonnelReferenceSeeder(personnel).SeedAsync(companyIds);
await new EmployeeRelationsReferenceSeeder(employeeRelations).SeedAsync(companyIds);
await new RecruitmentSeeder(recruitment).SeedAsync(companyIds);
await new OnboardingSeeder(onboarding).SeedAsync(companyIds);
await new OffboardingSeeder(offboarding).SeedAsync(companyIds);
await new PerformanceSeeder(performance).SeedAsync(companyIds);
await new BenefitsSeeder(benefits).SeedAsync(companyIds);
await new OvertimeSeeder(new OvertimeStore(overtime)).SeedAsync(companyIds);
var settings = config.GetSection("Identity").Get<IdentitySettings>() ?? new IdentitySettings();
if (!settings.IsValid()) throw new InvalidOperationException("Invalid Identity settings.");
var seeder = new IdentitySeeder(identity, new PasswordService(settings));
if (args.Contains("--reference-only"))
{
    await seeder.SeedGrantsAsync();
    if (args.Contains("--grant-group-administrator")) await seeder.GrantGroupAdministratorAsync();
    await seeder.LinkAdministratorEmployeeAsync(OrganizationSeeder.DefaultEmployeeId);
    await new NavigationSeeder(navigation).SeedAsync();
    Console.WriteLine("Identity registry and administrator role synchronized.");
    Console.WriteLine("Navigation menus synchronized.");
    return;
}
await seeder.SeedAsync(Environment.GetEnvironmentVariable("HRIS_ADMIN_PASSWORD"));
if (args.Contains("--grant-group-administrator")) await seeder.GrantGroupAdministratorAsync();
await seeder.LinkAdministratorEmployeeAsync(OrganizationSeeder.DefaultEmployeeId);
if (defaultAccounts.Count > 0)
{
    await new DefaultUserAccountSeeder(identity).SeedAsync(defaultAccounts);
    Console.WriteLine($"Default employee accounts seeded: {defaultAccounts.Count}.");
}
await new NavigationSeeder(navigation).SeedAsync();
Console.WriteLine("Navigation menus initialized.");
var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ??
    Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";
if (string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase))
{
    var sample = await organizationSeeder.EnsureDevelopmentSampleBiometricAsync();
    if (sample is { } biometric)
    {
        var directory = new TimekeepingOrganizationDirectory(organization);
        var repository = new RawAttendanceRepository(timekeeping);
        var import = new RawAttendanceImportService(new LocalRawAttendanceSource(timekeeping), directory,
            repository, TimeProvider.System);
        var result = await new SimulationAttendanceSeeder(import)
            .SeedAsync(biometric.CompanyId, biometric.BiometricsId);
        Console.WriteLine($"Simulation raw attendance seeded: {result.Imported} imported, {result.Skipped} skipped.");
    }
}
Console.WriteLine("Identity initialization complete.");

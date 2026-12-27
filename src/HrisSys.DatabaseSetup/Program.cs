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
await new OrganizationSeeder(organization).SeedAsync();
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
await new NavigationSeeder(navigation).SeedAsync();
Console.WriteLine("Navigation menus initialized.");
Console.WriteLine("Identity initialization complete.");

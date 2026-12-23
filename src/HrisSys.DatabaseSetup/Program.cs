using Identity.Application.Services;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Organization.Infrastructure.Persistence;

var config = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json").AddEnvironmentVariables().Build();
var connection = config.GetConnectionString("HrisSys") ?? throw new InvalidOperationException("Missing database connection.");
await using var organization = new OrganizationDbContext(
    new DbContextOptionsBuilder<OrganizationDbContext>().UseSqlServer(connection).Options);
await using var identity = new IdentityDbContext(
    new DbContextOptionsBuilder<IdentityDbContext>().UseSqlServer(connection).Options);
Console.WriteLine($"Initializing {identity.Database.GetDbConnection().Database}.");
await organization.Database.MigrateAsync();
await identity.Database.MigrateAsync();
await new OrganizationSeeder(organization).SeedAsync();
var seeder = new IdentitySeeder(identity, new PasswordService());
await seeder.SeedGrantsAsync();
Console.WriteLine("Migrations, organization reference data, administrator role and permissions are up to date.");
if (args.Contains("--reference-only")) return;

string? password = null;
if (!await identity.Users.AnyAsync(u => u.Id == AdministrationService.AdministratorId))
{
    password = Environment.GetEnvironmentVariable("HRIS_ADMIN_PASSWORD");
    if (string.IsNullOrEmpty(password))
    {
        if (Console.IsInputRedirected)
            throw new InvalidOperationException("Run interactively in CMD or supply HRIS_ADMIN_PASSWORD.");
        Console.WriteLine("Create the ADMINISTRATOR account. Enter 12 to 256 characters. Input is hidden.");
        while (true)
        {
            password = ReadPassword("Password");
            if (string.IsNullOrWhiteSpace(password) || password.Length is < 12 or > 256)
            {
                Console.WriteLine("Use 12 to 256 characters.");
                continue;
            }
            if (ReadPassword("Confirm password") == password) break;
            Console.WriteLine("Passwords do not match. Try again.");
        }
    }
}
await seeder.SeedAsync(password);
Console.WriteLine("ADMINISTRATOR is ready. Existing passwords are never reset by setup.");

static string ReadPassword(string label)
{
    Console.Write(label + ": ");
    var input = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace)
        {
            if (input.Length > 0) input.Length--;
        }
        else if (!char.IsControl(key.KeyChar)) input.Append(key.KeyChar);
    }
    Console.WriteLine();
    return input.ToString();
}

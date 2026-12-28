using Leave.Application;
using Leave.Infrastructure;
using Leave.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Scheduling.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class LeaveBalanceSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task ConcurrentDebitsCommitOnlyOneLedgerEntryWhenTheBalanceCannotCoverBoth()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_LeaveTest_"
            + Guid.NewGuid().ToString("N");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var services = new ServiceCollection();
        services.AddOrganizationInfrastructure(configuration);
        services.AddLeaveInfrastructure(configuration);
        services.AddSchedulingInfrastructure(configuration);
        services.AddSingleton<ICompanyContext, TestCompany>();
        services.AddSingleton<ILeaveAccess, TestAccess>();
        services.AddSingleton(TimeProvider.System);
        await using var provider = services.BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var organization = setup.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        var db = setup.ServiceProvider.GetRequiredService<LeaveDbContext>();

        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            await db.Database.MigrateAsync();
            var policy = setup.ServiceProvider.GetRequiredService<LeavePolicyService>();
            var type = await policy.SaveAsync(null, new("VAC", "Vacation", null, true, true, false, 0, null,
                true, true, null, null), default);
            var balances = setup.ServiceProvider.GetRequiredService<LeaveBalanceService>();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var period = await balances.SavePeriodAsync(null, new(type.Id, "Current", today, today.AddDays(30), null), default);
            var employeeId = OrganizationSeeder.DefaultEmployeeId;
            var grant = new LeaveGrantInput(employeeId, type.Id, period.Id, 3.5m, "Opening", "opening");
            var opening = await balances.GrantAsync(grant, default);
            Assert.Equal(opening.Entry.Id, (await balances.GrantAsync(grant, default)).Entry.Id);

            var results = await Task.WhenAll(AdjustAsync("debit1"), AdjustAsync("debit2"));
            Assert.Single(results, value => value);
            var balance = Assert.Single(await balances.MyBalancesAsync(default));
            Assert.Equal(1.5m, balance.AvailableDays);
            var entries = await balances.HistoryAsync(employeeId, type.Id, period.Id, null, default);
            Assert.Equal(2, entries.Length);
            Assert.Equal(balance.AvailableDays, entries.Sum(entry => entry.GrantedDelta + entry.AdjustedDelta));

            async Task<bool> AdjustAsync(string key)
            {
                await using var request = provider.CreateAsyncScope();
                var service = request.ServiceProvider.GetRequiredService<LeaveBalanceService>();
                try
                {
                    await service.AdjustAsync(new(employeeId, type.Id, period.Id, -2m, "Correction", key), default);
                    return true;
                }
                catch (InvalidOperationException error) when (error.Message.Contains("balance negative"))
                {
                    return false;
                }
            }
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class TestCompany : ICompanyContext
    {
        public Guid? CompanyId => Company.DefaultId;
        public bool CanReadCompany(Guid companyId) => companyId == CompanyId;
        public bool CanWriteCompany(Guid companyId) => companyId == CompanyId;
    }

    private sealed class TestAccess : ILeaveAccess
    {
        public LeaveActor RequireCompany(string permission, bool write) =>
            new(Company.DefaultId, Guid.Empty, OrganizationSeeder.DefaultEmployeeId);
    }
}

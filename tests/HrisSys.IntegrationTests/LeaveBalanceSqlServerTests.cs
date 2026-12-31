using Leave.Application;
using Leave.Infrastructure;
using Leave.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
            await db.GetService<IMigrator>().MigrateAsync("20261230091208_AddLeaveOvertimeCreditReferences");
            var oldTypeId = Guid.NewGuid();
            var oldPeriodId = Guid.NewGuid();
            var oldAppId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Leave].[LeaveTypes] ([Id], [CompanyId], [Code], [NormalizedCode], [Name],
                    [IsPaid], [RequiresBalance], [RequiresAttachment], [MinimumNoticeDays], [DefaultEligible], [IsActive], [CreatedAtUtc])
                VALUES ({oldTypeId}, {Company.DefaultId}, 'LEGACY', 'LEGACY', 'Legacy policy', 1, 0, 0, 2, 1, 1, SYSUTCDATETIME());
                INSERT INTO [Leave].[LeavePeriods] ([Id], [CompanyId], [LeaveTypeId], [Name], [StartDate], [EndDate], [CreatedAtUtc])
                VALUES ({oldPeriodId}, {Company.DefaultId}, {oldTypeId}, 'Historical', '20250101', '20251231', SYSUTCDATETIME());
                INSERT INTO [Leave].[LeaveApplications] ([Id], [CompanyId], [EmployeeId], [AuthorUserId],
                    [LeaveTypeId], [LeavePeriodId], [StartDate], [EndDate], [Reason], [HasExplicitDays],
                    [TotalDays], [Status], [Revision], [CreatedAtUtc])
                VALUES ({oldAppId}, {Company.DefaultId}, {OrganizationSeeder.DefaultEmployeeId}, {Guid.Empty},
                    {oldTypeId}, {oldPeriodId}, '20250203', '20250203', 'Legacy approved leave', 1, 0.5, 'Approved', 1, SYSUTCDATETIME());
                INSERT INTO [Leave].[LeaveApplicationDays] ([CompanyId], [ApplicationId], [Date], [Portion])
                VALUES ({Company.DefaultId}, {oldAppId}, '20250203', 3);
                """);
            await db.Database.MigrateAsync();
            var policy = setup.ServiceProvider.GetRequiredService<LeavePolicyService>();
            var legacy = await policy.GetAsync(oldTypeId, default);
            Assert.Equal(new Leave.Domain.LeavePolicySettings(), legacy.Settings);
            Assert.Equal(2, legacy.MinimumNoticeDays);
            var oldCoverage = Assert.Single(await setup.ServiceProvider.GetRequiredService<IApprovedLeaveCoverageReader>()
                .ReadApprovedAsync(Company.DefaultId, OrganizationSeeder.DefaultEmployeeId, new(2025, 2, 3), new(2025, 2, 3), default));
            Assert.Equal(oldAppId, oldCoverage.ApplicationId);
            Assert.Equal(0.5m, oldCoverage.Day.Days);
            Assert.Null(oldCoverage.IsPaid);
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

            var credits = setup.ServiceProvider.GetRequiredService<LeaveCreditService>();
            var local = (await setup.ServiceProvider.GetRequiredService<ILeaveCalendarProvider>()
                .GetClockAsync(Company.DefaultId, default)).LocalToday;
            var automatic = await policy.SaveAsync(null, new("AUTO", "Automatic", null, true, true, false, 0, null,
                true, true, null, null, new(12, Leave.Domain.LeaveCreditMethod.Monthly, MaximumCarryoverDays: 1,
                    CreditExpirationDays: 1)), default);
            var prior = await balances.SavePeriodAsync(null, new(automatic.Id, "Prior", local.AddDays(-30), local.AddDays(-1), null), default);
            var next = await balances.SavePeriodAsync(null, new(automatic.Id, "Next", local, local.AddDays(30), null), default);
            var accrual = new LeaveCreditInput(LeaveCreditOperation.Accrue, prior.Id, [employeeId], local.AddDays(-1));
            Assert.Equal("Ready", Assert.Single(await credits.RunAsync(accrual, false, default)).Status);
            Assert.Equal(1m, Assert.Single(await credits.RunAsync(accrual, true, default)).Days);
            Assert.Equal("Already recorded", Assert.Single(await credits.RunAsync(accrual, true, default)).Status);
            var carry = new LeaveCreditInput(LeaveCreditOperation.CarryOver, next.Id, [employeeId], local);
            Assert.Equal("Recorded", Assert.Single(await credits.RunAsync(carry, true, default)).Status);
            Assert.Equal("Already recorded", Assert.Single(await credits.RunAsync(carry, true, default)).Status);
            var expiredGrant = new LeaveCreditInput(LeaveCreditOperation.Allocate, prior.Id, [employeeId], local.AddDays(-4),
                2m, "Backdated allocation", Guid.NewGuid());
            Assert.Equal("Recorded", Assert.Single(await credits.RunAsync(expiredGrant, true, default)).Status);
            Assert.Equal("Expired", Assert.Single(await credits.RunAsync(
                new(LeaveCreditOperation.Expire, prior.Id, [employeeId], local), true, default)).Status);
            var oldBalance = Assert.Single(await balances.ListBalancesAsync(employeeId, automatic.Id, prior.Id, default));
            Assert.Equal(0m, oldBalance.AvailableDays);
            Assert.Equal(2m, oldBalance.ExpiredDays);
            Assert.Equal(1m, Assert.Single(await balances.ListBalancesAsync(employeeId, automatic.Id, next.Id, default)).AvailableDays);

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

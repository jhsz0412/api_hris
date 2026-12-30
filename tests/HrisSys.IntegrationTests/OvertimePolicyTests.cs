using Microsoft.EntityFrameworkCore;
using Overtime.Application;
using Overtime.Domain;
using Overtime.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class OvertimePolicyTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task PolicyRevisionsAreCompanyScopedEffectiveDatedAndIdempotent()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OvertimeTest_"
            + Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<OvertimeDbContext>();
        OvertimeDbContext.Configure(options, connection);
        await using var db = new OvertimeDbContext(options.Options);
        try
        {
            await db.Database.MigrateAsync();
            var company = Guid.NewGuid();
            var other = Guid.NewGuid();
            var store = new OvertimeStore(db);
            var seed = new OvertimeSeeder(store);
            await seed.SeedAsync([company, other]);
            await seed.SeedAsync([company, other]);
            var service = new OvertimePolicyService(new Access(company), store, new PolicyDirectory());
            var starter = Assert.Single(await service.ListAsync(default));
            Assert.Null(starter.EffectiveFrom);
            Assert.Null(starter.Rules.Cto);

            var firstDate = new DateOnly(2027, 1, 1);
            var input = new PublishOvertimePolicy(Guid.NewGuid(), "Company policy", firstDate,
                new OvertimeRules { AllowAfterShift = true, MaximumDailyMinutes = 180 });
            var published = await service.PublishAsync(input, default);
            Assert.Equal(published.Id, (await service.PublishAsync(input, default)).Id);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.PublishAsync(input with { Name = "Changed" }, default));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.PublishAsync(input with { OperationId = Guid.NewGuid() }, default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.PublishAsync(input with
            {
                OperationId = Guid.NewGuid(), EffectiveFrom = firstDate.AddDays(1),
                Rules = input.Rules with { Cto = new(Guid.NewGuid(), 1, 1, 480, 180, 30, "Approved rule") }
            }, default));

            var second = await service.PublishAsync(input with
            {
                OperationId = Guid.NewGuid(), EffectiveFrom = firstDate.AddMonths(1),
                Rules = input.Rules with { MaximumDailyMinutes = 120 }
            }, default);
            Assert.Null(await store.PolicyAtAsync(company, firstDate.AddDays(-1), default));
            Assert.Equal(180, (await store.PolicyAtAsync(company, firstDate, default))!.Rules().MaximumDailyMinutes);
            Assert.Equal(second.Id, (await store.PolicyAtAsync(company, firstDate.AddMonths(1), default))!.Id);
            Assert.Null(await store.PolicyAtAsync(other, firstDate, default));
            Assert.Single(await store.PoliciesAsync(other, default));
            Assert.Equal(3, await db.AuditLogs.CountAsync(x => x.CompanyId == company));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class Access(Guid company) : IOvertimeAccess
    {
        public OvertimeActor Require(string permission, bool write) => new(company, Guid.NewGuid(), null);
    }

    private sealed class PolicyDirectory : IOvertimePolicyDirectory
    {
        public Task<OvertimePolicyOptions> OptionsAsync(Guid company, CancellationToken ct) =>
            Task.FromResult(new OvertimePolicyOptions([], [], []));
    }
}

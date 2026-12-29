using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HrisSys.IntegrationTests;

public sealed class IdentityOffboardingAccessTests
{
    [Fact]
    public async Task SeparationRevokesSessionsOnlyWhenNoActiveCompanyMembershipRemains()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new IdentityDbContext(options);
        var company = Guid.NewGuid();
        var otherCompany = Guid.NewGuid();
        var employee = Guid.NewGuid();
        var first = new User { Username = "offboarding-first" };
        var second = new User { Username = "offboarding-second" };
        db.Users.AddRange(first, second);
        db.CompanyMemberships.AddRange(
            new CompanyMembership { PrincipalId = first.Id, CompanyId = company, EmployeeId = employee },
            new CompanyMembership { PrincipalId = second.Id, CompanyId = company, EmployeeId = employee },
            new CompanyMembership { PrincipalId = second.Id, CompanyId = otherCompany, EmployeeId = Guid.NewGuid() });
        var firstSession = Session(first.Id);
        var secondSession = Session(second.Id);
        db.UserSessions.AddRange(firstSession, secondSession);
        var firstRefresh = Refresh(firstSession.Id);
        var secondRefresh = Refresh(secondSession.Id);
        db.RefreshTokens.AddRange(firstRefresh, secondRefresh);
        await db.SaveChangesAsync();

        var repository = new IdentityRepository(db, new CurrentAccess());
        var deactivated = await repository.DeactivateCompanyMembershipsAsync(company, employee, default);

        Assert.Equal(2, deactivated);
        Assert.NotNull((await db.UserSessions.SingleAsync(x => x.Id == firstSession.Id)).RevokedAtUtc);
        Assert.Null((await db.UserSessions.SingleAsync(x => x.Id == secondSession.Id)).RevokedAtUtc);
        Assert.NotNull((await db.RefreshTokens.SingleAsync(x => x.Id == firstRefresh.Id)).RevokedAtUtc);
        Assert.Null((await db.RefreshTokens.SingleAsync(x => x.Id == secondRefresh.Id)).RevokedAtUtc);
        Assert.False(await db.CompanyMemberships.AnyAsync(x =>
            x.PrincipalId == first.Id && x.CompanyId == company && x.IsActive));
        Assert.True(await db.CompanyMemberships.AnyAsync(x =>
            x.PrincipalId == second.Id && x.CompanyId == otherCompany && x.IsActive));
    }

    private static UserSession Session(Guid userId) => new()
    {
        UserId = userId,
        AuthenticatedAtUtc = DateTime.UtcNow,
        LastActivityAtUtc = DateTime.UtcNow,
        AbsoluteExpiresAtUtc = DateTime.UtcNow.AddDays(1),
        AuthenticationMethod = "password",
        SecurityStampAtCreation = Guid.NewGuid(),
        AccessVersion = "access"
    };

    private static RefreshToken Refresh(Guid sessionId) => new()
    {
        UserSessionId = sessionId,
        TokenHash = Guid.NewGuid().ToString("N"),
        ExpiresAtUtc = DateTime.UtcNow.AddDays(1)
    };
}

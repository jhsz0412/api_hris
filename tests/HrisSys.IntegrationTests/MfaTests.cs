using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;

namespace HrisSys.IntegrationTests;

public sealed class MfaTests : IDisposable
{
    private readonly TestClock clock = new();
    private readonly ServiceProvider services;
    private readonly IServiceScope scope;
    private readonly IdentityDbContext db;
    private readonly MfaService mfa;

    public MfaTests()
    {
        var database = Guid.NewGuid().ToString();
        services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider())
            .AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database))
            .AddScoped<IIdentityRepository, IdentityRepository>()
            .AddIdentityMfa()
            .BuildServiceProvider(validateScopes: true);
        scope = services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        mfa = scope.ServiceProvider.GetRequiredService<MfaService>();
    }

    private async Task<User> AddUserAsync(string name = "member")
    {
        var user = new User { Username = name };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private MfaSession Session(User user, bool satisfied = true) =>
        new(user.Id, Guid.NewGuid(), clock.GetUtcNow().ToUnixTimeSeconds(), satisfied);

    private string Code(MfaEnrollment enrollment) =>
        new Totp(Base32Encoding.ToBytes(enrollment.Secret)).ComputeTotp(clock.GetUtcNow().UtcDateTime);

    private async Task<string> LoginChallengeAsync(User user)
    {
        var result = await mfa.BeginAsync(user, "password", false, default);
        Assert.NotNull(result);
        Assert.False(result.RequiresEnrollment);
        Assert.Null(result.AccessToken);
        return Assert.IsType<string>(result.ChallengeToken);
    }

    private async Task<(MfaEnrollment Enrollment, string[] Codes)> EnrollAsync(User user)
    {
        var session = Session(user, false);
        var enrollment = await mfa.StartAsync(null, session, default);
        Assert.NotNull(enrollment);
        var result = await mfa.ConfirmAsync(null, session, Code(enrollment), default);
        Assert.NotNull(result);
        return (enrollment, result.RecoveryCodes);
    }

    [Fact]
    public async Task RequiredEnrollmentDoesNotIssueTokensAndCannotBeUsedForLogin()
    {
        var user = await AddUserAsync();
        var stamp = user.SecurityStamp;
        Assert.Null(await mfa.BeginAsync(user, "password", false, default));
        var login = await mfa.BeginAsync(user, "password", true, default);
        Assert.NotNull(login);
        Assert.True(login.RequiresEnrollment);
        Assert.Null(login.AccessToken);
        Assert.Null(login.RefreshSecret);
        var token = Assert.IsType<string>(login.ChallengeToken);
        var challenge = await db.Set<AuthenticationChallenge>().SingleAsync();
        Assert.NotEqual(token, challenge.ChallengeTokenHash);
        var setup = await mfa.StartAsync(token, null, default);
        Assert.NotNull(setup);
        Assert.StartsWith("otpauth://totp/HrisSys:member?", setup.AuthenticatorUri);
        Assert.NotEqual(setup.Secret, challenge.PendingProtectedSecret);
        Assert.Null(await mfa.StartAsync(token, null, default));
        Assert.Null(await mfa.VerifyAsync(token, Code(setup), default));
        var codes = await mfa.ConfirmAsync(token, null, Code(setup), default);
        Assert.NotNull(codes);
        Assert.Equal(10, codes.RecoveryCodes.Distinct().Count());
        Assert.All(await db.Set<MfaRecoveryCode>().ToListAsync(), row => Assert.DoesNotContain(row.CodeHash, codes.RecoveryCodes));
        Assert.Null(challenge.PendingProtectedSecret);
        Assert.NotNull(challenge.CompletedAtUtc);
        Assert.NotEqual(stamp, user.SecurityStamp);
        Assert.Null(await mfa.ConfirmAsync(token, null, Code(setup), default));
        var signIn = await LoginChallengeAsync(user);
        Assert.Null(await mfa.StartAsync(signIn, Session(user), default));
        Assert.Null(await mfa.VerifyAsync(signIn, Code(setup), default));
    }

    [Fact]
    public async Task OtpStepCannotBeReusedEvenWithAnotherChallengeAndRecoveryCodesAreSingleUse()
    {
        var user = await AddUserAsync();
        var (setup, codes) = await EnrollAsync(user);
        clock.Advance(60);
        var first = await LoginChallengeAsync(user);
        var second = await LoginChallengeAsync(user);
        var proof = await mfa.VerifyAsync(first, Code(setup), default);
        Assert.NotNull(proof);
        Assert.Equal((user.Id, "password", user.SecurityStamp), proof.Value);
        Assert.Null(await mfa.VerifyAsync(first, codes[0], default));
        db.ChangeTracker.Clear();
        Assert.Null(await mfa.VerifyAsync(second, Code(setup), default));
        Assert.NotNull(await mfa.VerifyAsync(second, codes[0], default));
        Assert.Null(await mfa.VerifyAsync(await LoginChallengeAsync(user), codes[0], default));
        Assert.Single(await db.Set<MfaRecoveryCode>().Where(c => c.UsedAtUtc != null).ToListAsync());
        Assert.True(await db.AuthenticationAuditLogs.AnyAsync(a => a.EventType == "MfaRecoveryFailed" &&
            a.TargetUserId == user.Id && a.Outcome == "Failure"));
    }

    [Fact]
    public async Task ExpiryFailureLimitAndStampChangesBlockOtherwiseValidRecoveryCodes()
    {
        var user = await AddUserAsync();
        var (_, codes) = await EnrollAsync(user);
        var exhausted = await LoginChallengeAsync(user);
        for (int i = 0; i < 5; i++)
            Assert.Null(await mfa.VerifyAsync(exhausted, "invalid", default));
        Assert.Null(await mfa.VerifyAsync(exhausted, codes[0], default));
        Assert.True(await db.Set<AuthenticationChallenge>().AnyAsync(x => x.AttemptCount == 5 && x.RevokedAtUtc != null));
        var expired = await LoginChallengeAsync(user);
        clock.Advance(300);
        Assert.Null(await mfa.VerifyAsync(expired, codes[0], default));
        var stale = await LoginChallengeAsync(user);
        user.InvalidateSessions();
        await db.SaveChangesAsync();
        Assert.Null(await mfa.VerifyAsync(stale, codes[0], default));
        Assert.NotNull(await mfa.VerifyAsync(await LoginChallengeAsync(user), codes[0], default));
    }

    [Fact]
    public async Task ReplacementIsSessionBoundAndKeepsTheOldMethodUntilConfirmation()
    {
        var user = await AddUserAsync();
        var (_, codes) = await EnrollAsync(user);
        var session = Session(user);
        Assert.Null(await mfa.StartAsync(null, Session(user, false), default));
        Assert.Null(await mfa.StartAsync(null, session with { AuthTime = session.AuthTime - 300 }, default));
        var replacement = await mfa.StartAsync(null, session, default);
        Assert.NotNull(replacement);
        Assert.Null(await mfa.ConfirmAsync(null, Session(user), Code(replacement), default));
        Assert.Null(await mfa.ConfirmAsync(null, session, "bad", default));
        Assert.NotNull(await mfa.VerifyAsync(await LoginChallengeAsync(user), codes[0], default));
        var stamp = user.SecurityStamp;
        Assert.NotNull(await mfa.ConfirmAsync(null, session, Code(replacement), default));
        Assert.NotEqual(stamp, user.SecurityStamp);
        Assert.Null(await mfa.VerifyAsync(await LoginChallengeAsync(user), codes[1], default));
        clock.Advance(60);
        Assert.NotNull(await mfa.VerifyAsync(await LoginChallengeAsync(user), Code(replacement), default));
    }

    [Fact]
    public async Task RegenerationAndRemovalRequireRecentMfaAndRotateTheStamp()
    {
        var user = await AddUserAsync();
        var (_, codes) = await EnrollAsync(user);
        var stale = Session(user);
        clock.Advance(301);
        Assert.Null(await mfa.RegenerateAsync(stale, default));
        Assert.False(await mfa.RemoveAsync(stale, default));
        Assert.Null(await mfa.RegenerateAsync(Session(user, false), default));
        Assert.False(await mfa.RemoveAsync(Session(user, false), default));
        var stamp = user.SecurityStamp;
        var next = await mfa.RegenerateAsync(Session(user), default);
        Assert.NotNull(next);
        Assert.NotEqual(stamp, user.SecurityStamp);
        var login = await LoginChallengeAsync(user);
        Assert.Null(await mfa.VerifyAsync(login, codes[0], default));
        Assert.NotNull(await mfa.VerifyAsync(login, next.RecoveryCodes[0], default));
        stamp = user.SecurityStamp;
        Assert.True(await mfa.RemoveAsync(Session(user), default));
        Assert.NotEqual(stamp, user.SecurityStamp);
        Assert.Null((await db.Set<UserMfaMethod>().SingleAsync()).ProtectedSecret);
        Assert.False(await db.Set<MfaRecoveryCode>().AnyAsync(c => c.UsedAtUtc == null && c.RevokedAtUtc == null));
        Assert.Null(await mfa.BeginAsync(user, "password", false, default));
    }

    [Fact]
    public async Task AdminResetRejectsSelfAndProtectedRoles()
    {
        var admin = await AddUserAsync("operator");
        var user = await AddUserAsync();
        var system = await AddUserAsync("protected");
        var role = new Role { Name = "System administrator", IsSystemRole = true };
        db.Add(new UserRole { UserId = system.Id, RoleId = role.Id, Role = role });
        await db.SaveChangesAsync();
        await EnrollAsync(user);
        await EnrollAsync(system);
        db.ChangeTracker.Clear();
        Assert.False(await mfa.AdminResetAsync(Session(user), user.Id, default));
        Assert.False(await mfa.AdminResetAsync(Session(admin), system.Id, default));
        Assert.True(await mfa.AdminResetAsync(Session(admin), user.Id, default));
        Assert.True((await db.Set<UserMfaMethod>().SingleAsync(m => m.UserId == system.Id)).IsEnabled);
        Assert.False((await db.Set<UserMfaMethod>().SingleAsync(m => m.UserId == user.Id)).IsEnabled);
    }

    [Fact]
    public async Task ConcurrentRecoveryCodeReadersCannotBothCommit()
    {
        var user = await AddUserAsync();
        await EnrollAsync(user);
        using var other = services.CreateScope();
        var first = scope.ServiceProvider.GetRequiredService<IMfaRepository>();
        var second = other.ServiceProvider.GetRequiredService<IMfaRepository>();
        var a = (await first.UnusedCodesAsync(user.Id, default)).First();
        var b = (await second.UnusedCodesAsync(user.Id, default)).Single(c => c.Id == a.Id);
        a.Use(clock.GetUtcNow().UtcDateTime);
        b.Use(clock.GetUtcNow().UtcDateTime);
        Assert.True(await first.SaveOutcomeAsync("MfaRecovery", user.Id, true, default));
        Assert.False(await second.SaveOutcomeAsync("MfaRecovery", user.Id, true, default));
    }

    public void Dispose()
    {
        scope.Dispose();
        services.Dispose();
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(int seconds) => now = now.AddSeconds(seconds);
    }
}

using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HrisSys.IntegrationTests;

public sealed class AccountRecoveryTests : IDisposable
{
    private const string Address = "member@example.test";
    private readonly TestMail mail = new();
    private readonly ServiceProvider services;
    private readonly IServiceScope scope;
    private readonly IdentityDbContext db;
    private readonly AccountActionService actions;
    private readonly IPasswordService passwords;

    public AccountRecoveryTests()
    {
        var database = Guid.NewGuid().ToString();
        var configuration = new ConfigurationBuilder().Build();
        services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<IAccountActionEmail>(mail)
            .AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database))
            .AddSingleton<IPasswordService, PasswordService>()
            .AddScoped<IIdentityRepository, IdentityRepository>()
            .AddIdentityRecovery(configuration)
            .BuildServiceProvider(validateScopes: true);
        scope = services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        actions = scope.ServiceProvider.GetRequiredService<AccountActionService>();
        passwords = scope.ServiceProvider.GetRequiredService<IPasswordService>();
    }

    private async Task<User> CreateAsync(bool local = true, bool confirmed = true)
    {
        var user = new User { Username = "member" };
        user.Configure(null, Address, false);
        if (local) user.ChangePassword(passwords.Hash(Guid.NewGuid().ToString()));
        if (confirmed) user.ConfirmEmail();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task RecoveryChangesPasswordRevokesSessionsAndInvalidatesAllLinks()
    {
        var user = await CreateAsync();
        var stamp = user.SecurityStamp;
        db.Set<UserSession>().Add(new UserSession
        {
            UserId = user.Id, SecurityStampAtCreation = stamp, AuthenticationMethod = "password",
            AccessVersion = user.AccessVersion(), AuthenticatedAtUtc = DateTime.UtcNow,
            LastActivityAtUtc = DateTime.UtcNow, AbsoluteExpiresAtUtc = DateTime.UtcNow.AddHours(1)
        });
        await db.SaveChangesAsync();
        await actions.SendRecoveryAsync(Address.ToUpperInvariant(), default);
        await actions.SendRecoveryAsync(Address, default);
        Assert.Equal(2, mail.Messages.Count);
        var first = mail.Messages[0].Secret;
        var second = mail.Messages[1].Secret;
        Assert.NotEqual(first, second);
        Assert.All(await db.Set<AccountActionToken>().ToListAsync(), t =>
        {
            Assert.Equal(64, t.TokenHash.Length);
            Assert.DoesNotContain(first, t.TokenHash);
            Assert.DoesNotContain(second, t.TokenHash);
        });
        db.ChangeTracker.Clear();
        Assert.False(await actions.VerifyEmailAsync(first, default));
        var password = Guid.NewGuid().ToString();
        Assert.True(await actions.ResetPasswordAsync(first, password, default));
        db.ChangeTracker.Clear();
        var updated = await db.Users.Include(u => u.Credential).SingleAsync();
        Assert.NotEqual(stamp, updated.SecurityStamp);
        Assert.True(passwords.Verify(updated.Credential!.PasswordHash, password));
        Assert.NotNull((await db.Set<UserSession>().SingleAsync()).RevokedAtUtc);
        Assert.Single(await db.Set<AccountActionToken>().Where(t => t.ConsumedAtUtc != null).ToListAsync());
        Assert.Single(await db.Set<AccountActionToken>().Where(t => t.RevokedAtUtc != null).ToListAsync());
        Assert.False(await actions.ResetPasswordAsync(first, password, default));
        Assert.False(await actions.ResetPasswordAsync(second, password, default));
    }

    [Fact]
    public async Task UnknownUnconfirmedExternalAndInactiveAccountsReceiveNoPasswordReset()
    {
        var user = await CreateAsync(local: false);
        await actions.SendRecoveryAsync("absent@example.test", default);
        await actions.SendRecoveryAsync(Address, default);
        user.ChangePassword(passwords.Hash(Guid.NewGuid().ToString()));
        user.Configure(null, "changed@example.test", false);
        await db.SaveChangesAsync();
        await actions.SendRecoveryAsync(user.Email!, default);
        user.ConfirmEmail();
        user.SetActive(false, "Test");
        await db.SaveChangesAsync();
        await actions.SendRecoveryAsync(user.Email!, default);
        Assert.Empty(mail.Messages);
        Assert.Empty(await db.Set<AccountActionToken>().ToListAsync());
    }

    [Fact]
    public async Task EmailChangeRequiresASeparateVerificationForTheNewAddress()
    {
        var user = await CreateAsync(confirmed: false);
        Assert.True(await actions.SendVerificationAsync(user, default));
        var original = Assert.Single(mail.Messages).Secret;
        user.Configure(null, "new@example.test", false);
        await db.SaveChangesAsync();
        Assert.False(await actions.VerifyEmailAsync(original, default));
        Assert.Null(user.EmailConfirmedAtUtc);
        Assert.True(await actions.ResendVerificationAsync(user.Id, default));
        var latest = mail.Messages.Last();
        Assert.Equal(user.Email, latest.Address);
        Assert.Equal(AccountActionPurpose.VerifyEmail, latest.Purpose);
        Assert.True(await actions.VerifyEmailAsync(latest.Secret, default));
        Assert.NotNull(user.EmailConfirmedAtUtc);
        Assert.False(await actions.VerifyEmailAsync(latest.Secret, default));
    }

    [Fact]
    public async Task InvitationCreatesTheFirstCredentialOnlyAfterAcceptance()
    {
        var user = await CreateAsync(local: false, confirmed: false);
        Assert.True(await actions.SendInvitationAsync(user, default));
        var invitation = Assert.Single(mail.Messages);
        Assert.Equal(AccountActionPurpose.AcceptInvitation, invitation.Purpose);
        var password = Guid.NewGuid().ToString();
        Assert.False(await actions.ResetPasswordAsync(invitation.Secret, password, default));
        Assert.Null(user.Credential);
        Assert.True(await actions.AcceptInvitationAsync(invitation.Secret, password, default));
        db.ChangeTracker.Clear();
        var updated = await db.Users.Include(u => u.Credential).SingleAsync();
        Assert.NotNull(updated.EmailConfirmedAtUtc);
        Assert.True(passwords.Verify(updated.Credential!.PasswordHash, password));
        Assert.False(await actions.AcceptInvitationAsync(invitation.Secret, password, default));
        Assert.False(await actions.SendInvitationAsync(updated, default));
    }

    [Fact]
    public async Task FailedDeliveryRevokesThePersistedToken()
    {
        await CreateAsync();
        mail.Fail = true;
        await actions.SendRecoveryAsync(Address, default);
        db.ChangeTracker.Clear();
        Assert.NotNull((await db.Set<AccountActionToken>().SingleAsync()).RevokedAtUtc);
    }

    [Fact]
    public async Task TwoReadersCannotCommitConsumptionOfTheSameToken()
    {
        var user = await CreateAsync();
        await actions.SendRecoveryAsync(Address, default);
        var secret = Assert.Single(mail.Messages).Secret;
        using var otherScope = services.CreateScope();
        var first = scope.ServiceProvider.GetRequiredService<IAccountActionStore>();
        var second = otherScope.ServiceProvider.GetRequiredService<IAccountActionStore>();
        var a = await first.FindAsync(secret, default);
        var b = await second.FindAsync(secret, default);
        Assert.True(a!.TryConsume(user.Id, user.SecurityStamp, a.Purpose, DateTime.UtcNow));
        Assert.True(b!.TryConsume(user.Id, user.SecurityStamp, b.Purpose, DateTime.UtcNow));
        Assert.True(await first.TryCommitAsync(default));
        Assert.False(await second.TryCommitAsync(default));
    }

    [Fact]
    public void DeliveryDefaultsOffAndRejectsIncompleteConfigurationWhenEnabled()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        using var disabled = new ServiceCollection().AddIdentityRecovery(config).BuildServiceProvider();
        Assert.False(disabled.GetRequiredService<IAccountActionEmail>().DeliveryEnabled);
        config["Identity:Recovery:Enabled"] = "true";
        using var invalid = new ServiceCollection().AddIdentityRecovery(config).BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(() => invalid.GetRequiredService<IAccountActionEmail>().DeliveryEnabled);
    }

    public void Dispose()
    {
        scope.Dispose();
        services.Dispose();
    }

    private sealed class TestMail : IAccountActionEmail
    {
        public bool DeliveryEnabled => true;
        public bool Fail { get; set; }
        public List<(string Address, AccountActionPurpose Purpose, string Secret)> Messages { get; } = [];
        public Task SendAsync(string recipient, AccountActionPurpose purpose, string secret, CancellationToken ct)
        {
            if (Fail) throw new InvalidOperationException("Simulated provider outage.");
            Messages.Add((recipient, purpose, secret));
            return Task.CompletedTask;
        }
    }
}

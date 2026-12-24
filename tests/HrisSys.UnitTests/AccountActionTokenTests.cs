using Identity.Domain.Entities;

namespace HrisSys.UnitTests;

public sealed class AccountActionTokenTests
{
    private readonly Guid user = Guid.NewGuid();
    private readonly Guid stamp = Guid.NewGuid();
    private readonly DateTime now = DateTime.UtcNow;
    private const AccountActionPurpose Purpose = AccountActionPurpose.ResetPassword;

    private AccountActionToken Token() =>
        new(user, stamp, Purpose, new string('A', 64), now, TimeSpan.FromMinutes(15));

    [Fact]
    public void OnlyCorrectUserPurposeAndStampCanConsumeTheLinkOnce()
    {
        var token = Token();
        Assert.False(token.TryConsume(Guid.NewGuid(), stamp, Purpose, now));
        Assert.False(token.TryConsume(user, Guid.NewGuid(), Purpose, now));
        Assert.False(token.TryConsume(user, stamp, AccountActionPurpose.AcceptInvitation, now));
        Assert.False(token.TryConsume(user, stamp, AccountActionPurpose.VerifyEmail, now));
        Assert.True(token.TryConsume(user, stamp, Purpose, now));
        Assert.False(token.TryConsume(user, stamp, Purpose, now));
        Assert.Equal(now, token.ConsumedAtUtc);
    }

    [Fact]
    public void RejectsRevocationAndBothTimeBoundaries()
    {
        var token = Token();
        Assert.False(token.TryConsume(user, stamp, Purpose, now.AddTicks(-1)));
        Assert.False(token.TryConsume(user, stamp, Purpose, token.ExpiresAtUtc));
        token.Revoke(now);
        token.Revoke(now.AddMinutes(1));
        Assert.Equal(now, token.RevokedAtUtc);
        Assert.False(token.TryConsume(user, stamp, Purpose, now.AddMinutes(2)));
        Assert.Null(token.ConsumedAtUtc);
    }
}

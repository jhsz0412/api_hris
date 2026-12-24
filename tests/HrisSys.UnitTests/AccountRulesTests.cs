using Identity.Domain.Entities;

namespace HrisSys.UnitTests;

public sealed class AccountRulesTests
{
    [Fact]
    public void LockoutExpiresButPermanentDeactivationDoesNot()
    {
        var user = new User { Username = " Alice " };
        user.ChangePassword(Guid.NewGuid().ToString());
        user.Configure(null, "Alice@example.com", true);
        Assert.Equal("ALICE", user.NormalizedUsername);
        Assert.Equal("ALICE@EXAMPLE.COM", user.NormalizedEmail);
        var now = DateTime.UtcNow;
        for (int i = 0; i < 5; i++) user.LoginFailed(now);
        Assert.False(user.CanLogin(now));
        Assert.True(user.CanLogin(now.AddMinutes(15)));
        user.SetActive(false, "Retired");
        Assert.False(user.CanLogin(now.AddYears(1)));
        Assert.Equal("Retired", user.DeactivationReason);
    }
}

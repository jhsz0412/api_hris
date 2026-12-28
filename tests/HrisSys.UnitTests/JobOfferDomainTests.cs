using Recruitment.Domain;

namespace HrisSys.UnitTests;

public sealed class JobOfferDomainTests
{
    [Fact]
    public void OfferCannotIssueBeforeItsRequiredApprovalAndCanBeAcceptedAtTheInclusiveDeadline()
    {
        var (offer, now, today, actor) = CreateOffer();
        var requestId = Guid.NewGuid();
        offer.SubmitForApproval(Guid.NewGuid(), true, actor, Guid.NewGuid(), now);

        Assert.Throws<InvalidOperationException>(() => offer.Issue(today, now, actor));
        offer.AttachApproval(requestId, 2);
        offer.CompleteApproval(requestId, approved: true, cancelled: false);
        offer.Issue(today, now, actor);
        offer.Respond(accept: true, declineReasonId: null, today.AddDays(10), now.AddHours(1));

        Assert.Equal(JobOfferStatus.Accepted, offer.Status);
        Assert.Throws<InvalidOperationException>(() => offer.Respond(true, null, today, now.AddHours(2)));
    }

    [Fact]
    public void RejectedApprovalReturnsOfferToDraftAndCancellationClosesIt()
    {
        var (offer, now, _, actor) = CreateOffer();
        var requestId = Guid.NewGuid();
        offer.SubmitForApproval(Guid.NewGuid(), true, actor, Guid.NewGuid(), now);
        offer.AttachApproval(requestId, 1);
        offer.CompleteApproval(requestId, approved: false, cancelled: false);

        Assert.Equal(JobOfferStatus.Draft, offer.Status);

        offer.SubmitForApproval(Guid.NewGuid(), true, actor, Guid.NewGuid(), now.AddMinutes(1));
        var cancelledRequest = Guid.NewGuid();
        offer.AttachApproval(cancelledRequest, 1);
        offer.CompleteApproval(cancelledRequest, approved: false, cancelled: true);

        Assert.Equal(JobOfferStatus.Withdrawn, offer.Status);
    }

    [Fact]
    public void ExpiryIsInclusiveUntilTheBusinessValidityDateAndClosesApplicationStage()
    {
        var (offer, now, today, actor) = CreateOffer();
        offer.SubmitForApproval(Guid.NewGuid(), false, actor, null, now);
        offer.Issue(today, now, actor);

        Assert.Throws<InvalidOperationException>(() => offer.Expire(today, now.AddDays(1)));
        offer.Expire(today.AddDays(11), now.AddDays(11));

        Assert.Equal(JobOfferStatus.Expired, offer.Status);
    }

    [Fact]
    public void OfferAccessRenewalRotatesExpiredCodesButNeverReopensRevokedAccess()
    {
        var now = DateTime.UtcNow;
        var grant = new CareerAccessGrant(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "REC-REFERENCE", "candidate@example.test", new string('A', 64), now.AddDays(-40), now.AddDays(-10));
        var renewedHash = new string('B', 64);
        grant.RenewForOffer(renewedHash, now.AddDays(20), now);

        Assert.True(grant.IsValid(now));
        Assert.Equal(renewedHash, grant.TokenHash);
        grant.ExtendForPreEmployment(now.AddDays(40), now);
        Assert.Equal(now.AddDays(40), grant.ExpiresAtUtc);

        grant.Revoke(now);
        Assert.Throws<UnauthorizedAccessException>(() =>
            grant.RenewForOffer(new string('C', 64), now.AddDays(30), now));
        Assert.Throws<UnauthorizedAccessException>(() => grant.ExtendForPreEmployment(now.AddDays(60), now));
    }

    private static (JobOffer Offer, DateTime Now, DateOnly Today, Guid Actor) CreateOffer()
    {
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var actor = Guid.NewGuid();
        var offer = new JobOffer(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), actor, now);
        offer.Configure(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, today.AddDays(1), 75000,
            "USD", "Health coverage", "Standard employment terms.", today.AddDays(10), today, now, actor);
        return (offer, now, today, actor);
    }
}

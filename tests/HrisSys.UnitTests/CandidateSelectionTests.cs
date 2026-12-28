using Recruitment.Domain;

namespace HrisSys.UnitTests;

public sealed class CandidateSelectionTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ApprovalRequiredPrimarySelectionMustCompleteItsApprovalCycle()
    {
        var selection = Create(CandidateSelectionRole.Primary);
        var requestId = Guid.NewGuid();
        selection.Submit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, Now);
        Assert.Equal(CandidateSelectionStatus.PendingApproval, selection.Status);
        Assert.Throws<InvalidOperationException>(() => selection.Configure(CandidateSelectionRole.Primary,
            CandidateSelectionRecommendation.Recommend, CandidateSelectionRecommendation.Recommend, "Changed",
            null, null, null, Guid.NewGuid(), Now));

        selection.AttachApproval(requestId, 2);
        selection.CompleteApproval(requestId, true, false, Now.AddHours(1));

        Assert.Equal(CandidateSelectionStatus.Approved, selection.Status);
        Assert.Equal(requestId, selection.ApprovalRequestId);
        Assert.Equal(Now.AddHours(1), selection.CompletedAtUtc);
    }

    [Fact]
    public void AlternateCandidateDoesNotStartApprovalOrReserveHeadcount()
    {
        var selection = Create(CandidateSelectionRole.Alternate);

        Assert.Equal(CandidateSelectionStatus.Alternate, selection.Status);
        Assert.Throws<InvalidOperationException>(() => selection.Submit(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), true, Now));
    }

    [Fact]
    public void CompensationRequiresMatchingCurrencyAndPrecision()
    {
        var company = Guid.NewGuid();
        var selection = new CandidateSelection(company, Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Throws<ArgumentException>(() => selection.Configure(CandidateSelectionRole.Primary,
            CandidateSelectionRecommendation.Recommend, CandidateSelectionRecommendation.Recommend, "Justified",
            null, 50000, null, Guid.NewGuid(), Now));
        Assert.Throws<ArgumentException>(() => selection.Configure(CandidateSelectionRole.Primary,
            CandidateSelectionRecommendation.Recommend, CandidateSelectionRecommendation.Recommend, "Justified",
            null, 50000.001m, "USD", Guid.NewGuid(), Now));
    }

    [Fact]
    public void UnapprovedPrimaryCanFinalizeOnlyThroughExplicitNoApprovalPath()
    {
        var selection = Create(CandidateSelectionRole.Primary);
        selection.Submit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false, Now);

        Assert.Equal(CandidateSelectionStatus.Approved, selection.Status);
        Assert.Null(selection.ApprovalRequestId);
        Assert.Equal(Now, selection.CompletedAtUtc);
    }

    private static CandidateSelection Create(CandidateSelectionRole role)
    {
        var selection = new CandidateSelection(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now);
        selection.Configure(role, CandidateSelectionRecommendation.Recommend,
            CandidateSelectionRecommendation.Recommend, "Job-related evidence supports the recommendation.",
            new DateOnly(2027, 1, 15), null, null, Guid.NewGuid(), Now);
        return selection;
    }
}

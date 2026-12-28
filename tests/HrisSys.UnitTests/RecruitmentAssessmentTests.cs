using Recruitment.Domain;

namespace HrisSys.UnitTests;

public sealed class RecruitmentAssessmentTests
{
    [Fact]
    public void AssessmentOutcomeUsesTheConfiguredPassingScoreAndLocksTheResult()
    {
        var now = DateTime.UtcNow;
        var item = new CandidateAssessment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Complete the practical task", DateOnly.FromDateTime(now), DateOnly.FromDateTime(now.AddDays(2)),
            100, 75, Guid.NewGuid(), now);

        item.RecordResult(Guid.NewGuid(), Guid.NewGuid(), 75, "Meets the required bar.", now.AddHours(1));

        Assert.Equal(CandidateAssessmentStatus.Passed, item.Status);
        Assert.Equal(75, item.Score);
        Assert.Throws<InvalidOperationException>(() => item.RecordResult(Guid.NewGuid(), Guid.NewGuid(), 100, null, now.AddHours(2)));
    }

    [Fact]
    public void AssessmentRejectsInconsistentScoreThresholds()
    {
        Assert.Throws<ArgumentException>(() => new CandidateAssessment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
            null, null, null, 50, 60, Guid.NewGuid(), DateTime.UtcNow));
    }

    [Fact]
    public void VerificationRequiresRecordedConsentBeforeStartingAndCannotReopen()
    {
        var now = DateTime.UtcNow;
        var item = new CandidateVerification(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), now);
        Assert.Throws<InvalidOperationException>(() => item.Update(CandidateVerificationStatus.InProgress,
            false, null, null, now, Guid.NewGuid()));

        var actor = Guid.NewGuid();
        item.Update(CandidateVerificationStatus.Pending, true, "Consent form 42", null, now, actor);
        item.Update(CandidateVerificationStatus.InProgress, true, null, null, now.AddHours(1), actor);
        item.Update(CandidateVerificationStatus.Verified, true, null, "Employment dates confirmed.", now.AddDays(1), actor);

        Assert.Equal(CandidateVerificationStatus.Verified, item.Status);
        Assert.Equal(now, item.ConsentObtainedAtUtc);
        Assert.Equal(now.AddHours(1), item.StartedAtUtc);
        Assert.Equal(now.AddDays(1), item.CompletedAtUtc);
        Assert.Throws<InvalidOperationException>(() => item.Update(CandidateVerificationStatus.InProgress,
            true, null, null, now.AddDays(2), actor));
    }
}

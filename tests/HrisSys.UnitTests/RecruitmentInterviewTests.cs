using Recruitment.Domain;

namespace HrisSys.UnitTests;

public sealed class RecruitmentInterviewTests
{
    [Fact]
    public void InterviewKeepsTheScorecardSnapshotAfterTemplateChanges()
    {
        var company = Guid.NewGuid();
        var type = Guid.NewGuid();
        var template = new InterviewScorecardTemplate(company, type);
        var competency = new InterviewCompetency(Guid.NewGuid(), "Communication", null);
        template.Configure("Panel", type, [competency], true);
        var snapshot = template.Snapshot();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var interview = new Interview(company, Guid.NewGuid(), 1, type, start, start.AddMinutes(45),
            "UTC", "Room 1", null, null, snapshot, Guid.NewGuid(), DateTime.UtcNow);

        template.Configure("Panel revised", type, [competency with { Name = "Listening" }], true);

        Assert.Equal("Panel", interview.Scorecard()?.Name);
        Assert.Equal("Communication", Assert.Single(interview.Scorecard()!.Competencies).Name);
    }

    [Fact]
    public void SubmittedEvaluationCannotBeEdited()
    {
        var competency = new InterviewCompetency(Guid.NewGuid(), "Communication", null);
        var scorecard = new InterviewScorecardSnapshot(Guid.NewGuid(), "Panel", [competency]);
        var evaluation = new InterviewEvaluation(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), scorecard, DateTime.UtcNow);
        evaluation.Save([new(competency.Id, 4, "Clear examples")], "Strong evidence",
            EvaluationRecommendation.Yes, true, DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(() => evaluation.Save([], null, null, false, DateTime.UtcNow));
    }

    [Fact]
    public void InterviewRejectsUnsecuredMeetingLinksAndInvalidDuration()
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var company = Guid.NewGuid();
        var type = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new Interview(company, Guid.NewGuid(), 1, type, start, start.AddMinutes(45),
            "UTC", null, "http://meet.example.test", null, null, Guid.NewGuid(), DateTime.UtcNow));
        Assert.Throws<ArgumentException>(() => new Interview(company, Guid.NewGuid(), 1, type, start, start.AddHours(9),
            "UTC", "Room 1", null, null, null, Guid.NewGuid(), DateTime.UtcNow));
    }
}

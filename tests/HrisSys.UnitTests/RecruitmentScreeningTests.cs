using Recruitment.Domain;

namespace HrisSys.UnitTests;

public sealed class RecruitmentScreeningTests
{
    [Fact]
    public void WithAnswersRequiresAndNormalizesRequiredResponses()
    {
        var question = new ScreeningQuestion(Guid.NewGuid(), "Relevant experience", true);
        var template = new ScreeningSnapshot([question], ["Required skills"], []);

        var reviewed = template.WithAnswers([new(question.Id, "  Five years  ")], true);

        Assert.Equal("Five years", reviewed.Answers.Single().Answer);
        Assert.Equal(template.Questions, reviewed.Questions);
    }

    [Fact]
    public void WithAnswersRejectsMissingRequiredResponses()
    {
        var question = new ScreeningQuestion(Guid.NewGuid(), "Relevant experience", true);
        var template = new ScreeningSnapshot([question], [], []);

        Assert.Throws<ArgumentException>(() => template.WithAnswers([], true));
    }

    [Fact]
    public void WithAnswersRejectsDuplicateAndUnknownQuestionIds()
    {
        var question = new ScreeningQuestion(Guid.NewGuid(), "Relevant experience", false);
        var template = new ScreeningSnapshot([question], [], []);

        Assert.Throws<ArgumentException>(() => template.WithAnswers([
            new(question.Id, "First"), new(question.Id, "Second")
        ], false));
        Assert.Throws<ArgumentException>(() => template.WithAnswers([
            new(Guid.NewGuid(), "Unknown")
        ], false));
    }
}

using System.Text.Json;

namespace Recruitment.Domain;

public record ScreeningQuestion(Guid Id, string Prompt, bool Required);
public record ScreeningAnswer(Guid QuestionId, string? Answer);
public record ScreeningSnapshot(ScreeningQuestion[] Questions, string[] Criteria, ScreeningAnswer[] Answers)
{
    public ScreeningSnapshot WithAnswers(ScreeningAnswer[] answers, bool requireAnswers)
    {
        if (answers.Length > Questions.Length || answers.Any(answer => answer is null || Questions.All(q => q.Id != answer.QuestionId)) ||
            answers.Select(x => x.QuestionId).Distinct().Count() != answers.Length)
            throw new ArgumentException("The screening questionnaire changed. Reload it before answering.");
        var cleaned = Questions.Select(question =>
        {
            var answer = answers.FirstOrDefault(x => x.QuestionId == question.Id);
            return new ScreeningAnswer(question.Id, Vacancy.Text(answer?.Answer, 2000, "Answer"));
        }).ToArray();
        if (requireAnswers && Questions.Any(question => question.Required &&
                !cleaned.Any(answer => answer.QuestionId == question.Id && answer.Answer is not null)))
            throw new ArgumentException("Answer every required screening question.");
        return this with { Answers = cleaned };
    }
}

public sealed class VacancyScreening(Guid companyId, Guid vacancyId)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public Guid CompanyId { get; private set; } = companyId;
    public Guid VacancyId { get; private set; } = vacancyId;
    public string QuestionsJson { get; private set; } = "[]";
    public string CriteriaJson { get; private set; } = "[]";
    public int StageTargetDays { get; private set; } = 7;
    public bool AllowReapplication { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public ScreeningQuestion[] Questions() => JsonSerializer.Deserialize<ScreeningQuestion[]>(QuestionsJson, Json)!;
    public string[] Criteria() => JsonSerializer.Deserialize<string[]>(CriteriaJson, Json)!;

    public void Configure(ScreeningQuestion[] questions, string[] criteria, int targetDays, bool reapply)
    {
        if (questions.Length > 20 || criteria.Length > 20 || targetDays is < 1 or > 365 || questions.Any(x => x is null || x.Id == Guid.Empty) ||
            questions.Select(x => x.Id).Distinct().Count() != questions.Length)
            throw new ArgumentException("Supply up to 20 questions and criteria, with unique questions and a target of 1 to 365 days.");
        QuestionsJson = JsonSerializer.Serialize(questions.Select(x => x with { Prompt = Vacancy.Text(x.Prompt, 400, "Question", true)! }), Json);
        CriteriaJson = JsonSerializer.Serialize(criteria.Select(x => Vacancy.Text(x, 400, "Criterion", true)!).Distinct(StringComparer.OrdinalIgnoreCase), Json);
        StageTargetDays = targetDays;
        AllowReapplication = reapply;
    }

    public ScreeningSnapshot Snapshot(ScreeningAnswer[] answers, bool requireAnswers)
    {
        return new ScreeningSnapshot(Questions(), Criteria(), []).WithAnswers(answers, requireAnswers);
    }
}

public sealed record ApplicationActivity(Guid Id, Guid CompanyId, Guid ApplicationId, string Action, Guid? FromStageId,
    Guid? ToStageId, ApplicationOutcome? Outcome, Guid? ReasonId, Guid? RecruiterId, string? Note,
    Guid UserId, DateTime OccurredAtUtc);

using System.Text.Json;

namespace Recruitment.Domain;

public record ApplicationStage(Guid StageId, string Code, string Name, int Position);

public sealed class JobApplication
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private JobApplication() { }

    public JobApplication(Candidate candidate, Vacancy vacancy, RecruitmentPipeline pipeline, ApplicationStage[] stages,
        Guid key, DateOnly today, DateTime now, JobPosting? posting = null)
    {
        if (candidate.CompanyId != vacancy.CompanyId || pipeline.CompanyId != vacancy.CompanyId || pipeline.Id != vacancy.PipelineId ||
            candidate.Disposition != CandidateDisposition.Active || !candidate.RecruitmentConsent || !vacancy.AcceptingApplications(today) || !pipeline.IsActive)
            throw new InvalidOperationException("This candidate or vacancy is unavailable for applications.");
        if (key == Guid.Empty || stages.Length == 0) throw new ArgumentException("The application needs a submission key and configured stages.");
        if (posting is not null && (posting.CompanyId != vacancy.CompanyId || posting.VacancyId != vacancy.Id || posting.Status != PostingStatus.Published))
            throw new InvalidOperationException("The selected posting is unavailable for applications.");
        CompanyId = vacancy.CompanyId;
        CandidateId = OriginalCandidateId = candidate.Id;
        VacancyId = vacancy.Id;
        PostingId = posting?.Id;
        PipelineId = pipeline.Id;
        PipelineRevision = pipeline.Revision;
        PipelineSnapshotJson = JsonSerializer.Serialize(stages, Json);
        CurrentStageId = stages[0].StageId;
        SubmissionKey = key;
        SubmittedAtUtc = now;
        Number = $"APP-{now:yyyyMMdd}-{Id.ToString("N")[..12].ToUpperInvariant()}";
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid OriginalCandidateId { get; private set; }
    public Guid VacancyId { get; private set; }
    public Guid? PostingId { get; private set; }
    public Guid PipelineId { get; private set; }
    public int PipelineRevision { get; private set; }
    public Guid CurrentStageId { get; private set; }
    public string PipelineSnapshotJson { get; private set; } = "[]";
    public bool IsActive { get; private set; } = true;
    public Guid SubmissionKey { get; private set; }
    public string Number { get; private set; } = "";
    public DateTime SubmittedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public ApplicationStage[] PipelineSnapshot() => JsonSerializer.Deserialize<ApplicationStage[]>(PipelineSnapshotJson, Json)!;

    public void Relink(Candidate target)
    {
        if (target.CompanyId != CompanyId || target.Disposition != CandidateDisposition.Active)
            throw new InvalidOperationException("Choose an active candidate in the same company.");
        CandidateId = target.Id;
    }
}

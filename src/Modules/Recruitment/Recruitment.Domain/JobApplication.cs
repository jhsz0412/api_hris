using System.Text.Json;

namespace Recruitment.Domain;

public record ApplicationStage(Guid StageId, string Code, string Name, int Position, int? TargetDays = null);
public enum ApplicationOutcome { Rejected = 1, Withdrawn, OfferDeclined, OfferExpired, Hired }

public sealed class JobApplication
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private JobApplication() { }

    public JobApplication(Candidate candidate, Vacancy vacancy, RecruitmentPipeline pipeline, ApplicationStage[] stages,
        Guid key, DateOnly today, DateTime now, JobPosting? posting = null, ScreeningSnapshot? screeningTemplate = null)
    {
        if (candidate.CompanyId != vacancy.CompanyId || pipeline.CompanyId != vacancy.CompanyId || pipeline.Id != vacancy.PipelineId ||
            candidate.Disposition != CandidateDisposition.Active || !candidate.RecruitmentConsent || !vacancy.AcceptingApplications(today) || !pipeline.IsActive)
            throw new InvalidOperationException("This candidate or vacancy is unavailable for applications.");
        if (key == Guid.Empty || stages.Length == 0) throw new ArgumentException("The application needs a submission key and configured stages.");
        if (RequiresWorkflow(stages[0].Code)) throw new InvalidOperationException("The first stage must allow new applications.");
        if (posting is not null && (posting.CompanyId != vacancy.CompanyId || posting.VacancyId != vacancy.Id || posting.Status != PostingStatus.Published))
            throw new InvalidOperationException("The selected posting is unavailable for applications.");
        CompanyId = vacancy.CompanyId;
        CandidateId = OriginalCandidateId = candidate.Id;
        VacancyId = vacancy.Id;
        PostingId = posting?.Id;
        PipelineId = pipeline.Id;
        PipelineRevision = pipeline.Revision;
        SelectionApprovalRequired = pipeline.RequiresFinalSelectionApproval;
        OfferApprovalRequired = pipeline.RequiresOfferApproval;
        PipelineSnapshotJson = JsonSerializer.Serialize(stages, Json);
        if (screeningTemplate is not null)
            ScreeningTemplateJson = JsonSerializer.Serialize(screeningTemplate, Json);
        CurrentStageId = stages[0].StageId;
        StageEnteredAtUtc = now;
        RecruiterEmployeeId = vacancy.RecruiterId;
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
    public bool SelectionApprovalRequired { get; private set; }
    public bool OfferApprovalRequired { get; private set; }
    public Guid CurrentStageId { get; private set; }
    public Guid? RecruiterEmployeeId { get; private set; }
    public DateTime? StageEnteredAtUtc { get; private set; }
    public DateTime? OutcomeAtUtc { get; private set; }
    public ApplicationOutcome? Outcome { get; private set; }
    public Guid? OutcomeReasonId { get; private set; }
    public string? ScreeningJson { get; private set; }
    public string? ScreeningTemplateJson { get; private set; }
    public string? ScreeningRecommendation { get; private set; }
    public DateTime? ScreeningReviewedAtUtc { get; private set; }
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
    public ApplicationStage CurrentStage() => PipelineSnapshot().Single(x => x.StageId == CurrentStageId);

    public ApplicationStage? NextStage()
    {
        var stages = PipelineSnapshot();
        var index = Array.FindIndex(stages, x => x.StageId == CurrentStageId);
        return index >= 0 && index + 1 < stages.Length ? stages[index + 1] : null;
    }

    public bool CanAdvance() => IsActive && !RequiresWorkflow(CurrentStage().Code) && NextStage() is { } next && !RequiresWorkflow(next.Code) &&
        (CurrentStage().Code != "SCREENING" || ScreeningReviewedAtUtc.HasValue);

    public void Advance(Guid destination, DateTime now)
    {
        if (!CanAdvance() || NextStage()?.StageId != destination)
            throw new InvalidOperationException("This application can only move to its next configured stage after any required screening. Selection, offers and hiring use their own workflows.");
        CurrentStageId = destination;
        StageEnteredAtUtc = now;
    }

    public bool CanSelect() => IsActive && NextStage() is { Code: "SELECTED" };

    public void Select(DateTime now)
    {
        var selected = NextStage();
        if (!CanSelect() || selected is null)
            throw new InvalidOperationException("Final selection requires an active application immediately before its configured Selected stage.");
        CurrentStageId = selected.StageId;
        StageEnteredAtUtc = now;
    }

    public void BeginOffer(DateTime now)
    {
        if (!IsActive || CurrentStage().Code != "SELECTED" || NextStage() is not { Code: "JOB_OFFER" } next)
            throw new InvalidOperationException("An offer requires a selected application with its configured Job Offer stage next.");
        CurrentStageId = next.StageId;
        StageEnteredAtUtc = now;
    }

    public void AcceptOffer(DateTime now)
    {
        if (!IsActive || CurrentStage().Code != "JOB_OFFER" || NextStage() is not { Code: "PRE_EMPLOYMENT" } next)
            throw new InvalidOperationException("Accepting an offer requires its configured Pre-employment stage next.");
        CurrentStageId = next.StageId;
        StageEnteredAtUtc = now;
    }

    public void DeclineOffer(Guid reason, DateTime now)
    {
        if (!IsActive || CurrentStage().Code != "JOB_OFFER" || reason == Guid.Empty)
            throw new InvalidOperationException("Only an active job offer can be declined with a configured reason.");
        Outcome = ApplicationOutcome.OfferDeclined;
        OutcomeReasonId = reason;
        OutcomeAtUtc = now;
        IsActive = false;
    }

    public void ExpireOffer(DateTime now)
    {
        if (!IsActive || CurrentStage().Code != "JOB_OFFER")
            throw new InvalidOperationException("Only an active job offer can expire.");
        Outcome = ApplicationOutcome.OfferExpired;
        OutcomeAtUtc = now;
        IsActive = false;
    }

    public void CompleteHiring(DateTime now)
    {
        var current = CurrentStage();
        var hired = PipelineSnapshot().SingleOrDefault(stage => stage.Code == "HIRED");
        if (!IsActive || current.Code != "PRE_EMPLOYMENT" || hired is null || hired.Position <= current.Position)
            throw new InvalidOperationException("Hiring can only complete from Pre-employment into the configured Hired stage.");
        CurrentStageId = hired.StageId;
        StageEnteredAtUtc = now;
        Outcome = ApplicationOutcome.Hired;
        OutcomeAtUtc = now;
        IsActive = false;
    }

    public void End(ApplicationOutcome result, Guid reason, DateTime now)
    {
        if (!IsActive || reason == Guid.Empty || result is not (ApplicationOutcome.Rejected or ApplicationOutcome.Withdrawn) || RequiresWorkflow(CurrentStage().Code))
            throw new InvalidOperationException("This application cannot be closed through screening.");
        Outcome = result;
        OutcomeReasonId = reason;
        IsActive = false;
        OutcomeAtUtc = now;
    }

    public void Assign(Guid? recruiter)
    {
        if (!IsActive || recruiter == Guid.Empty) throw new InvalidOperationException("Only an active application can be assigned.");
        RecruiterEmployeeId = recruiter;
    }

    public void CaptureScreening(ScreeningSnapshot snapshot) => ScreeningJson = JsonSerializer.Serialize(snapshot, Json);

    public ScreeningSnapshot Screening() => ScreeningJson is not null
        ? JsonSerializer.Deserialize<ScreeningSnapshot>(ScreeningJson, Json)!
        : ScreeningTemplate() ?? new([], [], []);
    public ScreeningSnapshot? ScreeningTemplate() => ScreeningTemplateJson is null
        ? null
        : JsonSerializer.Deserialize<ScreeningSnapshot>(ScreeningTemplateJson, Json);

    public void ReviewScreening(string recommendation, ScreeningSnapshot snapshot, DateTime now)
    {
        if (!IsActive || CurrentStage().Code != "SCREENING")
            throw new InvalidOperationException("Screening can only be recorded while the application is in the Screening stage.");
        if (recommendation is not ("Qualified" or "NeedsReview" or "DoesNotMeet")) throw new ArgumentException("Choose a screening recommendation.");
        CaptureScreening(snapshot);
        ScreeningRecommendation = recommendation;
        ScreeningReviewedAtUtc = now;
    }

    private static bool RequiresWorkflow(string code) => code is "SELECTED" or "JOB_OFFER" or "PRE_EMPLOYMENT" or "HIRED";

    public void Relink(Candidate target)
    {
        if (target.CompanyId != CompanyId || target.Disposition != CandidateDisposition.Active)
            throw new InvalidOperationException("Choose an active candidate in the same company.");
        CandidateId = target.Id;
    }

    public void RedactCandidateData()
    {
        if (ScreeningJson is null) return;
        var snapshot = JsonSerializer.Deserialize<ScreeningSnapshot>(ScreeningJson, Json);
        if (snapshot is not null)
            ScreeningJson = JsonSerializer.Serialize(snapshot with
            {
                Answers = snapshot.Answers.Select(answer => answer with { Answer = null }).ToArray()
            }, Json);
    }
}

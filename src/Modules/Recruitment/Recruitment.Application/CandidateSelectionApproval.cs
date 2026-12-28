using Approvals.Application;
using Approvals.Domain;
using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class CandidateSelectionApprovalAttempt
{
    internal ApprovalSourceCycle? Cycle { get; set; }
}

public sealed class CandidateSelectionApprovalRegistration : IApprovalConsumerRegistration
{
    public const string Code = "FINAL_CANDIDATE_SELECTION";
    public string ApplicationTypeCode => Code;
}

public sealed class CandidateSelectionApprovalSource(IRecruitmentSelectionRepository repository,
    IRecruitmentAccess access, CandidateSelectionApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public string ApplicationTypeCode => CandidateSelectionApprovalRegistration.Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var row = await repository.LoadAsync(companyId, sourceRecordId, false, ct);
        if (row?.Selection.SubmissionKey is not Guid key || row.Selection.ApplicantEmployeeId is not Guid applicant)
            return null;
        if (attempt.Cycle is { } saved && saved.CompanyId == companyId && saved.SourceRecordId == sourceRecordId &&
            saved.SubmissionKey == key)
            return new(companyId, sourceRecordId, applicant,
                row.Selection.Status == CandidateSelectionStatus.PendingApproval && !row.Selection.ApprovalRequestId.HasValue,
                row.Selection.SubmittedByUserId, applicant);
        var actor = ReadActor(row);
        if (actor is null) return null;
        return new(companyId, sourceRecordId, applicant,
            row.Selection.Status == CandidateSelectionStatus.PendingApproval && !row.Selection.ApprovalRequestId.HasValue,
            actor.UserId, actor.EmployeeId);
    }

    private RecruitmentActor? ReadActor(CandidateSelectionRow row)
    {
        foreach (var permission in new[] { RecruitmentPermissions.SelectionsRead, RecruitmentPermissions.SelectionsManage })
        {
            try
            {
                var actor = access.RequireCompany(permission, false);
                if (actor.CompanyId != row.Selection.CompanyId ||
                    !access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CandidatesRead)) continue;
                if (access.HasCompanyWidePermission(actor.CompanyId, permission) ||
                    actor.EmployeeId is Guid employee &&
                    (row.Applicant.Application.RecruiterEmployeeId == employee || row.Applicant.Vacancy.HiringManagerId == employee))
                    return actor;
            }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }
}

public sealed class CandidateSelectionApprovalProcessor(IRecruitmentSelectionRepository repository,
    IApprovalConsumerService approvals, CandidateSelectionApprovalAttempt attempt, TimeProvider clock)
{
    public async Task ProcessAsync(Guid companyId, Guid selectionId, CancellationToken ct)
    {
        var row = await repository.LoadAsync(companyId, selectionId, false, ct);
        if (row is not { Selection.Status: CandidateSelectionStatus.PendingApproval, Selection.NextAttemptUtc: not null } ||
            row.Selection.SubmissionKey is not Guid key || row.Selection.ApplicantEmployeeId is not Guid applicant)
            return;
        var cycle = new ApprovalSourceCycle(companyId, CandidateSelectionApprovalRegistration.Code, selectionId, applicant, key);
        attempt.Cycle = cycle;
        try
        {
            var status = await approvals.GetStatusAsync(cycle, ct);
            var receipt = status?.Request ?? (await approvals.SubmitAsync(new(companyId,
                CandidateSelectionApprovalRegistration.Code, selectionId, applicant, key), ct)).Request;
            await repository.WriteAsync(async () =>
            {
                var active = await repository.LoadAsync(companyId, selectionId, true, ct);
                if (active is not { Selection.Status: CandidateSelectionStatus.PendingApproval } ||
                    active.Selection.SubmissionKey != key) return false;
                active.Selection.AttachApproval(receipt.RequestId, receipt.WorkflowVersion);
                repository.Add(History(active.Selection, "Approval started", null, active.Selection.SubmittedByUserId,
                    receipt.RequestId, clock.GetUtcNow().UtcDateTime));
                return true;
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await repository.WriteAsync(async () =>
            {
                var active = await repository.LoadAsync(companyId, selectionId, true, ct);
                if (active is not { Selection.Status: CandidateSelectionStatus.PendingApproval } ||
                    active.Selection.SubmissionKey != key || active.Selection.ApprovalRequestId.HasValue) return false;
                active.Selection.ApprovalUnavailable(error.Message, active.Selection.SubmittedByUserId ?? Guid.Empty,
                    clock.GetUtcNow().UtcDateTime);
                var note = error.Message[..Math.Min(500, error.Message.Length)];
                repository.Add(History(active.Selection, "Approval unavailable", note,
                    active.Selection.SubmittedByUserId, null, clock.GetUtcNow().UtcDateTime));
                return true;
            }, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await repository.WriteAsync(async () =>
            {
                var active = await repository.LoadAsync(companyId, selectionId, true, ct);
                if (active is not { Selection.Status: CandidateSelectionStatus.PendingApproval } ||
                    active.Selection.SubmissionKey != key || active.Selection.ApprovalRequestId.HasValue) return false;
                active.Selection.ScheduleRetry(clock.GetUtcNow().UtcDateTime);
                return true;
            }, ct);
            throw;
        }
        finally { attempt.Cycle = null; }
    }

    internal static ApprovalSourceCycle Cycle(CandidateSelection selection) =>
        new(selection.CompanyId, CandidateSelectionApprovalRegistration.Code, selection.Id,
            selection.ApplicantEmployeeId ?? throw new InvalidOperationException("The selection has no approval applicant."),
            selection.SubmissionKey ?? throw new InvalidOperationException("The selection has no approval cycle."));

    internal static CandidateSelectionHistory History(CandidateSelection selection, string action, string? note,
        Guid? actor, Guid? approvalRequestId, DateTime now) =>
        new(Guid.NewGuid(), selection.CompanyId, selection.Id, selection.ApplicationId, action, selection.Role,
            selection.Status, selection.RecruiterRecommendation, selection.HiringManagerRecommendation,
            selection.Justification, selection.ProposedStartDate, selection.ProposedCompensation, selection.Currency,
            note, actor, approvalRequestId, now);
}

public sealed class CandidateSelectionApprovalOutcomeHandler(IRecruitmentSelectionRepository repository, TimeProvider clock)
    : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => CandidateSelectionApprovalRegistration.Code;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid final selection approval outcome.");
        return repository.WriteAsync(async () =>
        {
            if (await repository.HasReceiptAsync(outcome.CompanyId, outcome.EventId, ct)) return false;
            var row = await repository.LoadAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            var selection = row?.Selection;
            if (row is null || selection is null || selection.ApplicantEmployeeId != outcome.ApplicantEmployeeId ||
                selection.SubmissionKey != outcome.SubmissionKey || selection.ApprovalRequestId != outcome.RequestId)
                throw new InvalidOperationException("The approval outcome does not match the candidate selection.");
            var now = clock.GetUtcNow().UtcDateTime;
            var action = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => "Selection approved",
                ApprovalOutcome.Rejected => "Selection approval rejected",
                ApprovalOutcome.Cancelled => "Selection approval cancelled",
                _ => throw new ArgumentException("Unknown candidate selection approval outcome.")
            };
            string? note = null;
            if (outcome.Outcome == ApprovalOutcome.Approved)
            {
                if (row.Applicant.Application.CanSelect() && row.Applicant.Candidate.Disposition == CandidateDisposition.Active &&
                    row.Applicant.Candidate.RecruitmentConsent &&
                    row.Applicant.Vacancy.Status is VacancyStatus.Open or VacancyStatus.OnHold &&
                    row.Applicant.Vacancy.Remaining > 0)
                {
                    var from = row.Applicant.Application.CurrentStageId;
                    row.Applicant.Vacancy.ReserveHeadcount();
                    row.Applicant.Application.Select(now);
                    selection.CompleteApproval(outcome.RequestId, true, false, outcome.OccurredAtUtc);
                    repository.Add(new ApplicationActivity(Guid.NewGuid(), outcome.CompanyId, selection.ApplicationId,
                        "Final candidate selected", from, row.Applicant.Application.CurrentStageId, null, null,
                        row.Applicant.Application.RecruiterEmployeeId, "Final selection approval completed.",
                        selection.SubmittedByUserId ?? throw new InvalidOperationException("The selection submitter is missing."), now));
                }
                else
                {
                    note = "The application, candidate, vacancy or approved headcount changed before approval was applied.";
                    selection.MarkUnavailable(outcome.RequestId, note, now);
                    action = "Selection unavailable";
                }
            }
            else
                selection.CompleteApproval(outcome.RequestId, false, outcome.Outcome == ApprovalOutcome.Cancelled,
                    outcome.OccurredAtUtc);
            repository.Add(CandidateSelectionApprovalProcessor.History(selection, action, note,
                null, outcome.RequestId, now));
            repository.Add(new CandidateSelectionOutcomeReceipt(outcome.CompanyId, outcome.EventId,
                selection.Id, now));
            return true;
        }, ct);
    }
}


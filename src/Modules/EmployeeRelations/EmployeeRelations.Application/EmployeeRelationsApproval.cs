using Approvals.Application;
using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public sealed class EmployeeRelationsApprovalAttempt
{
    public Guid? CompanyId { get; set; }
    public Guid? NoticeId { get; set; }
    public Guid? DecisionId { get; set; }
    public Guid? SubmissionKey { get; set; }
}

public sealed class NoticeToExplainApprovalSource(
    INoticeToExplainRepository notices,
    IEmployeeRelationsAccess access,
    EmployeeRelationsApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public const string Code = "NOTICE_TO_EXPLAIN";
    public string ApplicationTypeCode => Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var notice = await notices.GetAsync(companyId, sourceRecordId, false, ct);
        if (notice?.SubmissionKey is not Guid key) return null;
        if (attempt.CompanyId == companyId && attempt.NoticeId == sourceRecordId && attempt.SubmissionKey == key &&
            notice.Status == NoticeToExplainStatus.PendingAuthorization)
            return new(companyId, sourceRecordId, notice.RespondentEmployeeId, true, notice.CreatedByUserId, null);
        var actor = access.RequireCompany(EmployeeRelationsNoticePermissions.NoticesManage, false);
        return actor.CompanyId == companyId
            ? new(companyId, sourceRecordId, notice.RespondentEmployeeId, false, actor.UserId, actor.EmployeeId)
            : null;
    }
}

public sealed class NoticeToExplainApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => NoticeToExplainApprovalSource.Code;
}

public sealed class NoticeToExplainSubmissionProcessor(
    INoticeToExplainRepository notices,
    IApprovalConsumerService approvals,
    EmployeeRelationsApprovalAttempt attempt)
{
    public async Task ProcessAsync(Guid companyId, Guid noticeId, CancellationToken ct)
    {
        var notice = await notices.GetAsync(companyId, noticeId, false, ct);
        if (notice?.SubmissionKey is not Guid key || notice.Status != NoticeToExplainStatus.PendingAuthorization) return;
        attempt.CompanyId = companyId;
        attempt.NoticeId = noticeId;
        attempt.SubmissionKey = key;
        try
        {
            var result = await approvals.SubmitAsync(new(companyId, NoticeToExplainApprovalSource.Code,
                noticeId, notice.RespondentEmployeeId, key, key), ct);
            await notices.WriteAsync(companyId, "NTE.Approval", async () =>
            {
                var current = await notices.GetAsync(companyId, noticeId, true, ct);
                if (current?.Status == NoticeToExplainStatus.PendingAuthorization && current.SubmissionKey == key)
                    current.ApprovalRequestId = result.Request.RequestId;
                return true;
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await notices.WriteAsync(companyId, "NTE.Approval", async () =>
            {
                var current = await notices.GetAsync(companyId, noticeId, true, ct);
                if (current?.SubmissionKey == key)
                {
                    current.Status = NoticeToExplainStatus.Draft;
                    current.SubmissionFailure = error.Message[..Math.Min(error.Message.Length, 500)];
                }
                return true;
            }, ct);
            throw;
        }
        finally
        {
            attempt.CompanyId = attempt.NoticeId = attempt.SubmissionKey = null;
        }
    }
}

public sealed class NoticeToExplainApprovalOutcomeHandler(
    INoticeToExplainRepository notices) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => NoticeToExplainApprovalSource.Code;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty)
            throw new ArgumentException("Invalid NTE approval outcome.");
        return notices.WriteAsync(outcome.CompanyId, "NTE.Approval", async () =>
        {
            var notice = await notices.GetAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            if (notice is null || notice.RespondentEmployeeId != outcome.ApplicantEmployeeId ||
                notice.SubmissionKey != outcome.SubmissionKey)
                throw new InvalidOperationException("Approval outcome does not match the Notice to Explain.");
            if (notice.Status is NoticeToExplainStatus.Authorized or NoticeToExplainStatus.Issued or
                NoticeToExplainStatus.Served or NoticeToExplainStatus.Acknowledged or NoticeToExplainStatus.Responded)
            {
                return false;
            }
            notice.ApprovalRequestId = outcome.RequestId;
            notice.Status = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => NoticeToExplainStatus.Authorized,
                ApprovalOutcome.Rejected => NoticeToExplainStatus.Draft,
                ApprovalOutcome.Cancelled => NoticeToExplainStatus.Cancelled,
                _ => throw new ArgumentException("Unknown approval outcome.")
            };
            notice.SubmissionFailure = outcome.Outcome == ApprovalOutcome.Rejected ? "Approval rejected." : null;
            return true;
        }, ct);
    }
}

public sealed class NoticeOfDecisionApprovalSource(
    IInvestigationRepository decisions,
    IEmployeeRelationsAccess access,
    EmployeeRelationsApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public const string Code = "NOTICE_OF_DECISION";
    public string ApplicationTypeCode => Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var decision = await decisions.GetDecisionAsync(companyId, sourceRecordId, false, ct);
        if (decision?.SubmissionKey is not Guid key) return null;
        if (attempt.CompanyId == companyId && attempt.DecisionId == sourceRecordId && attempt.SubmissionKey == key &&
            decision.Status == NoticeOfDecisionStatus.PendingApproval)
            return new(companyId, sourceRecordId, decision.RespondentEmployeeId, true, decision.CreatedByUserId, null);
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.DecisionsManage, false);
        return actor.CompanyId == companyId
            ? new(companyId, sourceRecordId, decision.RespondentEmployeeId, false, actor.UserId, actor.EmployeeId)
            : null;
    }
}

public sealed class NoticeOfDecisionApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => NoticeOfDecisionApprovalSource.Code;
}

public sealed class NoticeOfDecisionSubmissionProcessor(
    IInvestigationRepository decisions,
    IApprovalConsumerService approvals,
    EmployeeRelationsApprovalAttempt attempt)
{
    public async Task ProcessAsync(Guid companyId, Guid decisionId, CancellationToken ct)
    {
        var decision = await decisions.GetDecisionAsync(companyId, decisionId, false, ct);
        if (decision?.SubmissionKey is not Guid key || decision.Status != NoticeOfDecisionStatus.PendingApproval) return;
        attempt.CompanyId = companyId;
        attempt.DecisionId = decisionId;
        attempt.SubmissionKey = key;
        try
        {
            var result = await approvals.SubmitAsync(new(companyId, NoticeOfDecisionApprovalSource.Code,
                decisionId, decision.RespondentEmployeeId, key, key), ct);
            await decisions.WriteAsync(companyId, "NOD.Approval", async () =>
            {
                var current = await decisions.GetDecisionAsync(companyId, decisionId, true, ct);
                if (current?.Status == NoticeOfDecisionStatus.PendingApproval && current.SubmissionKey == key)
                    current.ApprovalRequestId = result.Request.RequestId;
                return true;
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await decisions.WriteAsync(companyId, "NOD.Approval", async () =>
            {
                var current = await decisions.GetDecisionAsync(companyId, decisionId, true, ct);
                if (current?.SubmissionKey == key)
                {
                    current.Status = NoticeOfDecisionStatus.Draft;
                    current.SubmissionFailure = error.Message[..Math.Min(error.Message.Length, 500)];
                }
                return true;
            }, ct);
        }
        finally
        {
            attempt.CompanyId = attempt.DecisionId = attempt.SubmissionKey = null;
        }
    }
}

public sealed class NoticeOfDecisionApprovalOutcomeHandler(
    IInvestigationRepository decisions) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => NoticeOfDecisionApprovalSource.Code;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty)
            throw new ArgumentException("Invalid NOD approval outcome.");
        return decisions.WriteAsync(outcome.CompanyId, "NOD.Approval", async () =>
        {
            var decision = await decisions.GetDecisionAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            if (decision is null || decision.RespondentEmployeeId != outcome.ApplicantEmployeeId ||
                decision.SubmissionKey != outcome.SubmissionKey)
                throw new InvalidOperationException("Approval outcome does not match the Notice of Decision.");
            if (decision.Status is NoticeOfDecisionStatus.Issued or NoticeOfDecisionStatus.Served or
                NoticeOfDecisionStatus.Acknowledged or NoticeOfDecisionStatus.Cancelled)
                return false;
            decision.ApprovalRequestId = outcome.RequestId;
            decision.Status = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => NoticeOfDecisionStatus.Approved,
                ApprovalOutcome.Rejected => NoticeOfDecisionStatus.Draft,
                ApprovalOutcome.Cancelled => NoticeOfDecisionStatus.Cancelled,
                _ => throw new ArgumentException("Unknown approval outcome.")
            };
            decision.SubmissionFailure = outcome.Outcome == ApprovalOutcome.Rejected ? "Approval rejected." : null;
            return true;
        }, ct);
    }
}

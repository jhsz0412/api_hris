using EmployeeRelations.Domain;
using Approvals.Application;

namespace EmployeeRelations.Application;

public sealed class InvestigationService(IEmployeeRelationsAccess access, IInvestigationRepository repository,
    IApprovalConsumerService? approvals = null)
{
    public async Task<InvestigationResponse[]> ListAsync(Guid? caseId, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.InvestigationsRead, false);
        return (await repository.ListAsync(actor.CompanyId, caseId, ct)).Select(Describe).ToArray();
    }

    public async Task<InvestigationResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.InvestigationsRead, false);
        var item = await repository.GetAsync(actor.CompanyId, id, false, ct)
            ?? throw new KeyNotFoundException("Investigation not found.");
        return Describe(item);
    }

    public async Task<InvestigationResponse> SaveAsync(Guid? id, InvestigationInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.InvestigationsManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "Investigations", async () =>
        {
            InvestigationRecord? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Investigation not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
            }
            var item = existing ?? new InvestigationRecord { CompanyId = actor.CompanyId };
            item.CaseId = input.CaseId;
            item.InvestigatorEmployeeId = input.InvestigatorEmployeeId;
            item.Scope = input.Scope;
            item.InterviewNotes = input.InterviewNotes;
            item.Summary = input.Summary;
            item.Recommendation = input.Recommendation;
            item.StartedDate = input.StartedDate;
            item.CompletedDate = input.CompletedDate;
            item.Validate();
            if (existing is null) repository.Add(item);
            return item;
        }, ct);
        return Describe(saved);
    }

    public async Task<InvestigationResponse> AddFindingAsync(Guid id, InvestigationFindingInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.InvestigationsManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "Investigations.Findings", async () =>
        {
            var item = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Investigation not found.");
            if (string.IsNullOrWhiteSpace(input.Allegation) || input.Allegation.Length > 10000)
                throw new ArgumentException("Finding allegation is required.");
            repository.AddFinding(new InvestigationFinding
            {
                CompanyId = actor.CompanyId,
                InvestigationId = item.Id,
                PolicyOffenseId = input.PolicyOffenseId,
                Allegation = input.Allegation.Trim(),
                Status = input.Status,
                Rationale = input.Rationale
            });
            return item;
        }, ct);
        return Describe(saved);
    }

    public async Task<NoticeOfDecisionResponse[]> ListDecisionsAsync(Guid? caseId, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.DecisionsRead, false);
        return (await repository.ListDecisionsAsync(actor.CompanyId, caseId, ct)).Select(DecisionDescribe).ToArray();
    }

    public async Task<NoticeOfDecisionResponse> SaveDecisionAsync(Guid? id, NoticeOfDecisionInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.DecisionsManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "NoticeOfDecision", async () =>
        {
            NoticeOfDecision? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetDecisionAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Notice of Decision not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
                if (existing.Status != NoticeOfDecisionStatus.Draft)
                    throw new InvalidOperationException("Finalized decisions cannot be edited.");
            }
            var decision = existing ?? new NoticeOfDecision { CompanyId = actor.CompanyId };
            decision.DecisionNumber = input.DecisionNumber;
            decision.CaseId = input.CaseId;
            decision.RespondentEmployeeId = input.RespondentEmployeeId;
            decision.InvestigationId = input.InvestigationId;
            decision.DecisionText = input.DecisionText;
            decision.OutcomeRemarks = input.OutcomeRemarks;
            decision.Validate();
            if (await repository.DecisionNumberExistsAsync(actor.CompanyId, decision.NormalizedDecisionNumber, id, ct))
                throw new InvalidOperationException("A Notice of Decision with this number already exists.");
            if (existing is null) repository.AddDecision(decision);
            return decision;
        }, ct);
        return DecisionDescribe(saved);
    }

    public async Task<NoticeOfDecisionResponse> StatusDecisionAsync(Guid id, NoticeOfDecisionStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.DecisionsIssue, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "NoticeOfDecision", async () =>
        {
            var decision = await repository.GetDecisionAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Notice of Decision not found.");
            CheckVersion(decision.RowVersion, input.RowVersion);
            if (input.Status == NoticeOfDecisionStatus.Issued && decision.Status != NoticeOfDecisionStatus.Approved)
                throw new InvalidOperationException("The Notice of Decision must be approved before issuance.");
            if (decision.Status is NoticeOfDecisionStatus.Issued or NoticeOfDecisionStatus.Cancelled)
                throw new InvalidOperationException("Issued or cancelled decisions cannot change status.");
            decision.Status = input.Status;
            decision.IssuanceDate = input.IssuanceDate;
            decision.ServiceDate = input.ServiceDate;
            return decision;
        }, ct);
        return DecisionDescribe(saved);
    }

    public async Task<NoticeOfDecisionResponse> SubmitDecisionForApprovalAsync(Guid id, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsInvestigationPermissions.DecisionsManage, true);
        if (approvals is null) throw new InvalidOperationException("Approval integration is unavailable.");
        var submitted = await repository.WriteAsync(actor.CompanyId, "NOD.Approval", async () =>
        {
            var decision = await repository.GetDecisionAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Notice of Decision not found.");
            CheckVersion(decision.RowVersion, rowVersion);
            if (decision.Status != NoticeOfDecisionStatus.Draft)
                throw new InvalidOperationException("Only draft decisions can be submitted for approval.");
            var key = decision.SubmissionKey ??= Guid.NewGuid();
            decision.Status = NoticeOfDecisionStatus.PendingApproval;
            decision.SubmissionAttemptCount++;
            decision.NextSubmissionAttemptUtc = null;
            return (decision, key);
        }, ct);
        try
        {
            var result = await approvals.SubmitAsync(new(actor.CompanyId, NoticeOfDecisionApprovalSource.Code,
                submitted.decision.Id, submitted.decision.RespondentEmployeeId, submitted.key, submitted.key), ct);
            return await repository.WriteAsync(actor.CompanyId, "NOD.Approval", async () =>
            {
                var decision = await repository.GetDecisionAsync(actor.CompanyId, id, true, ct);
                if (decision is not null) decision.ApprovalRequestId = result.Request.RequestId;
                return DecisionDescribe(decision!);
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await repository.WriteAsync(actor.CompanyId, "NOD.Approval", async () =>
            {
                var decision = await repository.GetDecisionAsync(actor.CompanyId, id, true, ct);
                if (decision is not null)
                {
                    decision.Status = NoticeOfDecisionStatus.Draft;
                    decision.SubmissionFailure = error.Message[..Math.Min(error.Message.Length, 500)];
                }
                return true;
            }, ct);
            throw;
        }
    }

    private static InvestigationResponse Describe(InvestigationRecord item) =>
        new(item.Id, item.CaseId, item.InvestigatorEmployeeId, item.Scope, item.InterviewNotes, item.Summary,
            item.Recommendation, item.StartedDate, item.CompletedDate, item.CreatedAtUtc, item.UpdatedAtUtc,
            item.RowVersion,
            item.Findings.Select(x => new InvestigationFindingResponse(x.Id, x.PolicyOffenseId, x.Allegation, x.Status, x.Rationale)).ToArray(),
            item.Evidence.Select(x => new InvestigationEvidenceResponse(x.Id, x.Title, x.Description, x.StorageKey, x.RecordedAtUtc)).ToArray());

    private static NoticeOfDecisionResponse DecisionDescribe(NoticeOfDecision item) =>
        new(item.Id, item.DecisionNumber, item.CaseId, item.RespondentEmployeeId, item.InvestigationId,
            item.DecisionText, item.OutcomeRemarks, item.Status, item.ApprovalRequestId, item.IssuanceDate,
            item.ServiceDate, item.CreatedAtUtc, item.UpdatedAtUtc, item.RowVersion,
            item.SubmissionKey, item.SubmissionFailure);

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

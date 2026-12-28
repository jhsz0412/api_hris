using EmployeeRelations.Domain;
using Approvals.Application;

namespace EmployeeRelations.Application;

public sealed class NoticeToExplainService(IEmployeeRelationsAccess access, INoticeToExplainRepository repository,
    IApprovalConsumerService? approvals = null)
{
    public async Task<NoticeToExplainResponse[]> ListAsync(bool mine, CancellationToken ct)
    {
        if (mine)
            access.RequireCompany(EmployeeRelationsNoticePermissions.MyNoticesRead, false);
        else
            access.RequireCompany(EmployeeRelationsNoticePermissions.NoticesRead, false);
        var actor = access.RequireCompany(mine ? EmployeeRelationsNoticePermissions.MyNoticesRead : EmployeeRelationsNoticePermissions.NoticesRead, false);
        Guid? employeeId = mine ? actor.EmployeeId : null;
        if (mine && !employeeId.HasValue)
            throw new UnauthorizedAccessException("Your account is not linked to a company employee.");
        var notMine = employeeId is null;
        var employeeOnly = await repository.ListAsync(actor.CompanyId, notMine ? null : employeeId, ct);
        return employeeOnly.Select(Describe).ToArray();
    }

    public async Task<NoticeToExplainResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsNoticePermissions.NoticesRead, false);
        var notice = await repository.GetAsync(actor.CompanyId, id, false, ct)
            ?? throw new KeyNotFoundException("Notice to Explain not found.");
        return Describe(notice);
    }

    public async Task<NoticeToExplainResponse> SaveAsync(Guid? id, NoticeToExplainInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsNoticePermissions.NoticesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "NTE", async () =>
        {
            NoticeToExplain? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Notice to Explain not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
                if (existing.Status != NoticeToExplainStatus.Draft)
                    throw new InvalidOperationException("Issued or authorized notices are immutable.");
            }
            if (input.ResponseDays < 1 || input.ResponseDays > 60)
                throw new ArgumentException("Response days must be between 1 and 60.");
            var notice = existing ?? new NoticeToExplain { CompanyId = actor.CompanyId };
            notice.NoticeNumber = input.NoticeNumber;
            notice.CaseId = input.CaseId;
            notice.RespondentEmployeeId = input.RespondentEmployeeId;
            notice.Allegations = input.Allegations;
            notice.Instructions = input.Instructions;
            notice.IssuanceDate = input.IssuanceDate;
            notice.ResponseDeadline = input.IssuanceDate.AddDays(input.ResponseDays);
            notice.Validate();
            if (await repository.NoticeNumberExistsAsync(actor.CompanyId, notice.NormalizedNoticeNumber, id, ct))
                throw new InvalidOperationException("A Notice to Explain with this number already exists.");
            if (existing is null) repository.Add(notice);
            return notice;
        }, ct);
        return Describe(saved);
    }

    public async Task<NoticeToExplainResponse> SubmitForApprovalAsync(Guid id, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsNoticePermissions.NoticesManage, true);
        if (approvals is null) throw new InvalidOperationException("Approval integration is unavailable.");
        var submitted = await repository.WriteAsync(actor.CompanyId, "NTE.Approval", async () =>
        {
            var notice = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Notice to Explain not found.");
            CheckVersion(notice.RowVersion, rowVersion);
            if (notice.Status != NoticeToExplainStatus.Draft)
                throw new InvalidOperationException("Only draft notices can be submitted for approval.");
            var key = notice.SubmissionKey ??= Guid.NewGuid();
            notice.Status = NoticeToExplainStatus.PendingAuthorization;
            notice.SubmissionAttemptCount++;
            notice.NextSubmissionAttemptUtc = null;
            return (notice, key);
        }, ct);
        try
        {
            var result = await approvals.SubmitAsync(new(actor.CompanyId, NoticeToExplainApprovalSource.Code,
                submitted.notice.Id, submitted.notice.RespondentEmployeeId, submitted.key, submitted.key), ct);
            return await repository.WriteAsync(actor.CompanyId, "NTE.Approval", async () =>
            {
                var notice = await repository.GetAsync(actor.CompanyId, id, true, ct);
                if (notice is not null) notice.ApprovalRequestId = result.Request.RequestId;
                return Describe(notice!);
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await repository.WriteAsync(actor.CompanyId, "NTE.Approval", async () =>
            {
                var notice = await repository.GetAsync(actor.CompanyId, id, true, ct);
                if (notice is not null)
                {
                    notice.Status = NoticeToExplainStatus.Draft;
                    notice.SubmissionFailure = error.Message[..Math.Min(error.Message.Length, 500)];
                }
                return true;
            }, ct);
            throw;
        }
    }

    public async Task<NoticeToExplainResponse> IssueAsync(Guid id, NoticeStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsNoticePermissions.NoticesIssue, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "NTE", async () =>
        {
            var notice = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Notice to Explain not found.");
            CheckVersion(notice.RowVersion, input.RowVersion);
            if (notice.Status != NoticeToExplainStatus.Authorized)
                throw new InvalidOperationException("The notice must be approved before issuance.");
            notice.Status = NoticeToExplainStatus.Issued;
            notice.IssuedAtUtc = DateTime.UtcNow;
            return notice;
        }, ct);
        return Describe(saved);
    }

    public async Task<NoticeToExplainResponse> ConfirmServiceAsync(Guid id, NoticeServiceInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsNoticePermissions.NoticesIssue, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "NTE.Service", async () =>
        {
            var notice = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Notice to Explain not found.");
            CheckVersion(notice.RowVersion, input.RowVersion);
            if (notice.Status != NoticeToExplainStatus.Issued)
                throw new InvalidOperationException("Only issued notices can be confirmed as served.");
            var service = new NoticeServiceRecord
            {
                CompanyId = actor.CompanyId,
                NoticeId = notice.Id,
                ServiceDate = input.ServiceDate,
                ServiceMethod = input.ServiceMethod,
                ServedToName = input.ServedToName
            };
            repository.AddService(service);
            notice.ServiceDate = input.ServiceDate;
            notice.ResponseDeadline = input.ServiceDate.AddDays(5);
            notice.Status = NoticeToExplainStatus.Served;
            return notice;
        }, ct);
        return Describe(saved);
    }

    public async Task<NoticeToExplainResponse> SubmitExplanationAsync(Guid id, EmployeeExplanationInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsNoticePermissions.MyNoticesRead, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "NTE.Explanation", async () =>
        {
            var notice = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Notice to Explain not found.");
            CheckVersion(notice.RowVersion, input.RowVersion);
            if (!actor.EmployeeId.HasValue || notice.RespondentEmployeeId != actor.EmployeeId)
                throw new UnauthorizedAccessException("Only the respondent employee can submit this explanation.");
            if (notice.Status is NoticeToExplainStatus.Cancelled or NoticeToExplainStatus.Responded)
                throw new InvalidOperationException("The notice cannot accept another explanation.");
            if (string.IsNullOrWhiteSpace(input.ExplanationText) || input.ExplanationText.Length > 20000)
                throw new ArgumentException("Explanation text is required and must be at most 20000 characters.");
            repository.AddExplanation(new EmployeeExplanation
            {
                CompanyId = actor.CompanyId,
                NoticeId = notice.Id,
                RespondentEmployeeId = notice.RespondentEmployeeId,
                ExplanationText = input.ExplanationText.Trim(),
                SubmittedAtUtc = DateTime.UtcNow
            });
            notice.Status = NoticeToExplainStatus.Responded;
            return notice;
        }, ct);
        return Describe(saved);
    }

    private static NoticeToExplainResponse Describe(NoticeToExplain notice) =>
        new(notice.Id, notice.NoticeNumber, notice.CaseId, notice.RespondentEmployeeId, notice.Allegations,
            notice.Instructions, notice.IssuanceDate, notice.ServiceDate, notice.ResponseDeadline, notice.Status,
            notice.ApprovalRequestId, notice.IssuedAtUtc, notice.CancelledAtUtc, notice.CreatedAtUtc,
            notice.UpdatedAtUtc, notice.RowVersion,
            notice.ServiceRecords.OrderByDescending(x => x.ServiceDate).Select(x =>
                new NoticeServiceResponse(x.Id, x.ServiceDate, x.ServiceMethod, x.ServedToName, x.RecordedAtUtc)).ToArray(),
            notice.Explanations.OrderByDescending(x => x.SubmittedAtUtc).Select(x =>
                new EmployeeExplanationResponse(x.Id, x.RespondentEmployeeId, x.ExplanationText,
                    x.SubmittedAtUtc, x.RowVersion)).ToArray(),
            notice.SubmissionKey, notice.SubmissionFailure);

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

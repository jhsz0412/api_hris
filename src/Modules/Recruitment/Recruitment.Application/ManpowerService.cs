using Approvals.Application;
using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class ManpowerService(IRecruitmentAccess access, IManpowerRepository requests, IRecruitmentSettingsRepository settings,
    IManpowerDirectory directory, IManpowerFileStorage storage, IApprovalConsumerService approvals,
    ManpowerApprovalProcessor processor, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ManpowerSummary[]> ListAsync(bool mine, int offset, CancellationToken ct)
    {
        var actor = Require(mine, false);
        if (offset < 0) throw new ArgumentException("Offset cannot be negative.");
        return (await requests.ListAsync(actor.CompanyId, mine ? actor.EmployeeId : null, offset, ct)).Select(DescribeSummary).ToArray();
    }

    public async Task<ManpowerOptions> OptionsAsync(bool mine, CancellationToken ct)
    {
        var actor = Require(mine, false);
        var reasons = await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.RequestReason, ct);
        var priorities = await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.Priority, ct);
        var organization = await directory.OptionsAsync(actor, mine, ct);
        return new(organization.Departments,
            organization.Positions.Select(x => new ManpowerPositionChoice(x.DepartmentId, x.PositionId, x.Name)).ToArray(),
            organization.EmploymentTypes,
            organization.Employees.Select(x => new ManpowerReplacementChoice(x.Id, x.Name, x.DepartmentId, x.PositionId)).ToArray(),
            organization.Today,
            reasons.Where(x => x.IsActive).Select(x => new ManpowerOption(x.Id, x.Name)).ToArray(),
            priorities.Where(x => x.IsActive).Select(x => new ManpowerOption(x.Id, x.Name)).ToArray(),
            CanEditCompensation(actor));
    }

    public async Task<ManpowerResponse> GetAsync(Guid id, bool mine, CancellationToken ct)
    {
        var actor = Require(mine, false);
        return await DescribeAsync(await FindAsync(actor, id, mine, false, ct), actor, ct);
    }

    public async Task<ManpowerResponse> SaveAsync(Guid? id, bool mine, ManpowerInput input, CancellationToken ct)
    {
        var actor = Require(mine, true);
        if (input.Details is null) throw new ArgumentException("Manpower request details are required.");
        if ((input.Compensation is not null || input.ClearCompensation) && !CanEditCompensation(actor))
            throw new UnauthorizedAccessException();
        var options = await directory.OptionsAsync(actor, mine, ct);
        var request = await requests.WriteAsync(async () =>
        {
            var item = id is Guid key ? await FindAsync(actor, key, mine, true, ct)
                : new ManpowerRequest(actor.CompanyId, actor.EmployeeId ?? throw new UnauthorizedAccessException(), Now);
            if (id.HasValue) item.CheckVersion(input.RowVersion);
            item.SetDetails(input.Details);
            await ValidateAsync(item, options, false, ct);
            if (input.ClearCompensation) item.SetCompensation(null, null, null);
            else if (input.Compensation is { } terms) item.SetCompensation(terms.Minimum, terms.Maximum, terms.Currency);
            if (id is null) requests.Add(item);
            History(item, id.HasValue ? "Updated" : "Created", actor.UserId);
            return item;
        }, ct);
        return await DescribeAsync(request, actor, ct);
    }

    public async Task<ManpowerResponse> SubmitAsync(Guid id, bool mine, ManpowerCommand input, CancellationToken ct)
    {
        var actor = Require(mine, true);
        var options = await directory.OptionsAsync(actor, mine, ct);
        var request = await requests.WriteAsync(async () =>
        {
            var item = await FindAsync(actor, id, mine, true, ct);
            if (item.Pending) return item;
            item.CheckVersion(input.RowVersion);
            await ValidateAsync(item, options, true, ct);
            item.Submit(Now);
            History(item, "Submitted", actor.UserId);
            return item;
        }, ct);
        if (request.Status == ManpowerStatus.Submitted) await processor.ProcessAsync(actor.CompanyId, id, ct);
        return await DescribeAsync(await FindAsync(actor, id, mine, false, ct), actor, ct);
    }

    public async Task<ManpowerResponse> CloseAsync(Guid id, bool mine, bool sendBack, ManpowerCommand input, CancellationToken ct)
    {
        if (mine && sendBack) throw new UnauthorizedAccessException();
        var actor = Require(mine, true);
        var item = await requests.WriteAsync(async () =>
        {
            var request = await FindAsync(actor, id, mine, true, ct);
            request.CheckVersion(input.RowVersion);
            request.RequestClosure(sendBack ? ManpowerStatus.Returned : ManpowerStatus.Cancelled, input.Reason, actor.UserId, Now);
            History(request, sendBack ? "Return requested" : "Cancellation requested", actor.UserId, input.Reason?.Trim());
            return request;
        }, ct);
        if (item.Pending) await processor.ProcessAsync(actor.CompanyId, id, ct);
        return await DescribeAsync(await FindAsync(actor, id, mine, false, ct), actor, ct);
    }

    public async Task<ApprovalConsumerStatus?> ApprovalAsync(Guid id, bool mine, CancellationToken ct)
    {
        var actor = Require(mine, false);
        var item = await FindAsync(actor, id, mine, false, ct);
        return item.SubmissionKey is Guid ? await approvals.GetStatusAsync(ManpowerApprovalSource.Cycle(item), ct) : null;
    }

    public async Task<ManpowerAttachmentItem> AttachAsync(Guid id, bool mine, byte[]? version, ManpowerUpload upload, CancellationToken ct)
    {
        var actor = Require(mine, true);
        var request = await FindAsync(actor, id, mine, false, ct);
        request.CheckVersion(version);
        request.RequireEditable();
        var attachmentId = Guid.NewGuid();
        var saved = await storage.SaveAsync(actor.CompanyId, id, upload, ct);
        try
        {
            return await requests.WriteAsync(async () =>
            {
                var current = await FindAsync(actor, id, mine, true, ct);
                current.CheckVersion(version);
                current.RequireEditable();
                if ((await requests.AttachmentsAsync(actor.CompanyId, id, ct)).Length >= 20)
                    throw new InvalidOperationException("A manpower request can have up to 20 attachments.");
                var file = new ManpowerAttachment(attachmentId, actor.CompanyId, id, saved.Key,
                    saved.Name, saved.ContentType, saved.Size, Now, actor.UserId);
                requests.Add(file);
                History(current, "Attachment uploaded", actor.UserId);
                return DescribeFile(file);
            }, ct);
        }
        catch
        {
            // Keep the bytes if an uncertain database commit may already have published the attachment reference.
            try
            {
                if (await requests.AttachmentAsync(actor.CompanyId, id, attachmentId, CancellationToken.None) is null)
                    await storage.DeleteAsync(saved.Key, CancellationToken.None);
            }
            catch { }
            throw;
        }
    }

    public async Task<ManpowerFileContent> OpenAsync(Guid id, Guid attachmentId, bool mine, CancellationToken ct)
    {
        var actor = Require(mine, false);
        var request = await FindAsync(actor, id, mine, false, ct);
        var item = await requests.AttachmentAsync(actor.CompanyId, id, attachmentId, ct) ?? throw new KeyNotFoundException();
        await requests.WriteAsync(() =>
        {
            History(request, "Attachment accessed", actor.UserId);
            return Task.FromResult(true);
        }, ct);
        var stream = await storage.OpenAsync(item.StorageKey, ct) ?? throw new KeyNotFoundException();
        return new(stream, item.FileName, item.ContentType);
    }

    private RecruitmentActor Require(bool mine, bool write)
    {
        var permission = mine ? RecruitmentPermissions.ManpowerOwn : write ? RecruitmentPermissions.ManpowerManage : RecruitmentPermissions.ManpowerRead;
        var actor = access.RequireCompany(permission, write);
        if (mine && actor.EmployeeId is null) throw new UnauthorizedAccessException();
        return actor;
    }

    private bool CanEditCompensation(RecruitmentActor actor) =>
        access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage);

    private async Task ValidateAsync(ManpowerRequest item, ManpowerOrgOptions options, bool submitting, CancellationToken ct)
    {
        var assignment = options.Positions.SingleOrDefault(x => x.DepartmentId == item.DepartmentId && x.PositionId == item.PositionId)
            ?? throw new ArgumentException("Select an active position assigned to this department.");
        if (!options.Departments.Any(x => x.Id == item.DepartmentId) || !options.EmploymentTypes.Any(x => x.Id == item.EmploymentTypeId))
            throw new ArgumentException("Select an active department and employment type in the selected company.");
        var reason = await settings.LoadReferenceAsync(item.CompanyId, ReferenceKind.RequestReason, item.ReasonId, ct);
        var priority = await settings.LoadReferenceAsync(item.CompanyId, ReferenceKind.Priority, item.PriorityId, ct);
        if (reason?.IsActive != true || priority?.IsActive != true) throw new ArgumentException("Select an active request reason and priority.");

        var replacement = options.Employees.SingleOrDefault(x => x.Id == item.ReplacementEmployeeId &&
            x.DepartmentId == item.DepartmentId && x.PositionId == item.PositionId);
        if (reason.Code == "REPLACEMENT" && replacement is null || item.ReplacementEmployeeId.HasValue && replacement is null)
            throw new ArgumentException("Select a replacement employee from the same department and position.");
        if (replacement is not null && item.RequestedHeadcount != 1)
            throw new ArgumentException("A request naming a replacement employee must request one hire.");
        if (!submitting) return;
        if (item.TargetHiringDate < options.Today) throw new ArgumentException("The target hiring date cannot be in the past.");
        var leaving = replacement is { OccupiesHeadcount: true, SeparationDate: DateOnly end } && end < item.TargetHiringDate ? 1 : 0;
        if (assignment.AuthorizedHeadcount is int limit && (long)assignment.ActiveEmployees - leaving + item.RequestedHeadcount > limit)
            throw new InvalidOperationException("The request exceeds the authorized headcount for this department and position.");
    }

    private async Task<ManpowerRequest> FindAsync(RecruitmentActor actor, Guid id, bool mine, bool track, CancellationToken ct)
    {
        var item = await requests.FindAsync(actor.CompanyId, id, track, ct);
        if (item is null || mine && item.RequesterEmployeeId != actor.EmployeeId) throw new KeyNotFoundException();
        return item;
    }

    private void History(ManpowerRequest item, string action, Guid userId, string? note = null) => requests.Add(new ManpowerHistory(
        item.CompanyId, item.Id, item.Status, action, Now, userId, item.SubmissionKey, item.ApprovalRequestId, note));

    private async Task<ManpowerResponse> DescribeAsync(ManpowerRequest item, RecruitmentActor actor, CancellationToken ct)
    {
        var showCompensation = CanEditCompensation(actor) || access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationRead);
        var details = new ManpowerDetails(item.DepartmentId, item.PositionId, item.EmploymentTypeId, item.ReasonId,
            item.PriorityId, item.ReplacementEmployeeId, item.Justification, item.RequestedHeadcount, item.TargetHiringDate);
        var history = await requests.HistoryAsync(item.CompanyId, item.Id, ct);
        var files = await requests.AttachmentsAsync(item.CompanyId, item.Id, ct);
        return new(DescribeSummary(item), details,
            showCompensation && item.Currency is not null ? new(item.CompensationMin, item.CompensationMax, item.Currency) : null,
            item.ApprovalRequestId, item.ApprovalWorkflowVersion, item.PendingClosure?.ToString(), history.Select(x => new ManpowerHistoryItem(
                x.Status.ToString(), x.Action, DateTime.SpecifyKind(x.OccurredAtUtc, DateTimeKind.Utc), x.UserId, x.ApprovalRequestId, x.Note)).ToArray(),
            files.Select(DescribeFile).ToArray(), item.RowVersion);
    }

    private static ManpowerSummary DescribeSummary(ManpowerRequest item) => new(item.Id, item.Number, item.RequesterEmployeeId,
        item.DepartmentId, item.PositionId, item.RequestedHeadcount, item.ApprovedHeadcount, item.TargetHiringDate, item.Status.ToString(), item.CreatedAtUtc);

    private static ManpowerAttachmentItem DescribeFile(ManpowerAttachment file) => new(file.Id, file.FileName, file.ContentType, file.Size, file.UploadedAtUtc);
}

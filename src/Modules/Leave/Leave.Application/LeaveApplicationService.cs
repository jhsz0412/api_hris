using Leave.Domain;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Scheduling.Application;

namespace Leave.Application;

public sealed class LeaveApplicationService(ILeaveAccess access, ILeaveApplicationRepository applications,
    ILeavePolicyRepository policies, ILeaveBalanceRepository balances, ILeaveOrganizationDirectory organization,
    ILeaveCalendarProvider calendars, IFileMalwareScanner scanner, TimeProvider clock, IScheduleOvertimeCheck overtime,
    ILeaveAttendanceConflict? attendance = null)
{
    public const int MaxAttachmentBytes = 5 * 1024 * 1024;
    private const int MaxAttachments = 3;

    public async Task<LeaveApplicationOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsRead, write: false);
        var clock = await calendars.GetClockAsync(actor.CompanyId, ct);
        var types = await policies.ListTypesAsync(actor.CompanyId, ct);
        var employees = actor.CanApplyForOthers
            ? await organization.EmploymentsAsync(actor.CompanyId, clock.LocalToday, null, ct) : [];
        var own = actor.EmployeeId is Guid employeeId
            ? employees.FirstOrDefault(employee => employee.EmployeeId == employeeId) ??
                (await organization.EmploymentsAsync(actor.CompanyId, clock.LocalToday, [employeeId], ct)).SingleOrDefault()
            : null;
        var applicable = own is not { IsEligible: true } ? [] : types.Where(type => type.IsActive &&
                type.IsEligibleFor(own.EmploymentTypeId, own.JobClassification, own.EmploymentStartDate, clock.LocalToday))
            .Select(type => new ApplicableLeavePolicy(type.Id, type.Name, type.Description, type.IsPaid, type.RequiresBalance,
                type.RequiresAttachment, type.MinimumNoticeDays, type.MaximumDaysPerRequest, type.Settings())).ToArray();
        return new(actor.EmployeeId, types.Where(type => type.IsActive)
                .Select(type => new LeaveApplicationTypeOption(type.Id, type.Name, type.RequiresBalance, type.RequiresAttachment,
                    type.AllowFullDay, type.AllowHalfDay, type.AllowHourly)).ToArray(),
            employees.Select(employee => new LeaveBalanceEmployeeOption(employee.EmployeeId, employee.EmployeeNumber, employee.Name)).ToArray(),
            clock.LocalToday, applicable);
    }

    public async Task<LeaveApplicationSummary[]> ListAsync(int offset, CancellationToken ct)
    {
        if (offset < 0) throw new ArgumentException("Offset must be nonnegative.");
        var actor = access.RequireCompany(LeavePermissions.ApplicationsRead, write: false);
        var types = (await policies.ListTypesAsync(actor.CompanyId, ct)).ToDictionary(type => type.Id, type => type.Name);
        var rows = await applications.ListAsync(actor.CompanyId, actor.EmployeeId, actor.CanApplyForOthers ? actor.UserId : null, offset, ct);
        return rows.Select(app => Summary(app, types[app.LeaveTypeId])).ToArray();
    }

    public async Task<LeaveApplicationDetails> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsRead, write: false);
        var application = await RequireVisibleAsync(actor, id, track: false, ct);
        return (await DescribeAsync(application, ct)) with { IsApplicant = application.EmployeeId == actor.EmployeeId };
    }

    public async Task<LeaveApplicationPreview> PreviewAsync(LeaveDraftInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsManage, write: true);
        var employee = ResolveApplicant(actor, input.EmployeeId);
        if (input.ApplicationId is Guid applicationId)
        {
            var draft = await RequireVisibleAsync(actor, applicationId, track: false, ct);
            draft.RequireDraft();
            if (draft.EmployeeId != employee || draft.CtoOnly != input.CtoOnly)
                throw new ArgumentException("The applicant and CTO filing mode cannot be changed.");
        }
        var result = await CalculateAsync(actor.CompanyId, employee, input.LeaveTypeId, input.StartDate, input.EndDate,
            input.Days, input.ApplicationId, ct, input.SelectionGuide, input.CtoOnly);
        decimal? available = null;
        if (result.Type.RequiresBalance)
        {
            var account = await balances.GetAccountAsync(actor.CompanyId, employee, result.Type.Id, result.Period.Id, false, ct);
            var today = (await calendars.GetClockAsync(actor.CompanyId, ct)).LocalToday;
            available = account is null ? 0 : await AvailableDaysAsync(account, input.EndDate > today ? input.EndDate : today, ct);
        }
        return new(result.Period.Id, result.Period.Name, result.Calculation.TotalDays, result.Calculation.Days,
            result.Type.RequiresAttachment, available, input.SelectionGuide);
    }

    public async Task<LeaveApplicationDetails> SaveAsync(Guid? id, LeaveDraftInput input, CancellationToken ct, Guid? copyFromId = null)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsManage, write: true);
        var employee = ResolveApplicant(actor, input.EmployeeId);
        var saved = await applications.WriteAsync(actor.CompanyId, async () =>
        {
            if (copyFromId is Guid originalId)
            {
                var original = await RequireVisibleAsync(actor, originalId, track: false, ct);
                if (original.EmployeeId != employee || original.Status is not (LeaveApplicationStatus.Rejected or LeaveApplicationStatus.Cancelled))
                    throw new InvalidOperationException("Only a rejected or cancelled application can be copied for the same applicant.");
            }
            var draft = id is Guid existing ? await RequireDraftAsync(actor, existing, input.RowVersion, ct)
                : new LeaveApplication { CompanyId = actor.CompanyId, EmployeeId = employee, AuthorUserId = actor.UserId,
                    OriginalApplicationId = copyFromId, CtoOnly = input.CtoOnly };
            if (draft.EmployeeId != employee || draft.CtoOnly != input.CtoOnly)
                throw new ArgumentException("The applicant and CTO filing mode cannot be changed.");
            var result = await CalculateAsync(actor.CompanyId, employee, input.LeaveTypeId, input.StartDate, input.EndDate,
                input.Days, id, ct, ctoOnly: draft.CtoOnly);
            draft.SaveDraft(input.LeaveTypeId, result.Period.Id, result.Calculation, input.Reason, input.Days is { Length: > 0 });
            if (id is null)
            {
                applications.Add(draft);
                applications.Record(draft, copyFromId is null ? LeaveApplicationEventKind.DraftCreated : LeaveApplicationEventKind.DraftCopied,
                    clock.GetUtcNow().UtcDateTime, actor.UserId);
            }
            return draft;
        }, ct);
        return await DescribeAsync(saved, ct);
    }

    public async Task DeleteAsync(Guid id, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsManage, write: true);
        await applications.WriteAsync(actor.CompanyId, async () =>
        {
            applications.Remove(await RequireDraftAsync(actor, id, rowVersion, ct));
            return true;
        }, ct);
    }

    public async Task<LeaveApplicationDetails> UploadAsync(Guid id, byte[] rowVersion, string rawName, Stream stream, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsManage, write: true);
        (await RequireVisibleAsync(actor, id, track: false, ct)).RequireDraft();
        var fileName = DocumentFileValidation.SanitizeFileName(rawName);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(), ct)) != 0)
        {
            if (buffer.Length + read > MaxAttachmentBytes) throw new ArgumentException("Attachments can be at most 5 MB.");
            buffer.Write(chunk, 0, read);
        }
        var bytes = buffer.ToArray();
        var type = DocumentFileValidation.Detect(bytes, fileName);
        using var scanStream = new MemoryStream(bytes, writable: false);
        if ((await scanner.ScanAsync(scanStream, fileName, type.ContentType, ct)).Verdict != FileScanVerdict.Clean)
            throw new ArgumentException("The attachment failed the file scan.");

        var draft = await applications.WriteAsync(actor.CompanyId, async () =>
        {
            var app = await RequireDraftAsync(actor, id, rowVersion, ct);
            if ((await applications.AttachmentsAsync(actor.CompanyId, id, ct)).Length >= MaxAttachments)
                throw new InvalidOperationException("An application can contain up to three attachments.");
            var attachmentId = Guid.NewGuid();
            applications.AddAttachment(new LeaveAttachment
            {
                Id = attachmentId, CompanyId = actor.CompanyId, ApplicationId = id, FileName = fileName,
                ContentType = type.ContentType, Length = bytes.Length,
                Content = new LeaveAttachmentContent { CompanyId = actor.CompanyId, AttachmentId = attachmentId, Bytes = bytes }
            });
            app.MarkChanged();
            return app;
        }, ct);
        return await DescribeAsync(draft, ct);
    }

    public async Task<LeaveAttachmentFile> DownloadAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsRead, write: false);
        await RequireVisibleAsync(actor, id, track: false, ct);
        return await LoadAttachmentAsync(actor.CompanyId, id, attachmentId, ct);
    }

    internal async Task<LeaveAttachmentFile> LoadAttachmentAsync(Guid companyId, Guid id, Guid attachmentId, CancellationToken ct)
    {
        var file = await applications.AttachmentAsync(companyId, id, attachmentId, download: true, ct);
        if (file?.Content is null) throw new KeyNotFoundException("Attachment not found.");
        return new(file.FileName, file.ContentType, file.Content.Bytes);
    }

    public async Task<LeaveApplicationDetails> RemoveAttachmentAsync(Guid id, Guid attachmentId, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsManage, write: true);
        var draft = await applications.WriteAsync(actor.CompanyId, async () =>
        {
            var app = await RequireDraftAsync(actor, id, rowVersion, ct);
            var attachment = await applications.AttachmentAsync(actor.CompanyId, id, attachmentId, download: false, ct)
                ?? throw new KeyNotFoundException("Attachment not found.");
            applications.RemoveAttachment(attachment);
            app.MarkChanged();
            return app;
        }, ct);
        return await DescribeAsync(draft, ct);
    }

    internal async Task<(LeaveType Type, LeavePeriod Period, LeaveCalculation Calculation)> CalculateAsync(Guid company,
        Guid employee, Guid typeId, DateOnly start, DateOnly end, LeaveDaySelection[]? days, Guid? exceptId, CancellationToken ct,
        bool selectionGuide = false, bool ctoOnly = false)
    {
        if (start == default || end < start)
            throw new ArgumentException("Provide a start date and an end date on or after it.");
        if (days?.Any(day => day.Portion == LeaveDayPortion.Half) == true)
            throw new ArgumentException("Choose morning or afternoon for a half day.");
        var calendar = await calendars.GetCalendarAsync(company, employee, start, end, ct);
        var employment = (await organization.EmploymentsAsync(company, start, [employee], ct)).SingleOrDefault();
        var current = (await organization.EmploymentsAsync(company, calendar.LocalToday, [employee], ct)).SingleOrDefault();
        var last = (await organization.EmploymentsAsync(company, end, [employee], ct)).SingleOrDefault();
        if (employment is not { IsEligible: true } || current is not { IsEligible: true } || last is not { IsEligible: true })
            throw new ArgumentException("The applicant must have an eligible employment in this company for the requested dates.");
        var type = await policies.GetTypeAsync(company, typeId, track: false, ct) ?? throw new KeyNotFoundException("Leave type not found.");
        if (!type.IsActive || !type.IsEligibleFor(employment.EmploymentTypeId, employment.JobClassification,
            employment.EmploymentStartDate, start))
            throw new ArgumentException("The applicant is ineligible for the selected leave type.");
        LeaveCalculator.ValidateNotice(type, start, calendar);
        var calculation = selectionGuide ? LeaveCalculator.Calculate(calendar, start, end, null, null) :
            LeaveCalculator.Calculate(calendar, start, end, days, type.MaximumDaysPerRequest, type);
        var period = (await balances.ListPeriodsAsync(company, typeId, ct)).SingleOrDefault(p => p.StartDate <= start && end <= p.EndDate)
            ?? throw new ArgumentException("The requested dates must fit within one configured leave period.");
        if (ctoOnly)
        {
            if (!type.RequiresBalance || calculation.Days.Any(day => day.CoveredIntervals is not { Length: > 0 }))
                throw new ArgumentException("CTO requires published schedule coverage and a CTO credit account.");
            var entries = await balances.BalanceEntriesAsync(company, [employee], type.Id, period.Id, ct);
            if (!entries.Any(entry => entry.EntryType == LeaveLedgerEntryType.OvertimeCredit) ||
                entries.Any(entry => entry.OvertimeSourceId is null && entry.GrantedDelta + entry.AdjustedDelta > 0))
                throw new InvalidOperationException("Select a leave account funded exclusively by Overtime CTO credits.");
        }
        if (selectionGuide) return (type, period, calculation);
        if (await applications.OverlapsAsync(company, employee, exceptId, calculation, ct))
            throw new InvalidOperationException("The requested days overlap a pending or approved leave application.");
        var adjacentStart = DateOnly.FromDayNumber(Math.Max(0, start.DayNumber - 1));
        var adjacentEnd = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, end.DayNumber + 1));
        var overtimeRows = await overtime.OpenAsync(company, [employee], adjacentStart, adjacentEnd, ct);
        if (overtimeRows.Any(request => calculation.Days.Any(day => day.CoveredIntervals is { Length: > 0 } intervals
            ? intervals.Any(interval => interval.Start < request.EndsAt && request.StartsAt < interval.End)
            : day.Date == request.WorkDate)))
            throw new InvalidOperationException("The requested leave overlaps submitted or approved overtime. Resolve the overtime conflict before filing.");
        if (attendance is not null)
        {
            foreach (var day in calculation.Days)
            {
                var conflict = false;
                if (day.CoveredIntervals is { Length: > 0 } intervals)
                {
                    foreach (var interval in intervals)
                        if (await attendance.OverlapsAsync(company, employee, day.Date, interval.Start, interval.End, ct))
                        {
                            conflict = true;
                            break;
                        }
                }
                else conflict = await attendance.OverlapsAsync(company, employee, day.Date, null, null, ct);
                if (conflict)
                    throw new InvalidOperationException("The requested leave overlaps a submitted or approved attendance work application.");
            }
        }
        return (type, period, calculation);
    }

    internal async Task<decimal> AvailableDaysAsync(LeaveAccount account, DateOnly availableOn, CancellationToken ct)
    {
        if (await balances.HasExpiredOvertimeCreditAsync(account.CompanyId, account.EmployeeId,
                account.LeaveTypeId, account.LeavePeriodId, availableOn, ct))
            return 0;
        var entries = await balances.BalanceEntriesAsync(account.CompanyId, [account.EmployeeId], account.LeaveTypeId, account.LeavePeriodId, ct);
        var due = LeaveCreditBalances.Expiring(account, entries).Where(item => item.ExpiresOn < availableOn).Sum(item => item.Days);
        return account.AvailableDays - due;
    }

    private static Guid ResolveApplicant(LeaveActor actor, Guid? employeeId)
    {
        if (employeeId is Guid requested && requested != actor.EmployeeId)
        {
            if (!actor.CanApplyForOthers) throw new UnauthorizedAccessException();
            return requested;
        }
        return actor.EmployeeId ?? throw new UnauthorizedAccessException("Your account has no active employment in the selected company.");
    }

    internal async Task<LeaveApplication> RequireVisibleAsync(LeaveActor actor, Guid id, bool track, CancellationToken ct)
    {
        var application = await applications.FindAsync(actor.CompanyId, id, track, ct);
        if (application is null || application.EmployeeId != actor.EmployeeId &&
            !(actor.CanApplyForOthers && application.AuthorUserId == actor.UserId))
            throw new KeyNotFoundException("Leave application not found.");
        return application;
    }

    private async Task<LeaveApplication> RequireDraftAsync(LeaveActor actor, Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var draft = await RequireVisibleAsync(actor, id, track: true, ct);
        draft.RequireDraft();
        LeavePolicyService.CheckVersion(draft.RowVersion, rowVersion);
        return draft;
    }

    internal async Task<LeaveApplicationDetails> DescribeAsync(LeaveApplication application, CancellationToken ct)
    {
        var type = await policies.GetTypeAsync(application.CompanyId, application.LeaveTypeId, track: false, ct);
        var files = await applications.AttachmentsAsync(application.CompanyId, application.Id, ct);
        var history = await applications.HistoryAsync(application.CompanyId, application.Id, ct);
        return new(Summary(application, type?.Name ?? "Unavailable leave type"), application.LeavePeriodId, application.Reason,
            application.HasExplicitDays, application.Days.OrderBy(day => day.Date).Select(day => day.Describe()).ToArray(),
            files.Select(file => new LeaveAttachmentInfo(file.Id, file.FileName, file.ContentType, file.Length, file.CreatedAtUtc)).ToArray(),
            application.RowVersion, application.SubmissionError, application.OriginalApplicationId, LeaveHistory.Describe(history, true),
            CtoOnly: application.CtoOnly);
    }

    internal static LeaveApplicationSummary Summary(LeaveApplication app, string typeName) =>
        new(app.Id, app.EmployeeId, app.LeaveTypeId, app.SubmittedPolicyName ?? typeName, app.StartDate, app.EndDate,
            app.TotalDays, app.Status.ToString());
}

using Leave.Application;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Overtime.Application;
using Overtime.Domain;
using Scheduling.Application;
using Scheduling.Domain;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

internal sealed class OvertimeRequestDirectory(IOrganizationRepository organization, IApprovalOrganizationDirectory companyDirectory,
    IEmployeeReadScopeResolver scopes, IEmployeeScheduleCalendar schedule, ICompanyCalendarConfiguration calendar,
    ILeaveWorkConflictReader leave, EmployeeDocumentService documents, IAttendanceApplicationStore attendance) : IOvertimeRequestDirectory
{
    public async Task<OvertimeEmployeeChoice[]> VisibleAsync(OvertimeActor actor, string permission, CancellationToken ct)
    {
        if (permission == OvertimePermissions.SelfOwn)
        {
            var self = actor.EmployeeId is Guid id ? await organization.GetEmployeeReadAsync(id, false, EmployeeReadScope.Global, ct) : null;
            return self is not null && self.CompanyId == actor.CompanyId
                ? [new(self.Id, self.EmployeeNumber, $"{self.FirstName} {self.LastName}")] : [];
        }
        var scope = scopes.Resolve(permission);
        var employees = await organization.EmployeesReadAsync(true, false, scope, EmployeeReadScope.None, ct);
        return employees.Where(x => x.CompanyId == actor.CompanyId)
            .Select(x => new OvertimeEmployeeChoice(x.Id, x.EmployeeNumber, $"{x.FirstName} {x.LastName}")).ToArray();
    }

    public async Task<OvertimeEmployment> EmploymentAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct)
    {
        var employment = await organization.GetEmployeeReadAsync(employee, false, EmployeeReadScope.Global, ct);
        if (employment is null || employment.CompanyId != company) throw new KeyNotFoundException("Employment not found.");
        var assignments = await organization.EmployeeAssignmentsReadAsync(employee, EmployeeReadScope.Global, ct);
        var assignment = assignments?.Where(x => x.IsPrimary && x.EffectiveFrom <= date && (x.EffectiveTo == null || x.EffectiveTo >= date))
            .OrderByDescending(x => x.EffectiveFrom).FirstOrDefault();
        var histories = await organization.EmployeeEmploymentHistoryReadAsync(employee, EmployeeReadScope.Global, ct);
        var statusId = histories?.Where(x => x.EffectiveDate <= date).OrderByDescending(x => x.EffectiveDate)
            .ThenByDescending(x => x.CreatedAtUtc).FirstOrDefault()?.NewStatusId ?? employment.EmploymentStatusId;
        var status = (await organization.EmploymentStatusesListAsync(ct)).SingleOrDefault(x => x.Id == statusId);
        var eligible = !employment.IsArchived && employment.CurrentEmploymentStartDate <= date &&
            (employment.SeparationDate is null || date <= employment.SeparationDate) && status?.AllowsAccess == true;
        return new(employee, employment.EmployeeNumber, $"{employment.FirstName} {employment.LastName}",
            assignment?.DepartmentId ?? employment.DepartmentId, assignment?.PositionId ?? employment.PositionId,
            assignment?.EmploymentTypeId ?? employment.EmploymentTypeId, statusId, eligible, employment.PersonId);
    }

    public Task<string> TimeZoneAsync(Guid company, CancellationToken ct) => companyDirectory.TimeZoneAsync(company, ct);

    public async Task<Dictionary<Guid, string>> DepartmentNamesAsync(Guid company, Guid[] ids, CancellationToken ct) =>
        (await companyDirectory.DepartmentsAsync(company, ids, ct)).ToDictionary(x => x.Id, x => x.Name);

    public async Task<OvertimeScheduleDay[]> ScheduleAsync(Guid company, Guid employee, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var days = await schedule.ReadPublishedAsync(company, employee, from, to, ct);
        var holidays = (await calendar.ReadAsync(company, ct)).Holidays.Where(x => from <= x.Date && x.Date <= to)
            .ToDictionary(x => x.Date);
        return days.Select(day =>
        {
            var holiday = holidays.GetValueOrDefault(day.WorkDate);
            var classification = holiday is not null || day.Status == ScheduleDayStatus.Holiday ? OvertimeWorkClass.Holiday : day.Status switch
            {
                ScheduleDayStatus.Working => OvertimeWorkClass.WorkingDay,
                ScheduleDayStatus.Rest => OvertimeWorkClass.RestDay,
                _ => OvertimeWorkClass.MissingSchedule
            };
            var revision = day.CalendarRevision ?? (holiday is null ? null : $"holiday:{holiday.Id:D}/{Convert.ToBase64String(holiday.RowVersion)}");
            var overtime = day.ShiftOvertime is null ? null : new OvertimeShiftOverrides(
                day.ShiftOvertime.MaximumApplicationMinutes, day.ShiftOvertime.MaximumUnpaidBreakMinutes,
                day.ShiftOvertime.MaximumDailyMinutes, day.ShiftOvertime.MinimumDailyMinutes,
                day.ShiftOvertime.MinimumApplicationMinutes, day.ShiftOvertime.AllowBeforeShift,
                day.ShiftOvertime.AllowAfterShift, day.ShiftOvertime.AutoBreakThresholdMinutes,
                day.ShiftOvertime.AutoBreakDeductionMinutes);
            var profile = day.ShiftRevisionId is null && day.ShiftCode is null ? null : new OvertimeShiftProfile(
                day.ShiftCode, day.ShiftType?.ToString(), day.SchedulingMode?.ToString(), day.ShiftVersion,
                day.IsOvernight, day.FlexibleWindow?.EarliestTimeIn, day.FlexibleWindow?.LatestTimeIn,
                day.FlexibleWindow?.LatestTimeOut, day.FlexibleWindow?.CoreStart, day.FlexibleWindow?.CoreEnd,
                day.FlexibleWindow?.RequiredNetMinutes, day.FlexibleWindow?.BreakRule.ToString(),
                day.GracePeriodPreview?.Enabled ?? false, day.GracePeriodPreview?.Minutes ?? 0,
                day.GracePeriodPreview?.StartFromGrace ?? false, day.GracePeriodPreview?.PreCaptureMinutes ?? 0,
                day.GracePeriodPreview?.PostCaptureMinutes ?? 0);
            return new OvertimeScheduleDay(day.WorkDate, day.IsPublished, classification, day.RevisionId, revision, day.ShiftName,
                day.StartsAt, day.EndsAt, holiday?.Name ?? day.HolidayName,
                (day.WorkingIntervals ?? []).Select(x => new OvertimeWindow(x.Start, x.End)).ToArray(), overtime, profile);
        }).ToArray();
    }

    public async Task<bool> LeaveConflictAsync(Guid company, Guid employee, DateOnly workDate, OvertimeWindow window,
        TimeZoneInfo zone, CancellationToken ct)
    {
        var start = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(window.Start, zone).DateTime);
        var end = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(window.End.AddTicks(-1), zone).DateTime);
        var days = await leave.ReadAsync(company, employee, start.AddDays(-1), end, ct);
        return days.Any(day => day.CoveredIntervals is { Length: > 0 } intervals
            ? intervals.Any(interval => window.Overlaps(new(interval.Start, interval.End)))
            : day.Date == workDate || start <= day.Date && day.Date <= end);
    }

    public Task<bool> AttendanceConflictAsync(Guid company, Guid employee, DateOnly workDate, OvertimeWindow window, CancellationToken ct) =>
        attendance.HasWorkConflictAsync(company, employee, workDate, new(window.Start, window.End), true, ct);

    public async Task<OvertimeEvidenceChoice[]> EvidenceAsync(OvertimeActor actor, Guid employee, CancellationToken ct)
    {
        var files = actor.EmployeeId == employee ? await documents.ListSelfAsync(ct) : await documents.ListAsync(employee, ct);
        return files.Where(x => x.EmployeeId == employee && x.Status == "Active")
            .SelectMany(x => x.Versions.Select(version => new OvertimeEvidenceChoice(x.Id, version.Id, version.OriginalFileName))).ToArray();
    }
}

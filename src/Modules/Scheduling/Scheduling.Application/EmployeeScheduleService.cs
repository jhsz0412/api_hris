using System.Text.Json;
using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed class EmployeeScheduleService(ISchedulingAccess access, ISchedulingStore store, PatternService patternService,
    IEmployeeScheduleCalendar calendar, ILeaveOrganizationDirectory organization, IApprovalOrganizationDirectory departments,
    IScheduleChangeLeaveCheck leave, TimeProvider clock)
{
    public async Task<ScheduleAdminOptions> OptionsAsync(CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        var (today, _) = await ClockAsync(company, ct);
        var roster = await organization.EmploymentsAsync(company, today, null, ct);
        var groups = await departments.DepartmentsAsync(company, null, ct);
        var patterns = await store.PatternsAsync(company, ct);
        return new(roster.Select(Choice).ToArray(), groups.Select(group => new ScheduleDepartment(group.Id, group.Name)).ToArray(),
            patterns.Where(pattern => pattern.IsActive).Select(pattern => new SchedulePatternChoice(pattern.Id, pattern.Name, pattern.Version)).ToArray(), today);
    }

    public async Task<EmployeeScheduleChoice[]> PreviewTargetsAsync(AssignmentTargetInput input, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        if (input.DepartmentId is Guid department)
        {
            if (input.EmployeeIds is { Length: > 0 }) throw new ArgumentException("Use employees or a department for target preview.");
            if ((await departments.DepartmentsAsync(company, [department], ct)).Length != 1)
                throw new KeyNotFoundException("Department not found.");
            var (today, _) = await ClockAsync(company, ct);
            return (await organization.EmploymentsAsync(company, today, null, ct)).Where(employee => employee.DepartmentId == department)
                .Select(Choice).ToArray();
        }
        return (await RequireEmploymentsAsync(company, input.EmployeeIds ?? [], ct)).Select(Choice).ToArray();
    }

    public async Task<AssignmentDetails[]> AssignmentsAsync(Guid employee, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        return (await store.AssignmentsAsync(company, [employee], null, null, ct)).Select(Describe).ToArray();
    }

    public async Task<AssignmentDetails[]> SaveAsync(Guid? id, ScheduleAssignmentInput input, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesManage, true).CompanyId;
        var employments = await RequireEmploymentsAsync(company, input.EmployeeIds, ct);
        var saved = await store.WriteAsync(company, async () =>
        {
            var pattern = (await store.PatternRevisionsAsync(company, [input.PatternVersionId], ct)).SingleOrDefault()
                ?? throw new KeyNotFoundException("Schedule pattern revision not found.");
            var original = id is Guid assignmentId ? await store.AssignmentAsync(company, assignmentId, ct)
                ?? throw new KeyNotFoundException("Schedule assignment not found.") : null;
            if (original is not null)
            {
                if (employments.Length != 1 || original.EmployeeId != employments[0].EmployeeId)
                    throw new ArgumentException("An existing assignment cannot change employment.");
                ShiftService.CheckVersion(original.RowVersion, input.RowVersion);
            }
            if ((!pattern.IsActive || !pattern.IsCurrent) && original?.PatternVersionId != pattern.Id)
                throw new ArgumentException("Select a current active schedule pattern.");
            var overlapping = await store.AssignmentsAsync(company, input.EmployeeIds, input.EffectiveFrom, input.EffectiveTo, ct);
            if (overlapping.Any(assignment => assignment.Id != id &&
                (input.EffectiveTo == null || assignment.EffectiveFrom <= input.EffectiveTo)))
                throw new InvalidOperationException("At least one selected employment already has an overlapping schedule assignment.");
            return employments.Select(employee =>
            {
                var row = original ?? new EmployeeScheduleAssignment { CompanyId = company, EmployeeId = employee.EmployeeId };
                row.Set(pattern.Id, input.CycleAnchorDate, input.EffectiveFrom, input.EffectiveTo);
                if (original is null) store.Add(row);
                return row;
            }).ToArray();
        }, ct);
        return saved.Select(Describe).ToArray();
    }

    public async Task<ScheduleDayView[]> MineAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.MyScheduleRead, false);
        return await calendar.ReadPublishedAsync(actor.CompanyId,
            actor.EmployeeId ?? throw new UnauthorizedAccessException("Link an active company employment to read your schedule."), from, to, ct);
    }

    public async Task<SchedulePublication> PublishAsync(SchedulePublishInput input, bool preview, CancellationToken ct)
    {
        var company = access.Require(preview ? SchedulingPermissions.SchedulesRead : SchedulingPermissions.SchedulesManage, !preview).CompanyId;
        PatternService.ValidateRange(input.From, input.To, 93);
        await RequireEmploymentsAsync(company, input.EmployeeIds, ct);
        if (preview) return await PrepareAsync(company, input, true, ct);
        var result = await store.WriteAsync(company, () => PrepareAsync(company, input, false, ct), ct);
        return result;
    }

    private async Task<SchedulePublication> PrepareAsync(Guid company, SchedulePublishInput input, bool preview, CancellationToken ct)
    {
        var (_, zone) = await ClockAsync(company, ct);
        var firstAdjacent = DateOnly.FromDayNumber(Math.Max(0, input.From.DayNumber - 1));
        var lastAdjacent = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, input.To.DayNumber + 1));
        var existing = (await store.PublishedAsync(company, input.EmployeeIds, firstAdjacent, lastAdjacent, ct))
            .ToDictionary(day => (day.EmployeeId, day.WorkDate));
        var assignments = await store.AssignmentsAsync(company, input.EmployeeIds, input.From, input.To, ct);
        var patterns = (await store.PatternRevisionsAsync(company, assignments.Select(row => row.PatternVersionId).Distinct().ToArray(), ct))
            .ToDictionary(row => row.Id);
        var shifts = await patternService.ResolveReferencesAsync(company, patterns.Values, ct);
        var days = new List<ScheduleDayView>();
        var additions = new List<EmployeeScheduleDay>();
        var errors = new List<string>();
        var roster = (await organization.EmploymentsAsync(company, input.From, input.EmployeeIds, ct)).ToDictionary(employee => employee.EmployeeId);
        var leaveDays = (await leave.DaysAsync(company, input.EmployeeIds, input.From, input.To, ct)).ToHashSet();
        foreach (var employee in input.EmployeeIds)
        {
            var employeeAssignments = assignments.Where(row => row.EmployeeId == employee).ToArray();
            foreach (var date in ScheduleDates.Range(input.From, input.To))
            {
                if (existing.TryGetValue((employee, date), out var published))
                {
                    days.Add(EmployeeScheduleCalendar.Describe(published, true));
                    continue;
                }
                if (leaveDays.Contains(new(employee, date)))
                    errors.Add($"{roster[employee].EmployeeNumber} has pending or approved leave on {date:yyyy-MM-dd}.");
                var assignment = employeeAssignments.SingleOrDefault(row => row.Covers(date));
                if (assignment is null)
                {
                    days.Add(EmployeeScheduleCalendar.Missing(employee, date));
                    errors.Add($"{roster[employee].EmployeeNumber} has no assignment on {date:yyyy-MM-dd}.");
                    continue;
                }
                var pattern = patterns[assignment.PatternVersionId];
                PatternPreviewDay plan;
                try { plan = PatternService.ResolveDay(pattern, date, assignment.CycleAnchorDate, shifts, zone); }
                catch (ArgumentException error)
                {
                    days.Add(EmployeeScheduleCalendar.Missing(employee, date));
                    errors.Add($"{roster[employee].EmployeeNumber}, {date:yyyy-MM-dd}: {error.Message}");
                    continue;
                }
                var definition = pattern.Days.Single(day => day.DayNumber == plan.CycleDay);
                var day = new EmployeeScheduleDay { CompanyId = company, EmployeeId = employee, WorkDate = date, PatternVersionId = pattern.Id,
                    ShiftRevisionId = definition.ShiftRevisionId, ShiftName = plan.ShiftName, TimeZoneId = zone.Id,
                    StartsAt = plan.Shift?.Interval.Start, EndsAt = plan.Shift?.Interval.End, ExpectedMinutes = plan.Shift?.ExpectedMinutes ?? 0,
                    BreaksJson = JsonSerializer.Serialize(plan.Shift?.Breaks ?? []) };
                additions.Add(day);
                days.Add(EmployeeScheduleCalendar.Describe(day, !preview));
            }
        }
        foreach (var group in existing.Values.Concat(additions).Where(day => day.StartsAt.HasValue).GroupBy(day => day.EmployeeId))
        {
            EmployeeScheduleDay? longest = null;
            foreach (var day in group.OrderBy(item => item.StartsAt))
            {
                if (longest is not null && day.StartsAt < longest.EndsAt)
                    errors.Add($"{roster[group.Key].EmployeeNumber} has overlapping shifts on {longest.WorkDate:yyyy-MM-dd} and {day.WorkDate:yyyy-MM-dd}.");
                if (longest is null || day.EndsAt > longest.EndsAt) longest = day;
            }
        }
        if (!preview && errors.Count > 0) throw new InvalidOperationException(errors[0]);
        if (!preview) foreach (var day in additions) store.Add(day);
        return new(days.ToArray(), errors.ToArray(), preview ? 0 : additions.Count);
    }

    private async Task<(DateOnly Today, TimeZoneInfo Zone)> ClockAsync(Guid company, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(company, ct));
        return (DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime), zone);
    }

    private async Task<LeaveOrganizationEmployment[]> RequireEmploymentsAsync(Guid company, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length is < 1 or > 100 || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Select 1 to 100 distinct company employments.");
        var (today, _) = await ClockAsync(company, ct);
        var rows = await organization.EmploymentsAsync(company, today, ids, ct);
        if (rows.Length != ids.Length || rows.Any(row => !row.IsEligible))
            throw new ArgumentException("At least one employment is unavailable in this company.");
        return rows;
    }

    private static EmployeeScheduleChoice Choice(LeaveOrganizationEmployment row) =>
        new(row.EmployeeId, row.Name, row.EmployeeNumber, row.DepartmentId);

    private static AssignmentDetails Describe(EmployeeScheduleAssignment row) =>
        new(row.Id, row.EmployeeId, row.PatternVersionId, row.CycleAnchorDate, row.EffectiveFrom, row.EffectiveTo, row.RowVersion);
}

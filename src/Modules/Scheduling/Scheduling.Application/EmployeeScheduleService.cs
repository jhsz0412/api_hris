using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed class EmployeeScheduleService(ISchedulingAccess access, ISchedulingStore store, PatternService patternService,
    IEmployeeScheduleCalendar calendar, ILeaveOrganizationDirectory organization, IApprovalOrganizationDirectory departments,
    IScheduleChangeLeaveCheck leave, IScheduleOvertimeCheck overtime, TimeProvider clock)
{
    private const string OverlapMessage = "At least one selected employment already has an overlapping schedule assignment.";

    public async Task<ScheduleAdminOptions> OptionsAsync(CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        var (today, _) = await ClockAsync(company, ct);
        var roster = await organization.EmploymentsAsync(company, today, null, ct);
        var groups = await departments.DepartmentsAsync(company, null, ct);
        var patterns = await store.PatternsAsync(company, ct);
        var shifts = await store.ShiftsAsync(company, ct);
        return new(roster.Select(Choice).ToArray(), groups.Select(group => new ScheduleDepartment(group.Id, group.Name)).ToArray(),
            patterns.Where(pattern => pattern.IsActive && !pattern.IsGenerated)
                .Select(pattern => new SchedulePatternChoice(pattern.Id, pattern.Name, pattern.Version, pattern.CycleLength, (int)pattern.Kind)).ToArray(),
            today, shifts.Where(shift => shift.IsActive).Select(ShiftService.Describe).ToArray());
    }

    public async Task<EmployeeScheduleChoice[]> PreviewTargetsAsync(AssignmentTargetInput input, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        if (input.EmployeeIds is { Length: > 0 })
        {
            if (input.DepartmentId is not null || !string.IsNullOrWhiteSpace(input.Search))
                throw new ArgumentException("Use employees or a department/search filter for target preview.");
            return (await RequireEmploymentsAsync(company, input.EmployeeIds, ct)).Select(Choice).ToArray();
        }
        if (input.DepartmentId is Guid department &&
            (await departments.DepartmentsAsync(company, [department], ct)).Length != 1)
            throw new KeyNotFoundException("Department not found.");
        var (today, _) = await ClockAsync(company, ct);
        var roster = await organization.EmploymentsAsync(company, today, null, ct);
        IEnumerable<LeaveOrganizationEmployment> filtered = roster;
        if (input.DepartmentId is Guid departmentId)
            filtered = filtered.Where(employee => employee.DepartmentId == departmentId);
        if (!string.IsNullOrWhiteSpace(input.Search))
        {
            var term = input.Search.Trim();
            filtered = filtered.Where(employee => employee.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                employee.EmployeeNumber.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        return filtered.Select(Choice).ToArray();
    }

    public async Task<AssignmentDetails[]> AssignmentsAsync(Guid employee, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        return (await store.AssignmentsAsync(company, [employee], null, null, ct)).Select(Describe).ToArray();
    }

    public async Task<ScheduleAssignmentPreview> PreviewAssignmentAsync(ScheduleAssignmentInput input, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        ValidateEmployeeIds(input.EmployeeIds);
        EmployeeScheduleAssignment? original = null;
        if (input.AssignmentId is Guid assignmentId && assignmentId != Guid.Empty)
        {
            original = await store.AssignmentAsync(company, assignmentId, ct)
                ?? throw new KeyNotFoundException("Schedule assignment not found.");
            if (input.EmployeeIds.Length != 1 || input.EmployeeIds[0] != original.EmployeeId)
                throw new ArgumentException("An existing assignment cannot change employment.");
        }
        var evaluation = await EvaluateAssignmentAsync(company, input, original, false, ct);
        return evaluation.Preview;
    }

    public async Task<AssignmentDetails[]> SaveAsync(Guid? id, ScheduleAssignmentInput input, CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.SchedulesManage, true);
        var company = actor.CompanyId;
        ValidateEmployeeIds(input.EmployeeIds);
        var fingerprint = FingerprintAssignment(id, input);
        var saved = await store.WriteAsync(company, async () =>
        {
            if (input.OperationId is Guid operationId && operationId != Guid.Empty)
            {
                var operation = await store.OperationAsync(company, operationId, ct);
                if (operation is not null)
                {
                    if (operation.Kind != "assignment" || operation.Fingerprint != fingerprint)
                        throw new InvalidOperationException("This operation key was already used with different assignment details.");
                    var resultIds = JsonSerializer.Deserialize<Guid[]>(operation.ResultJson) ?? [];
                    var previous = new List<EmployeeScheduleAssignment>();
                    foreach (var resultId in resultIds)
                    {
                        var row = await store.AssignmentAsync(company, resultId, ct);
                        if (row is not null) previous.Add(row);
                    }
                    if (previous.Count != resultIds.Length)
                        throw new InvalidOperationException("The original assignment result is no longer available.");
                    return previous.ToArray();
                }
            }
            var original = id is Guid assignmentId ? await store.AssignmentAsync(company, assignmentId, ct)
                ?? throw new KeyNotFoundException("Schedule assignment not found.") : null;
            if (original is not null)
            {
                if (input.EmployeeIds.Length != 1 || original.EmployeeId != input.EmployeeIds[0])
                    throw new ArgumentException("An existing assignment cannot change employment.");
                ShiftService.CheckVersion(original.RowVersion, input.RowVersion);
            }
            var evaluation = await EvaluateAssignmentAsync(company, input, original, true, ct);
            var blocking = evaluation.Preview.Conflicts.Where(conflict =>
                conflict.Type == ScheduleAssignmentConflictType.DuplicateAssignment || !conflict.CanReplace).ToArray();
            if (blocking.Length > 0) throw new InvalidOperationException(blocking[0].Message);
            if (!evaluation.Setup.ReplaceConflicts && evaluation.Preview.Conflicts.Length > 0)
            {
                if (evaluation.Preview.Conflicts.Any(conflict =>
                    conflict.Type is ScheduleAssignmentConflictType.OverlappingAssignment or ScheduleAssignmentConflictType.DuplicateAssignment))
                    throw new InvalidOperationException(OverlapMessage);
                throw new InvalidOperationException(evaluation.Preview.Conflicts[0].Message);
            }
            var setup = evaluation.Setup;
            if (setup.ReplaceConflicts)
            {
                foreach (var existing in evaluation.ExistingAssignments)
                {
                    if (existing.Id == original?.Id) continue;
                    if (!Overlaps(existing.EffectiveFrom, existing.EffectiveTo, setup.EffectiveFrom, setup.EffectiveTo)) continue;
                    if (existing.EffectiveFrom >= setup.EffectiveFrom)
                    {
                        store.Remove(existing);
                    }
                    else
                    {
                        existing.TrimEnd(setup.EffectiveFrom.AddDays(-1));
                    }
                }
            }
            var rows = new List<EmployeeScheduleAssignment>();
            if (setup.IsNewPattern) store.Add(setup.Pattern);
            if (original is null)
            {
                foreach (var employeeId in setup.EmployeeIds)
                {
                    var row = new EmployeeScheduleAssignment { CompanyId = company, EmployeeId = employeeId };
                    row.Set(setup.Pattern.Id, setup.CycleAnchorDate, setup.EffectiveFrom, setup.EffectiveTo, setup.Name,
                        setup.Type, setup.ShiftRevisionId, setup.WorkingDays, setup.RotationStartPosition, setup.Remarks);
                    store.Add(row);
                    rows.Add(row);
                }
            }
            else
            {
                original.Set(setup.Pattern.Id, setup.CycleAnchorDate, setup.EffectiveFrom, setup.EffectiveTo, setup.Name,
                    setup.Type, setup.ShiftRevisionId, setup.WorkingDays, setup.RotationStartPosition, setup.Remarks);
                rows.Add(original);
            }
            if (input.OperationId is Guid opId && opId != Guid.Empty)
            {
                store.Add(new SchedulingOperation
                {
                    CompanyId = company, OperationId = opId, Kind = "assignment", Fingerprint = fingerprint,
                    ResultJson = JsonSerializer.Serialize(rows.Select(row => row.Id).ToArray())
                });
            }
            return rows.ToArray();
        }, ct);
        return saved.Select(Describe).ToArray();
    }

    public async Task<ScheduleDayView[]> MineAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.MyScheduleRead, false);
        return await calendar.ReadPublishedAsync(actor.CompanyId,
            actor.EmployeeId ?? throw new UnauthorizedAccessException("Link an active company employment to read your schedule."), from, to, ct);
    }

    public async Task<ScheduleDayView[]> PublicationHistoryAsync(Guid employeeId, DateOnly workDate, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.SchedulesRead, false).CompanyId;
        var rows = await store.PublishedHistoryAsync(company, employeeId, workDate, ct);
        var shiftIds = rows.Select(row => row.ShiftRevisionId).OfType<Guid>().Distinct().ToArray();
        var shifts = shiftIds.Length == 0 ? [] :
            (await store.ShiftRevisionsAsync(company, shiftIds, ct)).ToDictionary(shift => shift.Id);
        return rows.Select(row => EmployeeScheduleCalendar.Describe(row, true,
            row.ShiftRevisionId is Guid shiftId ? shifts.GetValueOrDefault(shiftId) : null)
            with { IsCurrent = row.IsCurrent }).ToArray();
    }

    public async Task<SchedulePublication> PublishAsync(SchedulePublishInput input, bool preview, CancellationToken ct)
    {
        var company = access.Require(preview ? SchedulingPermissions.SchedulesRead : SchedulingPermissions.SchedulesManage, !preview).CompanyId;
        PatternService.ValidateRange(input.From, input.To, 93);
        await RequireEmploymentsAsync(company, input.EmployeeIds, ct);
        if (preview) return await PrepareAsync(company, input, true, ct);
        var fingerprint = FingerprintPublication(input);
        return await store.WriteAsync(company, async () =>
        {
            if (input.OperationId is Guid operationId && operationId != Guid.Empty)
            {
                var operation = await store.OperationAsync(company, operationId, ct);
                if (operation is not null)
                {
                    if (operation.Kind != "publication" || operation.Fingerprint != fingerprint)
                        throw new InvalidOperationException("This operation key was already used with different publication details.");
                    return await PrepareAsync(company, input with { ReplaceConflicts = false }, true, ct);
                }
            }
            var result = await PrepareAsync(company, input, false, ct);
            if (input.OperationId is Guid opId && opId != Guid.Empty)
            {
                store.Add(new SchedulingOperation
                {
                    CompanyId = company, OperationId = opId, Kind = "publication", Fingerprint = fingerprint,
                    ResultJson = result.Created.ToString(CultureInfo.InvariantCulture)
                });
            }
            return result;
        }, ct);
    }

    private async Task<SchedulePublication> PrepareAsync(Guid company, SchedulePublishInput input, bool preview, CancellationToken ct)
    {
        var (today, zone) = await ClockAsync(company, ct);
        var firstAdjacent = DateOnly.FromDayNumber(Math.Max(0, input.From.DayNumber - 1));
        var lastAdjacent = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, input.To.DayNumber + 1));
        var published = await store.PublishedAsync(company, input.EmployeeIds, firstAdjacent, lastAdjacent, ct);
        var inRange = published.Where(day => day.WorkDate >= input.From && day.WorkDate <= input.To)
            .GroupBy(day => (day.EmployeeId, day.WorkDate)).ToDictionary(group => group.Key, group => group.First());
        var replaceable = input.ReplaceConflicts
            ? inRange.Where(pair => pair.Value.WorkDate >= today).ToDictionary(pair => pair.Key, pair => pair.Value)
            : [];
        var preserved = published.Where(day => !replaceable.ContainsKey((day.EmployeeId, day.WorkDate))).ToList();
        var preservedByDate = preserved.GroupBy(day => (day.EmployeeId, day.WorkDate))
            .ToDictionary(group => group.Key, group => group.First());
        var trackedToRetire = new Dictionary<(Guid EmployeeId, DateOnly WorkDate), EmployeeScheduleDay>();
        if (!preview && input.ReplaceConflicts)
        {
            foreach (var day in await store.PublishedForUpdateAsync(company, input.EmployeeIds, input.From, input.To, ct))
                if (day.WorkDate >= today) trackedToRetire[(day.EmployeeId, day.WorkDate)] = day;
        }
        var assignments = await store.AssignmentsAsync(company, input.EmployeeIds, input.From, input.To, ct);
        var patterns = (await store.PatternRevisionsAsync(company, assignments.Select(row => row.PatternVersionId).Distinct().ToArray(), ct))
            .ToDictionary(row => row.Id);
        var shifts = await patternService.ResolveReferencesAsync(company, patterns.Values, ct);
        var shiftLookup = new Dictionary<Guid, ShiftDefinition>(shifts);
        var preservedShiftIds = published.Select(day => day.ShiftRevisionId).OfType<Guid>()
            .Where(id => !shiftLookup.ContainsKey(id)).Distinct().ToArray();
        if (preservedShiftIds.Length > 0)
        {
            foreach (var shift in await store.ShiftRevisionsAsync(company, preservedShiftIds, ct))
                shiftLookup[shift.Id] = shift;
        }
        var days = new List<ScheduleDayView>();
        var additions = new List<EmployeeScheduleDay>();
        var replacedKeys = new HashSet<(Guid EmployeeId, DateOnly WorkDate)>();
        var errors = new List<string>();
        var holidays = (await store.HolidaysAsync(company, input.From, input.To, ct)).ToDictionary(row => row.Date);
        ScheduleDayView View(EmployeeScheduleDay day, bool isPublished, ShiftDefinition? shift) =>
            EmployeeScheduleCalendar.ApplyHoliday(EmployeeScheduleCalendar.Describe(day, isPublished, shift),
                holidays.GetValueOrDefault(day.WorkDate), day.HolidayWorkAuthorized);
        var roster = (await organization.EmploymentsAsync(company, input.From, input.EmployeeIds, ct)).ToDictionary(employee => employee.EmployeeId);
        var leaveRows = await leave.DaysAsync(company, input.EmployeeIds, input.From, input.To, ct);
        var leaveByKey = leaveRows.GroupBy(row => (row.EmployeeId, row.Date))
            .ToDictionary(group => group.Key, group => group.ToArray());
        var overtimeRows = await overtime.OpenAsync(company, input.EmployeeIds, input.From, input.To, ct);
        var overtimeByKey = overtimeRows.GroupBy(row => (row.EmployeeId, row.WorkDate))
            .ToDictionary(group => group.Key, group => group.ToArray());
        var reconciliation = new Dictionary<(string Type, Guid RecordId, Guid EmployeeId, DateOnly Date), ScheduleReconciliationItem>();
        void AddLeaveReconciliation(Guid employeeId, DateOnly date)
        {
            if (!leaveByKey.TryGetValue((employeeId, date), out var rows)) return;
            foreach (var row in rows)
            {
                var recordId = row.ApplicationId ?? Guid.Empty;
                var key = ("Leave", recordId, employeeId, date);
                if (reconciliation.ContainsKey(key)) continue;
                var status = string.IsNullOrWhiteSpace(row.Status) ? "Pending or approved" : row.Status!;
                var statusText = string.IsNullOrWhiteSpace(row.Status) ? "pending or approved" : row.Status!.ToLowerInvariant();
                reconciliation[key] = new ScheduleReconciliationItem("Leave", recordId, employeeId, date, status,
                    $"{roster[employeeId].EmployeeNumber} has {statusText} leave on {date:yyyy-MM-dd} that requires reconciliation.",
                    row.StartDate, row.EndDate);
            }
        }
        void AddOvertimeReconciliation(Guid employeeId, DateOnly date)
        {
            if (!overtimeByKey.TryGetValue((employeeId, date), out var rows)) return;
            foreach (var row in rows)
            {
                var key = ("Overtime", row.RequestId, employeeId, date);
                if (reconciliation.ContainsKey(key)) continue;
                var status = string.IsNullOrWhiteSpace(row.State) ? "Open" : row.State!;
                var start = TimeZoneInfo.ConvertTime(row.StartsAt, zone).ToString("HH:mm", CultureInfo.InvariantCulture);
                var end = TimeZoneInfo.ConvertTime(row.EndsAt, zone).ToString("HH:mm", CultureInfo.InvariantCulture);
                reconciliation[key] = new ScheduleReconciliationItem("Overtime", row.RequestId, employeeId, date, status,
                    $"{roster[employeeId].EmployeeNumber} has a {status.ToLowerInvariant()} overtime request on {date:yyyy-MM-dd} from {start} to {end} that requires reconciliation.",
                    date, date);
            }
        }
        foreach (var employee in input.EmployeeIds)
        {
            var employeeAssignments = assignments.Where(row => row.EmployeeId == employee).ToArray();
            foreach (var date in ScheduleDates.Range(input.From, input.To))
            {
                var key = (employee, date);
                if (preservedByDate.TryGetValue(key, out var preservedDay))
                {
                    var preservedShift = preservedDay.ShiftRevisionId is Guid preservedShiftId
                        ? shiftLookup.GetValueOrDefault(preservedShiftId) : null;
                    days.Add(View(preservedDay, true, preservedShift));
                    continue;
                }
                var assignment = employeeAssignments.SingleOrDefault(row => row.Covers(date));
                if (assignment is null)
                {
                    if (inRange.TryGetValue(key, out var originalDay))
                    {
                        var originalShift = originalDay.ShiftRevisionId is Guid originalShiftId
                            ? shiftLookup.GetValueOrDefault(originalShiftId) : null;
                        days.Add(View(originalDay, true, originalShift));
                    }
                    else days.Add(EmployeeScheduleCalendar.Missing(employee, date));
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
                var revision = inRange.TryGetValue(key, out var replacingDay) ? replacingDay.Revision + 1 : 1;
                if (inRange.ContainsKey(key)) replacedKeys.Add(key);
                var day = new EmployeeScheduleDay
                {
                    CompanyId = company, EmployeeId = employee, WorkDate = date, PatternVersionId = pattern.Id,
                    ShiftRevisionId = definition.ShiftRevisionId, ShiftName = plan.ShiftName, TimeZoneId = zone.Id,
                    Revision = revision, StartsAt = plan.Shift?.Interval.Start, EndsAt = plan.Shift?.Interval.End,
                    ExpectedMinutes = plan.Shift?.ExpectedMinutes ?? 0,
                    BreaksJson = JsonSerializer.Serialize(plan.Shift?.Breaks ?? [])
                };
                if (plan.Shift is not null || replacingDay?.StartsAt is not null)
                {
                    AddLeaveReconciliation(employee, date);
                }
                AddOvertimeReconciliation(employee, date);
                additions.Add(day);
                var definitionShift = definition.ShiftRevisionId is Guid definitionShiftId
                    ? shifts.GetValueOrDefault(definitionShiftId) : null;
                days.Add(View(day, !preview, definitionShift));
            }
        }
        foreach (var group in preserved.Concat(additions).Where(day => day.StartsAt.HasValue).GroupBy(day => day.EmployeeId))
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
        var reconciliationItems = reconciliation.Values.ToArray();
        if (!preview && reconciliationItems.Length > 0 && !input.AcknowledgeReconciliation)
            throw new InvalidOperationException(
                $"Publication affects {reconciliationItems.Length} existing leave or overtime record(s). Review the affected records and acknowledge reconciliation before publishing.");
        if (!preview)
        {
            foreach (var key in replacedKeys)
                if (trackedToRetire.TryGetValue(key, out var tracked)) tracked.Retire();
            foreach (var day in additions) store.Add(day);
        }
        return new(days.ToArray(), errors.ToArray(), preview ? 0 : additions.Count, reconciliationItems,
            reconciliationItems.Length > 0);
    }

    private async Task<AssignmentEvaluation> EvaluateAssignmentAsync(Guid company, ScheduleAssignmentInput input,
        EmployeeScheduleAssignment? original, bool forSave, CancellationToken ct)
    {
        var setup = await BuildSetupAsync(company, input, original, ct);
        var employments = await RequireEmploymentsForRangeAsync(company, setup.EmployeeIds, setup.EffectiveFrom, setup.EffectiveTo, ct);
        var roster = employments.ToDictionary(employee => employee.EmployeeId);
        var (today, zone) = await ClockAsync(company, ct);
        var horizonEnd = setup.EffectiveTo ?? DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, setup.EffectiveFrom.DayNumber + 92));
        var shifts = await patternService.ResolveReferencesAsync(company, [setup.Pattern], ct);
        var existingAssignments = forSave
            ? await store.AssignmentsForUpdateAsync(company, setup.EmployeeIds, setup.EffectiveFrom, setup.EffectiveTo, ct)
            : await store.AssignmentsAsync(company, setup.EmployeeIds, setup.EffectiveFrom, setup.EffectiveTo, ct);
        var firstAdjacent = DateOnly.FromDayNumber(Math.Max(0, setup.EffectiveFrom.DayNumber - 1));
        var lastAdjacent = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, horizonEnd.DayNumber + 1));
        var published = await store.PublishedAsync(company, setup.EmployeeIds, firstAdjacent, lastAdjacent, ct);
        var leaveByKey = (await leave.DaysAsync(company, setup.EmployeeIds, setup.EffectiveFrom, horizonEnd, ct))
            .GroupBy(row => (row.EmployeeId, row.Date))
            .ToDictionary(group => group.Key, group => group.ToArray());
        var overtimeRows = await overtime.OpenAsync(company, setup.EmployeeIds, setup.EffectiveFrom, horizonEnd, ct);
        var conflicts = new List<ScheduleAssignmentConflict>();
        var reconciliation = new List<ScheduleReconciliationItem>();
        var previewDays = new List<AssignmentPreviewDay>();

        foreach (var existing in existingAssignments)
        {
            if (existing.Id == original?.Id) continue;
            if (!Overlaps(existing.EffectiveFrom, existing.EffectiveTo, setup.EffectiveFrom, setup.EffectiveTo)) continue;
            var isDuplicate = SameAssignment(existing, setup);
            var employeeNumber = roster[existing.EmployeeId].EmployeeNumber;
            if (isDuplicate)
            {
                conflicts.Add(new(ScheduleAssignmentConflictType.DuplicateAssignment, existing.EmployeeId, setup.EffectiveFrom,
                    OverlapMessage, existing.Id, false));
                continue;
            }
            var replaceable = setup.EffectiveFrom >= today;
            conflicts.Add(new(replaceable ? ScheduleAssignmentConflictType.OverlappingAssignment : ScheduleAssignmentConflictType.HistoricalScheduleConflict,
                existing.EmployeeId, existing.EffectiveFrom,
                $"{employeeNumber} already has an overlapping schedule assignment from {existing.EffectiveFrom:yyyy-MM-dd} to {(existing.EffectiveTo is DateOnly end ? end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "ongoing")}.",
                existing.Id, replaceable));
        }

        foreach (var day in published)
        {
            if (day.WorkDate < setup.EffectiveFrom || day.WorkDate > horizonEnd) continue;
            var replaceable = day.WorkDate >= today;
            conflicts.Add(new(replaceable ? ScheduleAssignmentConflictType.PublishedScheduleConflict : ScheduleAssignmentConflictType.HistoricalScheduleConflict,
                day.EmployeeId, day.WorkDate,
                replaceable
                    ? $"{roster[day.EmployeeId].EmployeeNumber} already has a published schedule on {day.WorkDate:yyyy-MM-dd}; explicit replacement is required."
                    : $"{roster[day.EmployeeId].EmployeeNumber} has a historical published schedule on {day.WorkDate:yyyy-MM-dd} that cannot be replaced.",
                day.Id, replaceable));
        }

        foreach (var employeeId in setup.EmployeeIds)
        {
            foreach (var date in ScheduleDates.Range(setup.EffectiveFrom, horizonEnd))
            {
                try
                {
                    var plan = PatternService.ResolveDay(setup.Pattern, date, setup.CycleAnchorDate, shifts, zone);
                    var isRest = plan.IsRest || plan.Shift is null;
                    var definition = setup.Pattern.Days.Single(day => day.DayNumber == plan.CycleDay);
                    var definitionShift = definition.ShiftRevisionId is Guid shiftRevisionId
                        ? shifts.GetValueOrDefault(shiftRevisionId) : null;
                    var resolved = plan.Shift;
                    var overnight = resolved is not null &&
                        (resolved.Interval.End.Date > resolved.Interval.Start.Date ||
                         definitionShift?.EndDayOffset > 0 || definitionShift?.Segments.Any(segment => segment.EndMinute > 1440) == true);
                    previewDays.Add(new(employeeId, date, isRest, plan.ShiftName, definition.ShiftRevisionId,
                        resolved?.Interval.Start, resolved?.Interval.End, resolved?.ExpectedMinutes ?? 0, zone.Id,
                        plan.LineName, plan.Location, plan.IsTimeOverridden, resolved?.Breaks.ToArray() ?? [],
                        EmployeeScheduleCalendar.WorkingIntervals(resolved?.Interval.Start, resolved?.Interval.End,
                            resolved?.Breaks.ToArray() ?? []),
                        definitionShift?.Code, definitionShift?.ShiftType, definitionShift?.SchedulingMode,
                        definitionShift?.Version, overnight, resolved?.Flexible, resolved?.GracePeriod,
                        resolved?.NightDifferentialWindows?.ToArray() ?? []));
                }
                catch (ArgumentException error)
                {
                    previewDays.Add(new(employeeId, date, true, null, null, null, null, 0, zone.Id));
                    conflicts.Add(new(ScheduleAssignmentConflictType.ResolutionError, employeeId, date,
                        $"{roster[employeeId].EmployeeNumber}, {date:yyyy-MM-dd}: {error.Message}", null, false));
                }
            }
        }

        foreach (var day in previewDays.Where(day => !day.IsRest && day.StartsAt.HasValue))
        {
            if (!leaveByKey.TryGetValue((day.EmployeeId, day.WorkDate), out var leaveRows)) continue;
            var first = leaveRows[0];
            var firstStatus = string.IsNullOrWhiteSpace(first.Status) ? "pending or approved" : first.Status!.ToLowerInvariant();
            var message = $"{roster[day.EmployeeId].EmployeeNumber} has {firstStatus} leave on {day.WorkDate:yyyy-MM-dd}.";
            conflicts.Add(new(ScheduleAssignmentConflictType.ApprovedLeave, day.EmployeeId, day.WorkDate,
                message, first.ApplicationId, true));
            foreach (var row in leaveRows)
            {
                var status = string.IsNullOrWhiteSpace(row.Status) ? "Pending or approved" : row.Status!;
                reconciliation.Add(new ScheduleReconciliationItem("Leave", row.ApplicationId ?? Guid.Empty,
                    day.EmployeeId, day.WorkDate, status,
                    $"{message.TrimEnd('.')} Review the affected leave record before acknowledgment.", row.StartDate, row.EndDate));
            }
        }
        foreach (var request in overtimeRows)
        {
            if (!previewDays.Any(day => day.EmployeeId == request.EmployeeId && day.WorkDate == request.WorkDate)) continue;
            var status = string.IsNullOrWhiteSpace(request.State) ? "Open" : request.State!;
            var message = $"{roster[request.EmployeeId].EmployeeNumber} has an existing overtime request on {request.WorkDate:yyyy-MM-dd} that requires reconciliation.";
            conflicts.Add(new(ScheduleAssignmentConflictType.ExistingOvertime, request.EmployeeId, request.WorkDate,
                message, request.RequestId, true));
            reconciliation.Add(new ScheduleReconciliationItem("Overtime", request.RequestId, request.EmployeeId,
                request.WorkDate, status, message, request.WorkDate, request.WorkDate));
        }

        var intervals = new List<ScheduleInterval>();
        foreach (var day in previewDays.Where(day => day.StartsAt.HasValue && day.EndsAt.HasValue))
            intervals.Add(new(day.EmployeeId, day.WorkDate, day.StartsAt!.Value, day.EndsAt!.Value, true, false));
        foreach (var day in published)
        {
            if (!day.StartsAt.HasValue || !day.EndsAt.HasValue) continue;
            if (day.WorkDate < setup.EffectiveFrom || day.WorkDate > horizonEnd) continue;
            if (setup.ReplaceConflicts && day.WorkDate >= today) continue;
            var replaceable = day.WorkDate >= today;
            intervals.Add(new(day.EmployeeId, day.WorkDate, day.StartsAt.Value, day.EndsAt.Value, false, replaceable));
        }
        foreach (var group in intervals.GroupBy(item => item.EmployeeId))
        {
            ScheduleInterval? longest = null;
            foreach (var interval in group.OrderBy(item => item.Start))
            {
                if (longest is not null && interval.Start < longest.End)
                {
                    var canReplace = !(longest.Planned && interval.Planned) && (longest.Replaceable || interval.Replaceable);
                    conflicts.Add(new(ScheduleAssignmentConflictType.OvernightConflict, group.Key, interval.Date,
                        $"{roster[group.Key].EmployeeNumber} has overlapping shifts on {longest.Date:yyyy-MM-dd} and {interval.Date:yyyy-MM-dd}.",
                        null, canReplace));
                }
                if (longest is null || interval.End > longest.End) longest = interval;
            }
        }

        var hard = conflicts.Any(conflict => conflict.Type == ScheduleAssignmentConflictType.DuplicateAssignment || !conflict.CanReplace);
        var preview = new ScheduleAssignmentPreview(setup.EffectiveFrom, setup.EffectiveTo,
            setup.EffectiveTo is DateOnly effectiveTo ? effectiveTo.DayNumber - setup.EffectiveFrom.DayNumber + 1 : null,
            previewDays.Count(day => !day.IsRest), previewDays.Count(day => day.IsRest),
            previewDays.Sum(day => day.ExpectedMinutes), previewDays.ToArray(), conflicts.ToArray(),
            !hard && (conflicts.Count == 0 || setup.ReplaceConflicts),
            conflicts.Any(conflict => conflict.Type is ScheduleAssignmentConflictType.OverlappingAssignment
                or ScheduleAssignmentConflictType.PublishedScheduleConflict ||
                conflict.Type == ScheduleAssignmentConflictType.OvernightConflict && conflict.CanReplace),
            conflicts.Any(conflict => conflict.Type is ScheduleAssignmentConflictType.ApprovedLeave or ScheduleAssignmentConflictType.ExistingOvertime),
            reconciliation.ToArray(), reconciliation.Count > 0);
        return new(setup, preview, existingAssignments);
    }

    private async Task<AssignmentSetup> BuildSetupAsync(Guid company, ScheduleAssignmentInput input,
        EmployeeScheduleAssignment? original, CancellationToken ct)
    {
        if (input.EffectiveFrom == default) throw new ArgumentException("Select an effective from date.");
        if (input.EffectiveTo is DateOnly end && end < input.EffectiveFrom)
            throw new ArgumentException("Effective through must be on or after effective from.");
        var type = input.AssignmentType == 0 ? ScheduleAssignmentType.Template : input.AssignmentType;
        if (!Enum.IsDefined(type)) throw new ArgumentException("Select a valid assignment type.");
        if (!string.IsNullOrWhiteSpace(input.Name) && input.Name.Trim().Length > 150)
            throw new ArgumentException("Enter an assignment name of up to 150 characters.");
        if (!string.IsNullOrWhiteSpace(input.Remarks) && input.Remarks.Trim().Length > 1000)
            throw new ArgumentException("Enter remarks of up to 1000 characters.");
        if (type == ScheduleAssignmentType.Template)
        {
            var templateId = input.TemplateRevisionId is Guid template && template != Guid.Empty
                ? template : input.PatternVersionId;
            if (input.TemplateRevisionId is Guid explicitTemplate && explicitTemplate != Guid.Empty &&
                input.PatternVersionId != Guid.Empty && input.PatternVersionId != explicitTemplate)
                throw new ArgumentException("Provide one work schedule template revision.");
            if (templateId == Guid.Empty) throw new ArgumentException("Select a work schedule template for a Template assignment.");
            if (input.ShiftRevisionId is Guid shift && shift != Guid.Empty)
                throw new ArgumentException("Template assignments use a work schedule template, not a work shift.");
            if (input.WorkingDays is { Length: > 0 })
                throw new ArgumentException("Working-day rules apply only to Range assignments.");
            var pattern = (await store.PatternRevisionsAsync(company, [templateId], ct)).SingleOrDefault()
                ?? throw new KeyNotFoundException("Schedule pattern revision not found.");
            if ((!pattern.IsActive || !pattern.IsCurrent || pattern.IsGenerated) && original?.PatternVersionId != pattern.Id)
                throw new ArgumentException("Select a current active schedule pattern.");
            DateOnly anchor;
            int rotation;
            if (input.RotationStartPosition is int position)
            {
                if (position < 1 || position > pattern.CycleLength)
                    throw new ArgumentException($"Select a rotation start position from 1 to {pattern.CycleLength}.");
                rotation = position;
                anchor = input.EffectiveFrom.AddDays(-(position - 1));
            }
            else
            {
                if (input.CycleAnchorDate == default)
                    throw new ArgumentException("Select a cycle anchor date or rotation start position.");
                anchor = input.CycleAnchorDate;
                rotation = pattern.CycleDay(input.EffectiveFrom, anchor);
            }
            var name = string.IsNullOrWhiteSpace(input.Name) ? $"{pattern.Name} · {input.EffectiveFrom:yyyy-MM-dd}" : input.Name.Trim();
            return new(input.EmployeeIds, type, pattern, false, null, null, rotation, input.EffectiveFrom,
                input.EffectiveTo, anchor, name, TrimRemarks(input.Remarks), input.ReplaceConflicts, input.OperationId);
        }
        if (input.ShiftRevisionId is not Guid shiftId || shiftId == Guid.Empty)
            throw new ArgumentException("Select a work shift for a Range assignment.");
        if (input.PatternVersionId != Guid.Empty || input.TemplateRevisionId is Guid rangeTemplate && rangeTemplate != Guid.Empty)
            throw new ArgumentException("Range assignments select a work shift, not a work schedule template.");
        var shiftRevision = (await store.ShiftRevisionsAsync(company, [shiftId], ct)).SingleOrDefault()
            ?? throw new KeyNotFoundException("Shift revision not found.");
        if ((!shiftRevision.IsActive || !shiftRevision.IsCurrent) && original?.ShiftRevisionId != shiftRevision.Id)
            throw new ArgumentException("Select a current active work shift.");
        int[] workingDays;
        if (input.WorkingDays is null)
            workingDays = [1, 2, 3, 4, 5, 6, 7];
        else
        {
            workingDays = input.WorkingDays.Distinct().OrderBy(day => day).ToArray();
            if (workingDays.Length == 0 || workingDays.Any(day => day is < 1 or > 7))
                throw new ArgumentException("Select at least one working day from Monday to Sunday.");
        }
        var monday = input.EffectiveFrom.AddDays(-(((int)input.EffectiveFrom.DayOfWeek + 6) % 7));
        var workingSet = workingDays.ToHashSet();
        var days = Enumerable.Range(1, 7).Select(day => new PatternDayInput(day,
            workingSet.Contains(day) ? shiftRevision.Id : null, !workingSet.Contains(day))).ToArray();
        var code = "RNG-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var rangePattern = SchedulePattern.Create(company, Guid.NewGuid(), 1, code,
            Truncate($"{shiftRevision.Name} range", 100), SchedulePatternKind.Weekly, 7, false, days,
            "System-generated work shift range.", new Dictionary<Guid, ShiftDefinition> { [shiftRevision.Id] = shiftRevision }, true);
        var rangeName = string.IsNullOrWhiteSpace(input.Name) ? $"{shiftRevision.Name} · {input.EffectiveFrom:yyyy-MM-dd}" : input.Name.Trim();
        return new(input.EmployeeIds, type, rangePattern, true, shiftRevision.Id, workingDays, null, input.EffectiveFrom,
            input.EffectiveTo, monday, rangeName, TrimRemarks(input.Remarks), input.ReplaceConflicts, input.OperationId);
    }

    private async Task<(DateOnly Today, TimeZoneInfo Zone)> ClockAsync(Guid company, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(company, ct));
        return (DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime), zone);
    }

    private async Task<LeaveOrganizationEmployment[]> RequireEmploymentsAsync(Guid company, Guid[] ids, CancellationToken ct)
    {
        ValidateEmployeeIds(ids);
        var (today, _) = await ClockAsync(company, ct);
        var rows = await organization.EmploymentsAsync(company, today, ids, ct);
        if (rows.Length != ids.Length || rows.Any(row => !row.IsEligible))
            throw new ArgumentException("At least one employment is unavailable in this company.");
        return rows;
    }

    private async Task<LeaveOrganizationEmployment[]> RequireEmploymentsForRangeAsync(Guid company, Guid[] ids,
        DateOnly from, DateOnly? to, CancellationToken ct)
    {
        var current = await RequireEmploymentsAsync(company, ids, ct);
        var fromRows = await organization.EmploymentsAsync(company, from, ids, ct);
        if (fromRows.Length != ids.Length || fromRows.Any(row => !row.IsEligible))
            throw new ArgumentException("At least one employment is unavailable for this effective date range.");
        if (to is DateOnly end)
        {
            var toRows = await organization.EmploymentsAsync(company, end, ids, ct);
            if (toRows.Length != ids.Length || toRows.Any(row => !row.IsEligible))
                throw new ArgumentException("At least one employment is unavailable for this effective date range.");
        }
        return current;
    }

    private static void ValidateEmployeeIds(Guid[]? ids)
    {
        if (ids is null || ids.Length is < 1 or > 100 || ids.Distinct().Count() != ids.Length || ids.Any(id => id == Guid.Empty))
            throw new ArgumentException("Select 1 to 100 distinct company employments.");
    }

    private static bool Overlaps(DateOnly existingFrom, DateOnly? existingTo, DateOnly from, DateOnly? to) =>
        existingFrom <= (to ?? DateOnly.MaxValue) && (existingTo is null || existingTo >= from);

    private static bool SameAssignment(EmployeeScheduleAssignment existing, AssignmentSetup setup)
    {
        if (existing.EmployeeId != setup.EmployeeIds[0] && !setup.EmployeeIds.Contains(existing.EmployeeId)) return false;
        if (existing.EffectiveFrom != setup.EffectiveFrom || existing.EffectiveTo != setup.EffectiveTo ||
            existing.AssignmentType != setup.Type) return false;
        if (setup.Type == ScheduleAssignmentType.Template)
            return existing.PatternVersionId == setup.Pattern.Id && existing.CycleAnchorDate == setup.CycleAnchorDate;
        var days = setup.WorkingDays is null ? "" : string.Join(',', setup.WorkingDays);
        return existing.ShiftRevisionId == setup.ShiftRevisionId && (existing.WorkingDays ?? "") == days;
    }

    private static string? TrimRemarks(string? remarks) => string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    private static string FingerprintAssignment(Guid? id, ScheduleAssignmentInput input)
    {
        var payload = new
        {
            Id = id,
            EmployeeIds = (input.EmployeeIds ?? []).OrderBy(item => item).ToArray(),
            input.PatternVersionId, input.TemplateRevisionId, input.CycleAnchorDate, input.EffectiveFrom, input.EffectiveTo,
            Name = input.Name?.Trim(), AssignmentType = input.AssignmentType == 0 ? ScheduleAssignmentType.Template : input.AssignmentType,
            input.ShiftRevisionId, WorkingDays = (input.WorkingDays ?? []).Distinct().OrderBy(item => item).ToArray(),
            input.RotationStartPosition, Remarks = TrimRemarks(input.Remarks), input.ReplaceConflicts,
            RowVersion = input.RowVersion is null ? null : Convert.ToBase64String(input.RowVersion)
        };
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload))));
    }

    private static string FingerprintPublication(SchedulePublishInput input)
    {
        var payload = new
        {
            EmployeeIds = (input.EmployeeIds ?? []).OrderBy(item => item).ToArray(),
            input.From, input.To, input.ReplaceConflicts
        };
        var json = JsonSerializer.Serialize(payload);
        if (input.AcknowledgeReconciliation) json += "|acknowledge-reconciliation";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    private static EmployeeScheduleChoice Choice(LeaveOrganizationEmployment row) =>
        new(row.EmployeeId, row.Name, row.EmployeeNumber, row.DepartmentId);

    private static AssignmentDetails Describe(EmployeeScheduleAssignment row) => new(row.Id, row.EmployeeId,
        row.PatternVersionId, row.CycleAnchorDate, row.EffectiveFrom, row.EffectiveTo, row.RowVersion, row.Name,
        row.AssignmentType, row.ShiftRevisionId, ParseWorkingDays(row.WorkingDays), row.RotationStartPosition,
        row.Remarks, row.CreatedAtUtc, row.EffectiveTo is DateOnly end ? end.DayNumber - row.EffectiveFrom.DayNumber + 1 : null);

    private static int[]? ParseWorkingDays(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();

    private sealed record AssignmentSetup(Guid[] EmployeeIds, ScheduleAssignmentType Type, SchedulePattern Pattern,
        bool IsNewPattern, Guid? ShiftRevisionId, int[]? WorkingDays, int? RotationStartPosition, DateOnly EffectiveFrom,
        DateOnly? EffectiveTo, DateOnly CycleAnchorDate, string Name, string? Remarks, bool ReplaceConflicts,
        Guid? OperationId);
    private sealed record AssignmentEvaluation(AssignmentSetup Setup, ScheduleAssignmentPreview Preview,
        EmployeeScheduleAssignment[] ExistingAssignments);
    private sealed record ScheduleInterval(Guid EmployeeId, DateOnly Date, DateTimeOffset Start, DateTimeOffset End,
        bool Planned, bool Replaceable);
}

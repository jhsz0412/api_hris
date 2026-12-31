using Overtime.Domain;

namespace Overtime.Application;

public sealed class OvertimeFilingValidator(IOvertimeStore store, IOvertimeRequestDirectory directory, TimeProvider clock)
{
    public async Task<OvertimePreview> EvaluateAsync(OvertimeActor actor, Guid? request, OvertimeDraft draft, CancellationToken ct)
    {
        if (draft.WorkDate.Year is < 1900 or > 9998) throw new ArgumentException("Enter a valid target work date.");
        var company = actor.CompanyId;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await directory.TimeZoneAsync(company, ct));
        var window = new OvertimeWindow(OvertimeDuration.InZone(draft.Start, zone), OvertimeDuration.InZone(draft.End, zone));
        var first = DateOnly.FromDateTime(draft.Start);
        var last = DateOnly.FromDateTime(draft.End.AddTicks(-1));
        if (window.Start >= window.End || window.End - window.Start > TimeSpan.FromDays(1) || last > first.AddDays(1))
            throw new ArgumentException("Enter a positive interval of up to 24 hours spanning at most two local dates.");
        if (draft.WorkDate != first && draft.WorkDate != first.AddDays(-1))
            throw new ArgumentException("The target date must be the start date or the work date of the preceding overnight shift.");

        var employment = await directory.EmploymentAsync(company, draft.EmployeeId, draft.WorkDate, ct);
        var revision = await store.PolicyAtAsync(company, draft.WorkDate, ct);
        var rules = revision?.Rules();
        var schedule = await directory.ScheduleAsync(company, draft.EmployeeId, first.AddDays(-1), last, ct);
        var days = schedule.ToDictionary(x => x.Date);
        var target = days.GetValueOrDefault(draft.WorkDate);
        if (draft.WorkDate < first && (target?.EndsAt is not DateTimeOffset shiftEnd ||
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(shiftEnd, zone).DateTime) != first))
            throw new ArgumentException("The previous day does not have a published overnight shift ending on the start date.");

        var shiftOvertime = target?.ShiftOvertime;
        var grossMinutes = (int)(window.End - window.Start).TotalMinutes;
        var effectiveBreak = draft.UnpaidBreakMinutes;
        if (shiftOvertime?.AutoBreakThresholdMinutes is > 0 &&
            grossMinutes >= shiftOvertime.AutoBreakThresholdMinutes &&
            shiftOvertime.AutoBreakDeductionMinutes is int deduction && deduction > 0)
        {
            effectiveBreak = Math.Max(effectiveBreak, deduction);
        }
        var segments = OvertimeDuration.Split(window, effectiveBreak, zone, rules, days);
        var amount = segments.Sum(x => x.Minutes);
        var plan = new OvertimePlan(employment, zone.Id, revision?.Id, revision?.Name, rules, window,
            effectiveBreak, amount, draft.PreferCto, segments, schedule, shiftOvertime, target?.ShiftProfile);
        var issues = new List<OvertimeIssue>();
        if (!employment.Eligible) issues.Add(new("Employment is not active on the target work date.", false));
        if (rules is null) issues.Add(new("There is no published overtime policy for the target work date.", false));
        if (amount == 0) issues.Add(new("The payable duration after breaks and rounding must be positive.", false));
        if (schedule.Any(day => RegularWindow(day) is OvertimeWindow regular && window.Overlaps(regular)))
            issues.Add(new("Overtime overlaps a published regular shift.", false));
        if (await directory.LeaveConflictAsync(company, draft.EmployeeId, draft.WorkDate, window, zone, ct))
            issues.Add(new("Overtime overlaps pending or approved leave.", false));
        if (await directory.AttendanceConflictAsync(company, draft.EmployeeId, draft.WorkDate, window, ct))
            issues.Add(new("Overtime overlaps a submitted or approved attendance work application.", false));

        var periodFrom = new DateOnly(first.Year, first.Month, 1).AddDays(-7);
        var periodTo = new DateOnly(last.Year, last.Month, 1).AddMonths(1).AddDays(6);
        var existing = await store.ConflictsAsync(company, draft.EmployeeId, request, periodFrom, periodTo, ct);
        if (existing.Any(x => window.Overlaps(new(x.StartsAt, x.EndsAt))))
            issues.Add(new("Overtime overlaps an active overtime request.", false));
        if (rules is null) return new(plan, issues.ToArray(), false);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var daysAhead = draft.WorkDate.DayNumber - today.DayNumber;
        if (daysAhead > rules.AdvanceFilingDays || -daysAhead > rules.RetroactiveFilingDays)
            issues.Add(new("The work date falls outside the policy filing window.", true));
        if ((rules.EmploymentTypeIds.Length > 0 && !rules.EmploymentTypeIds.Contains(employment.TypeId)) ||
            (rules.EmploymentStatusIds.Length > 0 && !rules.EmploymentStatusIds.Contains(employment.StatusId)))
            issues.Add(new("The employment classification is outside policy eligibility.", true));
        var minimumApplication = Math.Max(rules.MinimumMinutes ?? 0, shiftOvertime?.MinimumApplicationMinutes ?? 0);
        if (amount < minimumApplication || effectiveBreak < rules.MinimumUnpaidBreakMinutes)
            issues.Add(new("The requested minutes or unpaid break fall below the policy minimum.", true));
        if (shiftOvertime?.MinimumDailyMinutes is > 0 &&
            segments.GroupBy(x => x.Date).Where(group => group.Sum(x => x.Minutes) > 0)
                .Any(group => group.Sum(x => x.Minutes) < shiftOvertime.MinimumDailyMinutes))
            issues.Add(new("The request is below the shift minimum daily overtime.", true));
        if (shiftOvertime?.MaximumApplicationMinutes is int applicationLimit && amount > applicationLimit)
            issues.Add(new("The request exceeds the shift overtime application limit.", true));
        if (shiftOvertime?.MaximumUnpaidBreakMinutes is int breakLimit && effectiveBreak > breakLimit)
            issues.Add(new("The unpaid break exceeds the shift maximum.", true));
        if (draft.PreferCto && rules.Cto is null)
            issues.Add(new("CTO is unavailable under this policy.", false));
        if (rules.RequiresReason && string.IsNullOrWhiteSpace(draft.Reason))
            issues.Add(new("Enter an overtime reason.", false));
        if (rules.RequiresAttachment && (draft.Evidence?.Length ?? 0) == 0)
            issues.Add(new("Select an authorized Employee Files attachment.", false));

        ValidateSchedule(window, target, days, segments, rules, shiftOvertime, issues);
        ValidateLimits(existing, segments, rules, shiftOvertime, issues);
        var canOverride = rules.AllowPolicyExceptions && (await directory.VisibleAsync(actor, OvertimePermissions.ExceptionsManage, ct))
            .Any(x => x.Id == draft.EmployeeId);
        return new(plan, issues.ToArray(), canOverride);
    }

    public async Task RequireAuthorizedEvidenceAsync(OvertimeActor actor, Guid employee, OvertimeEvidence[] references, CancellationToken ct)
    {
        if (references.Length == 0) return;
        if (references.Length > 10 || references.Distinct().Count() != references.Length)
            throw new ArgumentException("Select up to 10 distinct attachment versions.");
        var available = await directory.EvidenceAsync(actor, employee, ct);
        if (references.Any(reference => !available.Any(x => x.DocumentId == reference.DocumentId && x.VersionId == reference.VersionId)))
            throw new ArgumentException("One or more attachment references are unavailable for this employment.");
    }

    private static void ValidateSchedule(OvertimeWindow window, OvertimeScheduleDay? workDay,
        IReadOnlyDictionary<DateOnly, OvertimeScheduleDay> days, OvertimeSegment[] segments, OvertimeRules rules,
        OvertimeShiftOverrides? shiftOvertime, List<OvertimeIssue> issues)
    {
        if (workDay?.Published != true || segments.Any(segment => days.GetValueOrDefault(segment.Date)?.Published != true))
            issues.Add(new("A scheduled day is missing or unpublished and requires authorized review.", true));
        var classes = segments.Select(segment => segment.Classification).Append(workDay?.Classification ?? OvertimeWorkClass.MissingSchedule);
        if (!rules.AllowRestDays && classes.Contains(OvertimeWorkClass.RestDay))
            issues.Add(new("The policy does not allow rest-day overtime.", true));
        if (!rules.AllowHolidays && classes.Contains(OvertimeWorkClass.Holiday))
            issues.Add(new("The policy does not allow holiday overtime.", true));
        var allowBefore = rules.AllowBeforeShift && (shiftOvertime?.AllowBeforeShift ?? true);
        var allowAfter = rules.AllowAfterShift && (shiftOvertime?.AllowAfterShift ?? true);
        var regular = RegularWindow(workDay);
        if (regular is not null && window.End <= regular.Start && !allowBefore)
            issues.Add(new("The policy does not allow pre-shift overtime.", true));
        if (regular is not null && window.Start >= regular.End && !allowAfter)
            issues.Add(new("The policy does not allow post-shift overtime.", true));
    }

    private static OvertimeWindow? RegularWindow(OvertimeScheduleDay? day)
    {
        if (day is null) return null;
        if (day.ShiftProfile?.FlexibleEarliestTimeIn is DateTimeOffset earliest &&
            day.ShiftProfile.FlexibleLatestTimeOut is DateTimeOffset latest && earliest < latest)
            return new(earliest, latest);
        return day.StartsAt is DateTimeOffset start && day.EndsAt is DateTimeOffset end && start < end
            ? new(start, end) : null;
    }

    private static void ValidateLimits(OvertimeRequest[] existing, OvertimeSegment[] segments, OvertimeRules rules,
        OvertimeShiftOverrides? shiftOvertime, List<OvertimeIssue> issues)
    {
        var prior = existing.SelectMany(x => x.Plan().Segments).ToArray();
        var totals = prior.Concat(segments).ToArray();
        var dailyLimit = rules.MaximumDailyMinutes;
        if (shiftOvertime?.MaximumDailyMinutes is int shiftDaily)
            dailyLimit = dailyLimit is int companyDaily ? Math.Min(companyDaily, shiftDaily) : shiftDaily;
        var periods = new (int? Limit, string Description, Func<DateOnly, DateOnly> Key)[]
        {
            (dailyLimit, "daily", day => day),
            (rules.MaximumWeeklyMinutes, "weekly", day => day.AddDays(-((int)day.DayOfWeek + 6) % 7)),
            (rules.MaximumMonthlyMinutes, "monthly", day => new(day.Year, day.Month, 1))
        };
        foreach (var (limit, description, key) in periods)
        {
            if (limit is null) continue;
            var affected = segments.Select(x => key(x.Date)).ToHashSet();
            if (totals.Where(x => affected.Contains(key(x.Date))).GroupBy(x => key(x.Date)).Any(group => group.Sum(x => x.Minutes) > limit))
                issues.Add(new($"The request exceeds the {description} overtime limit.", true));
        }
    }
}

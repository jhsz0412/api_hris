using Performance.Domain;

namespace Performance.Application;

public sealed record PerformanceEmployment(EvaluationEmploymentSnapshot Snapshot, Guid PersonId, Guid? SupervisorId,
    DateOnly StartDate, DateOnly? SeparationDate, bool Eligible, bool Probationary = false);
public sealed record PerformancePeriodInput(string Name, DateOnly CoverageStart, DateOnly CoverageEnd, EvaluationDeadlines Deadlines,
    Guid TemplateRevisionId, Guid? DepartmentId, Guid? PositionId, Guid? EmploymentTypeId, byte[]? RowVersion);
public sealed record PerformancePeriodCommand(string Action, byte[] RowVersion, string? Reason, EvaluationDeadlines? Deadlines);
public sealed record PerformancePeriodView(Guid Id, string Name, DateOnly CoverageStart, DateOnly CoverageEnd, EvaluationDeadlines Deadlines,
    Guid TemplateRevisionId, Guid EvaluationTypeId, Guid? DepartmentId, Guid? PositionId, Guid? EmploymentTypeId,
    EvaluationPeriodStatus Status, int Assigned, int Cancelled, byte[] RowVersion);
public sealed record PerformancePeriodTemplate(Guid RevisionId, string Name, string Code, int Number, string EvaluationType,
    Guid? DepartmentId, Guid? PositionId, Guid? EmploymentTypeId);
public sealed record PerformancePeriodOptions(PerformancePeriodTemplate[] Templates, PerformanceApplicability Applicability);
public sealed record PerformanceAssignmentInput(Guid[] EmployeeIds, byte[] RowVersion, Guid? DistinctKey, string? Reason);
public sealed record PerformanceEvaluationInput(string Action, byte[] RowVersion, string Reason, Guid? ReviewerEmployeeId);
public sealed record PerformanceAssignmentChoice(Guid Id, string Name, string EmployeeNumber, string Department,
    string? ReviewerName, bool AlreadyAssigned, bool Probationary, string? OnboardingStatus);
public sealed record PerformanceEvaluationRow(Guid Id, Guid PeriodId, string PeriodName, EvaluationEmploymentSnapshot Employment,
    Guid ReviewerEmployeeId, string ReviewerName, EmployeeEvaluationStatus Status, byte[] RowVersion);
public sealed record PerformanceHistoryView(string Action, Guid ActorUserId, DateTime OccurredAtUtc, string? Reason,
    Guid? PreviousReviewerId, Guid? NewReviewerId);
public sealed record PerformanceEvaluationDetail(PerformanceEvaluationRow Evaluation, PerformanceRevisionView Template,
    EvaluationDeadlines Deadlines, PerformanceHistoryView[] History);
public sealed record OwnPerformanceAssignment(Guid Id, Guid PeriodId, string PeriodName, EmployeeEvaluationStatus Status);

public interface IPerformanceEvaluations
{
    Task<PerformancePeriodView[]> PeriodsAsync(Guid company, CancellationToken ct);
    Task<EvaluationPeriod?> PeriodAsync(Guid company, Guid id, CancellationToken ct);
    Task<PerformancePeriodTemplate[]> PublishedTemplatesAsync(Guid company, CancellationToken ct);
    Task<EvaluationTemplateRevision?> RevisionAsync(Guid company, Guid id, bool publishedOnly, CancellationToken ct);
    Task<EmployeeEvaluation?> EvaluationAsync(Guid company, Guid id, CancellationToken ct);
    Task<EmployeeEvaluation[]> PeriodEvaluationsAsync(Guid company, Guid period, CancellationToken ct);
    Task<PerformanceEvaluationRow[]> EvaluationRowsAsync(Guid company, Guid? period, Guid? employee, Guid? reviewer, CancellationToken ct);
    Task<PerformanceHistoryView[]> HistoryAsync(Guid company, Guid period, Guid? evaluation, CancellationToken ct);
    void Add(EvaluationPeriod value);
    void Add(EmployeeEvaluation value);
    void Add(PerformanceLifecycleEvent value);
    Task SaveAsync(CancellationToken ct);
}

public sealed class PerformancePeriodService(IPerformanceEvaluations store, IPerformanceAccess access,
    IPerformanceDirectory directory, TimeProvider clock, IPerformanceRelatedSources? sources = null)
{
    public Task<PerformancePeriodView[]> ListAsync(CancellationToken ct) =>
        store.PeriodsAsync(access.Require(PerformancePermissions.PeriodsRead, false).CompanyId, ct);

    public async Task<PerformancePeriodOptions> OptionsAsync(CancellationToken ct)
    {
        var company = access.Require(PerformancePermissions.PeriodsManage, false).CompanyId;
        return new(await store.PublishedTemplatesAsync(company, ct), await directory.ApplicabilityAsync(company, ct));
    }

    public async Task<Guid> SaveAsync(Guid? id, PerformancePeriodInput input, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.PeriodsManage, true);
        var period = id is Guid key ? await FindPeriodAsync(actor.CompanyId, key, ct) : null;
        if (period is not null) RequireVersion(period.RowVersion, input.RowVersion);
        var revision = await store.RevisionAsync(actor.CompanyId, input.TemplateRevisionId,
            period?.TemplateRevisionId != input.TemplateRevisionId, ct)
            ?? throw new ArgumentException("Select a published template from this company.");
        if (period is null)
        {
            period = new(actor.CompanyId, input.Name, input.CoverageStart, input.CoverageEnd, input.Deadlines, revision,
                input.DepartmentId, input.PositionId, input.EmploymentTypeId);
            store.Add(period);
        }
        else period.Configure(input.Name, input.CoverageStart, input.CoverageEnd, input.Deadlines,
            revision, input.DepartmentId, input.PositionId, input.EmploymentTypeId);
        var options = await directory.ApplicabilityAsync(actor.CompanyId, ct);
        if (period.DepartmentId is Guid department && !options.Departments.Any(x => x.Id == department) ||
            period.PositionId is Guid position && !options.Positions.Any(x => x.Id == position) ||
            period.EmploymentTypeId is Guid employmentType && !options.EmploymentTypes.Any(x => x.Id == employmentType) ||
            period.DepartmentId.HasValue && period.PositionId.HasValue &&
            !options.Assignments.Any(x => x.DepartmentId == period.DepartmentId && x.PositionId == period.PositionId))
            throw new ArgumentException("Select applicable employment references from this company.");
        Record(actor, period, null, id.HasValue ? "Period updated" : "Period created");
        await store.SaveAsync(ct);
        return period.Id;
    }

    public async Task<Guid> CommandAsync(Guid id, PerformancePeriodCommand command, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.PeriodsManage, true);
        var period = await FindPeriodAsync(actor.CompanyId, id, ct);
        RequireVersion(period.RowVersion, command.RowVersion);
        string? reason = null;
        string action;
        switch (command.Action)
        {
            case "open":
                if (await store.RevisionAsync(actor.CompanyId, period.TemplateRevisionId, true, ct) is null)
                    throw new InvalidOperationException("The selected template revision is no longer current. Update the draft period.");
                period.Open(await directory.TodayAsync(actor.CompanyId, ct));
                action = "Period opened";
                break;
            case "review":
                period.BeginReview();
                action = "Period moved to review";
                break;
            case "close":
                var pending = (await store.PeriodEvaluationsAsync(actor.CompanyId, id, ct))
                    .Any(x => x.Status is not (EmployeeEvaluationStatus.Cancelled or EmployeeEvaluationStatus.Completed));
                period.Close(pending);
                action = "Period closed";
                break;
            case "cancel":
                reason = PerformanceLifecycleEvent.RequiredReason(command.Reason);
                period.Cancel();
                foreach (var evaluation in await store.PeriodEvaluationsAsync(actor.CompanyId, id, ct))
                {
                    if (evaluation.Status is EmployeeEvaluationStatus.Cancelled or EmployeeEvaluationStatus.Completed) continue;
                    evaluation.Cancel();
                    Record(actor, period, evaluation, "Assignment cancelled", reason);
                }
                action = "Period cancelled";
                break;
            case "extend":
                reason = PerformanceLifecycleEvent.RequiredReason(command.Reason);
                period.Extend(command.Deadlines ?? throw new ArgumentException("Provide the extended deadlines."));
                action = "Period deadlines extended";
                break;
            default:
                throw new ArgumentException("Select a valid period action.");
        }
        Record(actor, period, null, action, reason);
        await store.SaveAsync(ct);
        return id;
    }

    public async Task<PerformanceHistoryView[]> HistoryAsync(Guid id, CancellationToken ct)
    {
        var company = access.Require(PerformancePermissions.PeriodsRead, false).CompanyId;
        _ = await FindPeriodAsync(company, id, ct);
        return await store.HistoryAsync(company, id, null, ct);
    }

    public async Task<PerformanceAssignmentChoice[]> CandidatesAsync(Guid periodId, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsManage, false);
        var period = await FindPeriodAsync(actor.CompanyId, periodId, ct);
        var existing = (await store.PeriodEvaluationsAsync(actor.CompanyId, periodId, ct)).Where(x => x.DistinctKey == Guid.Empty)
            .Select(x => x.EmployeeId).ToHashSet();
        var directoryRows = await EmploymentDirectoryAsync(actor.CompanyId, ct);
        var onboarding = sources is null ? new Dictionary<Guid, string>() : await sources.OnboardingAsync(actor.CompanyId, ct);
        return directoryRows.Employments.Values.Where(x => Matches(period, x))
            .Select(x => new PerformanceAssignmentChoice(x.Snapshot.EmployeeId, x.Snapshot.EmployeeName, x.Snapshot.EmployeeNumber,
                x.Snapshot.DepartmentName, ReviewerFor(x, directoryRows.Employments)?.Snapshot.EmployeeName,
                existing.Contains(x.Snapshot.EmployeeId), x.Probationary, onboarding.GetValueOrDefault(x.Snapshot.EmployeeId)))
            .OrderBy(x => x.Name).ThenBy(x => x.EmployeeNumber).ToArray();
    }

    public async Task<Guid[]> AssignAsync(Guid id, PerformanceAssignmentInput input, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsManage, true);
        if (input.EmployeeIds is null || input.EmployeeIds.Length is < 1 or > 250 ||
            input.EmployeeIds.Contains(Guid.Empty) || input.EmployeeIds.Distinct().Count() != input.EmployeeIds.Length)
            throw new ArgumentException("Select 1 to 250 distinct company employments.");
        var distinct = input.DistinctKey ?? Guid.Empty;
        if (input.DistinctKey == Guid.Empty || distinct != Guid.Empty && input.EmployeeIds.Length != 1)
            throw new ArgumentException("A distinct evaluation requires one employee and its own request key.");
        var reason = distinct == Guid.Empty ? null : PerformanceLifecycleEvent.RequiredReason(input.Reason);
        var period = await FindPeriodAsync(actor.CompanyId, id, ct);
        var existing = (await store.PeriodEvaluationsAsync(actor.CompanyId, id, ct))
            .Where(x => x.DistinctKey == distinct && input.EmployeeIds.Contains(x.EmployeeId)).ToDictionary(x => x.EmployeeId);
        if (existing.Count == input.EmployeeIds.Length)
            return input.EmployeeIds.Select(id => existing[id].Id).ToArray();
        RequireVersion(period.RowVersion, input.RowVersion);
        var revision = await store.RevisionAsync(actor.CompanyId, period.TemplateRevisionId, false, ct)
            ?? throw new InvalidOperationException("The period's template revision is missing.");
        var index = await EmploymentDirectoryAsync(actor.CompanyId, ct);
        period.Assign(index.Today);
        foreach (var employeeId in input.EmployeeIds.Where(x => !existing.ContainsKey(x)))
        {
            if (!index.Employments.TryGetValue(employeeId, out var employee) || !Matches(period, employee))
                throw new ArgumentException("Every selected employee must be eligible for the period.");
            var reviewer = ReviewerFor(employee, index.Employments)
                ?? throw new ArgumentException($"Assign an eligible supervisor in Organization for {employee.Snapshot.EmployeeNumber}.");
            var evaluation = new EmployeeEvaluation(period, revision, employee.Snapshot,
                reviewer.Snapshot.EmployeeId, reviewer.Snapshot.EmployeeName, distinct);
            existing.Add(employeeId, evaluation);
            store.Add(evaluation);
            Record(actor, period, evaluation, distinct == Guid.Empty ? "Evaluation assigned" : "Distinct evaluation assigned",
                reason, newReviewer: reviewer.Snapshot.EmployeeId);
        }
        await store.SaveAsync(ct);
        return input.EmployeeIds.Select(id => existing[id].Id).ToArray();
    }

    public Task<PerformanceEvaluationRow[]> EvaluationsAsync(Guid? period, Guid? employee, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsRead, false);
        return store.EvaluationRowsAsync(actor.CompanyId, period, employee,
            actor.CompanyWide ? null : actor.EmployeeId ?? throw new UnauthorizedAccessException(), ct);
    }

    public async Task<OwnPerformanceAssignment[]> MineAsync(CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.Own, false);
        var employee = actor.EmployeeId ?? throw new UnauthorizedAccessException();
        return (await store.EvaluationRowsAsync(actor.CompanyId, null, employee, null, ct))
            .Select(x => new OwnPerformanceAssignment(x.Id, x.PeriodId, x.PeriodName, x.Status)).ToArray();
    }

    public async Task<PerformanceEvaluationDetail> EvaluationAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsRead, false);
        var evaluation = await FindEvaluationAsync(actor.CompanyId, id, ct);
        if (!actor.CompanyWide && actor.EmployeeId != evaluation.ReviewerEmployeeId)
            throw new KeyNotFoundException();
        var period = await FindPeriodAsync(actor.CompanyId, evaluation.PeriodId, ct);
        var revision = await store.RevisionAsync(actor.CompanyId, evaluation.TemplateRevisionId, false, ct) ?? throw new KeyNotFoundException();
        return new(new(evaluation.Id, period.Id, period.Name, evaluation.Employment,
            evaluation.ReviewerEmployeeId, evaluation.ReviewerName, evaluation.Status, evaluation.RowVersion),
            new(revision.Number, revision.Definition(), revision.EvaluationTypeName, revision.RatingScaleName,
                revision.Ratings(), revision.PublishedAtUtc), period.Deadlines, await store.HistoryAsync(actor.CompanyId, period.Id, id, ct));
    }

    public async Task<PerformanceChoice[]> ReviewersAsync(Guid id, CancellationToken ct)
    {
        var company = access.Require(PerformancePermissions.EvaluationsManage, false).CompanyId;
        var evaluation = await FindEvaluationAsync(company, id, ct);
        var index = (await EmploymentDirectoryAsync(company, ct)).Employments;
        if (!index.TryGetValue(evaluation.EmployeeId, out var employee)) return [];
        return index.Values.Where(x => x.Snapshot.EmployeeId != evaluation.ReviewerEmployeeId && CanReview(employee, x))
            .OrderBy(x => x.Snapshot.EmployeeName)
            .Select(x => new PerformanceChoice(x.Snapshot.EmployeeId, $"{x.Snapshot.EmployeeNumber} · {x.Snapshot.EmployeeName}")).ToArray();
    }

    public async Task<Guid> EvaluationCommandAsync(Guid id, PerformanceEvaluationInput input, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsManage, true);
        var evaluation = await FindEvaluationAsync(actor.CompanyId, id, ct);
        RequireVersion(evaluation.RowVersion, input.RowVersion);
        var period = await FindPeriodAsync(actor.CompanyId, evaluation.PeriodId, ct);
        period.EnsureActive();
        var reason = PerformanceLifecycleEvent.RequiredReason(input.Reason);
        switch (input.Action)
        {
            case "cancel":
                evaluation.Cancel();
                Record(actor, period, evaluation, "Assignment cancelled", reason);
                break;
            case "reassign":
                var index = (await EmploymentDirectoryAsync(actor.CompanyId, ct)).Employments;
                if (input.ReviewerEmployeeId is not Guid reviewerId || !index.TryGetValue(reviewerId, out var reviewer) ||
                    !index.TryGetValue(evaluation.EmployeeId, out var employee) || !CanReview(employee, reviewer))
                    throw new ArgumentException("Select an eligible reviewer from this company.");
                var previous = evaluation.ReviewerEmployeeId;
                evaluation.Reassign(reviewerId, reviewer.Snapshot.EmployeeName);
                Record(actor, period, evaluation, "Reviewer reassigned", reason, previous, reviewerId);
                break;
            default:
                throw new ArgumentException("Select a valid assignment action.");
        }
        await store.SaveAsync(ct);
        return id;
    }

    private async Task<(DateOnly Today, Dictionary<Guid, PerformanceEmployment> Employments)> EmploymentDirectoryAsync(Guid company, CancellationToken ct)
    {
        var today = await directory.TodayAsync(company, ct);
        return (today, (await directory.EmploymentsAsync(company, today, ct)).ToDictionary(x => x.Snapshot.EmployeeId));
    }

    private static bool Matches(EvaluationPeriod period, PerformanceEmployment employee) =>
        employee.Eligible && employee.StartDate <= period.CoverageEnd && employee.SeparationDate.GetValueOrDefault(DateOnly.MaxValue) >= period.CoverageStart &&
        (!period.DepartmentId.HasValue || period.DepartmentId == employee.Snapshot.DepartmentId) &&
        (!period.PositionId.HasValue || period.PositionId == employee.Snapshot.PositionId) &&
        (!period.EmploymentTypeId.HasValue || period.EmploymentTypeId == employee.Snapshot.EmploymentTypeId);

    private static bool CanReview(PerformanceEmployment employee, PerformanceEmployment reviewer) =>
        reviewer.Eligible && reviewer.Snapshot.EmployeeId != employee.Snapshot.EmployeeId && reviewer.PersonId != employee.PersonId;

    private static PerformanceEmployment? ReviewerFor(PerformanceEmployment employee, Dictionary<Guid, PerformanceEmployment> index) =>
        employee.SupervisorId is Guid supervisor && index.TryGetValue(supervisor, out var reviewer) && CanReview(employee, reviewer)
            ? reviewer : null;

    private async Task<EvaluationPeriod> FindPeriodAsync(Guid company, Guid id, CancellationToken ct) =>
        await store.PeriodAsync(company, id, ct) ?? throw new KeyNotFoundException();
    private async Task<EmployeeEvaluation> FindEvaluationAsync(Guid company, Guid id, CancellationToken ct) =>
        await store.EvaluationAsync(company, id, ct) ?? throw new KeyNotFoundException();

    private void Record(PerformanceActor actor, EvaluationPeriod period, EmployeeEvaluation? evaluation, string action,
        string? reason = null, Guid? previous = null, Guid? newReviewer = null) =>
        store.Add(new PerformanceLifecycleEvent(actor.CompanyId, period.Id, evaluation?.Id, action, actor.UserId,
            clock.GetUtcNow(), reason, previous, newReviewer));

    private static void RequireVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

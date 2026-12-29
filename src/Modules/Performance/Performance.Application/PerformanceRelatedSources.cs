using Performance.Domain;

namespace Performance.Application;

public sealed record PerformanceSeparationReference(Guid Id, string Status, DateOnly EffectiveDate);
public sealed record PerformanceSourceView(PerformanceChoice[] AuthorizedCases, Guid? CaseId,
    PerformanceSeparationReference? Separation, byte[] RowVersion);
public sealed record PerformanceSourceCommand(string Action, Guid? CaseId, string Reason, byte[] RowVersion);

public interface IPerformanceRelatedSources
{
    Task<Dictionary<Guid, string>> OnboardingAsync(Guid company, CancellationToken ct);
    Task<PerformanceChoice[]> CasesAsync(Guid company, Guid employee, CancellationToken ct);
    Task<PerformanceSeparationReference?> SeparationAsync(Guid company, Guid employee, CancellationToken ct);
}

public sealed class PerformanceSourceService(IPerformanceEvaluations evaluations, IPerformanceAccess access,
    IPerformanceRelatedSources sources, TimeProvider clock)
{
    public async Task<PerformanceSourceView> ReadAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsManage, false);
        var evaluation = await FindAsync(actor, id, ct);
        var cases = await sources.CasesAsync(actor.CompanyId, evaluation.EmployeeId, ct);
        return new(cases, cases.Any(x => x.Id == evaluation.RestrictedCaseId) ? evaluation.RestrictedCaseId : null,
            await sources.SeparationAsync(actor.CompanyId, evaluation.EmployeeId, ct), evaluation.RowVersion);
    }

    public async Task<Guid> CommandAsync(Guid id, PerformanceSourceCommand input, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsManage, true);
        var evaluation = await FindAsync(actor, id, ct);
        if (input.RowVersion is null || !input.RowVersion.SequenceEqual(evaluation.RowVersion))
            throw new InvalidOperationException("The evaluation changed. Reload and try again.");
        var reason = PerformanceLifecycleEvent.RequiredReason(input.Reason);
        string action;
        switch (input.Action)
        {
            case "case":
                var cases = await sources.CasesAsync(actor.CompanyId, evaluation.EmployeeId, ct);
                if (input.CaseId is Guid chosen ? !cases.Any(x => x.Id == chosen) : !cases.Any(x => x.Id == evaluation.RestrictedCaseId))
                    throw new UnauthorizedAccessException();
                evaluation.LinkRestrictedCase(input.CaseId);
                action = "Restricted case reference changed";
                break;
            case "separation":
                if (await sources.SeparationAsync(actor.CompanyId, evaluation.EmployeeId, ct) is null)
                    throw new ArgumentException("An authorized separation record is required.");
                evaluation.RecordSeparationDisposition();
                action = "Separation disposition recorded";
                break;
            default:
                throw new ArgumentException("Select a valid source action.");
        }
        evaluations.Add(new PerformanceLifecycleEvent(actor.CompanyId, evaluation.PeriodId, evaluation.Id,
            action, actor.UserId, clock.GetUtcNow(), reason, details: input.CaseId?.ToString()));
        await evaluations.SaveAsync(ct);
        return id;
    }

    private async Task<EmployeeEvaluation> FindAsync(PerformanceActor actor, Guid id, CancellationToken ct)
    {
        var evaluation = await evaluations.EvaluationAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (actor.EmployeeId == evaluation.EmployeeId) throw new UnauthorizedAccessException();
        return evaluation;
    }
}

using Performance.Domain;

namespace Performance.Application;

public static class PerformancePermissions
{
    public const string TemplatesRead = "performance.templates.read";
    public const string TemplatesManage = "performance.templates.manage";
    public const string PeriodsRead = "performance.periods.read";
    public const string PeriodsManage = "performance.periods.manage";
    public const string EvaluationsRead = "performance.evaluations.read";
    public const string EvaluationsManage = "performance.evaluations.manage";
    public const string Own = "performance.self.own";
    public const string FinalManage = "performance.final.manage";
    public const string PlansRead = "performance.plans.read";
    public const string PlansManage = "performance.plans.manage";
    public const string OverviewRead = "performance.overview.read";
    public const string HistoryRead = "performance.history.read";
}

public sealed record PerformanceActor(Guid CompanyId, Guid UserId, Guid? EmployeeId, bool CompanyWide = true);
public interface IPerformanceAccess
{
    PerformanceActor Require(string permission, bool write);
}

public sealed record PerformanceChoice(Guid Id, string Name);
public sealed record PerformancePositionAssignment(Guid DepartmentId, Guid PositionId);
public sealed record PerformanceApplicability(PerformanceChoice[] Departments, PerformanceChoice[] Positions,
    PerformanceChoice[] EmploymentTypes, PerformancePositionAssignment[] Assignments);
public interface IPerformanceDirectory
{
    Task<PerformanceApplicability> ApplicabilityAsync(Guid companyId, CancellationToken ct);
    Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct);
    Task<PerformanceEmployment[]> EmploymentsAsync(Guid companyId, DateOnly today, CancellationToken ct);
}

public interface IPerformanceTemplates
{
    Task<EvaluationTemplate[]> TemplatesAsync(Guid companyId, CancellationToken ct);
    Task<EvaluationRatingScale[]> ScalesAsync(Guid companyId, CancellationToken ct);
    Task<EvaluationType[]> TypesAsync(Guid companyId, CancellationToken ct);
    Task<EvaluationTemplate?> TemplateAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EvaluationRatingScale?> ScaleAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EvaluationType?> TypeAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EvaluationTemplateRevision[]> RevisionsAsync(Guid companyId, Guid templateId, CancellationToken ct);
    void Add(EvaluationTemplate value);
    void Add(EvaluationRatingScale value);
    void Add(EvaluationType value);
    void Add(EvaluationTemplateRevision value);
    Task SaveAsync(CancellationToken ct);
}

public sealed record PerformanceTemplateInput(string Code, EvaluationTemplateDefinition Definition, byte[]? RowVersion);
public sealed record PerformanceScaleInput(string Code, string Name, RatingDefinition Ratings, byte[]? RowVersion);
public sealed record PerformanceTypeInput(string Code, string Name, byte[]? RowVersion);
public sealed record PerformanceTemplateAction(byte[] RowVersion);
public sealed record PerformanceTemplateView(Guid Id, string Code, EvaluationTemplateStatus Status,
    int PublishedRevision, EvaluationTemplateDefinition Definition, byte[] RowVersion)
{
    public static PerformanceTemplateView From(EvaluationTemplate x) =>
        new(x.Id, x.Code, x.Status, x.PublishedRevision, x.Definition(), x.RowVersion);
}
public sealed record PerformanceScaleView(Guid Id, string Code, string Name, RatingDefinition Ratings, byte[] RowVersion)
{
    public static PerformanceScaleView From(EvaluationRatingScale x) => new(x.Id, x.Code, x.Name, x.Definition(), x.RowVersion);
}
public sealed record PerformanceTypeView(Guid Id, string Code, string Name, byte[] RowVersion)
{
    public static PerformanceTypeView From(EvaluationType x) => new(x.Id, x.Code, x.Name, x.RowVersion);
}
public sealed record PerformanceRevisionView(int Number, EvaluationTemplateDefinition Definition,
    string EvaluationTypeName, string RatingScaleName, RatingDefinition Ratings, DateTime PublishedAtUtc);

public sealed class EvaluationTemplateService(IPerformanceTemplates store, IPerformanceAccess access,
    IPerformanceDirectory directory, TimeProvider clock)
{
    public async Task<PerformanceTemplateView[]> ListAsync(CancellationToken ct) =>
        (await store.TemplatesAsync(ReadCompany(), ct)).Select(PerformanceTemplateView.From).ToArray();

    public async Task<PerformanceTypeView[]> TypesAsync(CancellationToken ct) =>
        (await store.TypesAsync(ReadCompany(), ct)).Select(PerformanceTypeView.From).ToArray();

    public async Task<PerformanceScaleView[]> ScalesAsync(CancellationToken ct) =>
        (await store.ScalesAsync(ReadCompany(), ct)).Select(PerformanceScaleView.From).ToArray();

    public Task<PerformanceApplicability> ApplicabilityAsync(CancellationToken ct) =>
        directory.ApplicabilityAsync(ReadCompany(), ct);

    public async Task<PerformanceRevisionView[]> RevisionsAsync(Guid id, CancellationToken ct)
    {
        var company = ReadCompany();
        _ = await FindAsync(company, id, ct);
        return (await store.RevisionsAsync(company, id, ct)).Select(x => new PerformanceRevisionView(
            x.Number, x.Definition(), x.EvaluationTypeName, x.RatingScaleName, x.Ratings(), x.PublishedAtUtc)).ToArray();
    }

    public async Task<PerformanceTemplateView> SaveAsync(Guid? id, PerformanceTemplateInput input, CancellationToken ct)
    {
        var company = WriteCompany();
        ArgumentNullException.ThrowIfNull(input.Definition);
        await ValidateReferencesAsync(company, input.Definition, ct);
        if (id is not Guid key)
        {
            var created = new EvaluationTemplate(company, input.Code, input.Definition);
            store.Add(created);
            await store.SaveAsync(ct);
            return PerformanceTemplateView.From(created);
        }

        var template = await FindAsync(company, key, ct);
        CheckVersion(template.RowVersion, input.RowVersion);
        template.SaveDraft(input.Definition);
        await store.SaveAsync(ct);
        return PerformanceTemplateView.From(template);
    }

    public async Task<PerformanceTemplateView> PublishAsync(Guid id, PerformanceTemplateAction input, CancellationToken ct)
    {
        var company = WriteCompany();
        var template = await FindAsync(company, id, ct);
        CheckVersion(template.RowVersion, input.RowVersion);
        var (type, scale) = await ValidateReferencesAsync(company, template.Definition(), ct);
        store.Add(template.Publish(type, scale, clock.GetUtcNow()));
        await store.SaveAsync(ct);
        return PerformanceTemplateView.From(template);
    }

    public async Task<PerformanceTemplateView> DeactivateAsync(Guid id, PerformanceTemplateAction input, CancellationToken ct)
    {
        var template = await FindAsync(WriteCompany(), id, ct);
        CheckVersion(template.RowVersion, input.RowVersion);
        template.Deactivate();
        await store.SaveAsync(ct);
        return PerformanceTemplateView.From(template);
    }

    public async Task<PerformanceScaleView> SaveScaleAsync(Guid? id, PerformanceScaleInput input, CancellationToken ct)
    {
        var company = WriteCompany();
        EvaluationRatingScale scale;
        if (id is Guid key)
        {
            scale = await store.ScaleAsync(company, key, ct) ?? throw new KeyNotFoundException();
            CheckVersion(scale.RowVersion, input.RowVersion);
            scale.Revise(input.Name, input.Ratings);
        }
        else
        {
            scale = new EvaluationRatingScale(company, input.Code, input.Name, input.Ratings);
            store.Add(scale);
        }
        await store.SaveAsync(ct);
        return PerformanceScaleView.From(scale);
    }

    public async Task<PerformanceTypeView> SaveTypeAsync(Guid? id, PerformanceTypeInput input, CancellationToken ct)
    {
        var company = WriteCompany();
        EvaluationType type;
        if (id is Guid key)
        {
            type = await store.TypeAsync(company, key, ct) ?? throw new KeyNotFoundException();
            CheckVersion(type.RowVersion, input.RowVersion);
            type.Rename(input.Name);
        }
        else
        {
            type = new EvaluationType(company, input.Code, input.Name);
            store.Add(type);
        }
        await store.SaveAsync(ct);
        return PerformanceTypeView.From(type);
    }

    private async Task<(EvaluationType Type, EvaluationRatingScale Scale)> ValidateReferencesAsync(Guid company,
        EvaluationTemplateDefinition definition, CancellationToken ct)
    {
        var type = await store.TypeAsync(company, definition.EvaluationTypeId, ct)
            ?? throw new ArgumentException("Select an evaluation type from this company.");
        var scale = await store.ScaleAsync(company, definition.RatingScaleId, ct)
            ?? throw new ArgumentException("Select a rating scale from this company.");
        if (definition.DepartmentId.HasValue || definition.PositionId.HasValue || definition.EmploymentTypeId.HasValue)
        {
            var options = await directory.ApplicabilityAsync(company, ct);
            if (definition.DepartmentId is Guid department && !options.Departments.Any(x => x.Id == department) ||
                definition.PositionId is Guid position && !options.Positions.Any(x => x.Id == position) ||
                definition.EmploymentTypeId is Guid employmentType && !options.EmploymentTypes.Any(x => x.Id == employmentType) ||
                definition.DepartmentId.HasValue && definition.PositionId.HasValue &&
                !options.Assignments.Any(x => x.DepartmentId == definition.DepartmentId && x.PositionId == definition.PositionId))
                throw new ArgumentException("Select applicable employment references from this company.");
        }
        return (type, scale);
    }

    private async Task<EvaluationTemplate> FindAsync(Guid company, Guid id, CancellationToken ct) =>
        await store.TemplateAsync(company, id, ct) ?? throw new KeyNotFoundException();

    private Guid ReadCompany() => access.Require(PerformancePermissions.TemplatesRead, false).CompanyId;
    private Guid WriteCompany() => access.Require(PerformancePermissions.TemplatesManage, true).CompanyId;

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

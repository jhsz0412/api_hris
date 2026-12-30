using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitCatalog
{
    Task<BenefitCategory[]> CategoriesAsync(Guid companyId, CancellationToken ct);
    Task<BenefitCategory?> CategoryAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitType[]> TypesAsync(Guid companyId, CancellationToken ct);
    Task<BenefitType?> TypeAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitProvider[]> ProvidersAsync(Guid companyId, CancellationToken ct);
    Task<BenefitProvider?> ProviderAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitPlan[]> PlansAsync(Guid companyId, CancellationToken ct);
    Task<BenefitPlan?> PlanAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitPlanRevision[]> RevisionsAsync(Guid companyId, Guid planId, CancellationToken ct);
    void Add(BenefitCategory value);
    void Add(BenefitType value);
    void Add(BenefitProvider value);
    void Add(BenefitPlan value);
    void Add(BenefitPlanRevision value);
    Task SaveAsync(CancellationToken ct);
}

public sealed record BenefitCategoryInput(string Code, string Name, string? Description, int SortOrder, bool IsActive,
    byte[]? RowVersion);
public sealed record BenefitTypeInput(string Code, string Name, BenefitAdministrationMethod AdministrationMethod,
    string? Description, bool IsActive, byte[]? RowVersion);
public sealed record BenefitProviderInput(string Code, string Name, BenefitProviderKind Kind, string? ContactPerson,
    string? Email, string? Phone, string? Address, string? Notes, bool IsActive, byte[]? RowVersion);

public sealed record BenefitCategoryView(Guid Id, string Code, string Name, string? Description, int SortOrder,
    bool IsActive, byte[] RowVersion)
{
    public static BenefitCategoryView From(BenefitCategory x) =>
        new(x.Id, x.Code, x.Name, x.Description, x.SortOrder, x.IsActive, x.RowVersion);
}

public sealed record BenefitTypeView(Guid Id, string Code, string Name,
    BenefitAdministrationMethod AdministrationMethod, string? Description, bool IsActive, byte[] RowVersion)
{
    public static BenefitTypeView From(BenefitType x) =>
        new(x.Id, x.Code, x.Name, x.AdministrationMethod, x.Description, x.IsActive, x.RowVersion);
}

public sealed record BenefitProviderView(Guid Id, string Code, string Name, BenefitProviderKind Kind,
    string? ContactPerson, string? Email, string? Phone, string? Address, string? Notes, bool IsActive,
    byte[] RowVersion)
{
    public static BenefitProviderView From(BenefitProvider x) =>
        new(x.Id, x.Code, x.Name, x.Kind, x.ContactPerson, x.Email, x.Phone, x.Address, x.Notes, x.IsActive,
            x.RowVersion);
}

public sealed class BenefitCatalogService(IBenefitCatalog store, IBenefitsAccess access)
{
    public async Task<BenefitCategoryView[]> CategoriesAsync(CancellationToken ct) =>
        (await store.CategoriesAsync(ReadCompany(BenefitsPermissions.PlansRead), ct)).Select(BenefitCategoryView.From).ToArray();

    public async Task<BenefitTypeView[]> TypesAsync(CancellationToken ct) =>
        (await store.TypesAsync(ReadCompany(BenefitsPermissions.PlansRead), ct)).Select(BenefitTypeView.From).ToArray();

    public async Task<BenefitProviderView[]> ProvidersAsync(CancellationToken ct) =>
        (await store.ProvidersAsync(ReadCompany(BenefitsPermissions.ProvidersRead), ct)).Select(BenefitProviderView.From).ToArray();

    public async Task<BenefitCategoryView> SaveCategoryAsync(Guid? id, BenefitCategoryInput input, CancellationToken ct)
    {
        var company = WriteCompany(BenefitsPermissions.PlansManage);
        BenefitCategory category;
        if (id is Guid key)
        {
            category = await store.CategoryAsync(company, key, ct) ?? throw new KeyNotFoundException();
            CheckVersion(category.RowVersion, input.RowVersion);
            category.Update(input.Name, input.Description, input.SortOrder, input.IsActive);
        }
        else
        {
            category = new BenefitCategory(company, input.Code, input.Name, input.Description, input.SortOrder,
                input.IsActive);
            store.Add(category);
        }
        await store.SaveAsync(ct);
        return BenefitCategoryView.From(category);
    }

    public async Task<BenefitTypeView> SaveTypeAsync(Guid? id, BenefitTypeInput input, CancellationToken ct)
    {
        var company = WriteCompany(BenefitsPermissions.PlansManage);
        BenefitType type;
        if (id is Guid key)
        {
            type = await store.TypeAsync(company, key, ct) ?? throw new KeyNotFoundException();
            CheckVersion(type.RowVersion, input.RowVersion);
            type.Update(input.Name, input.AdministrationMethod, input.Description, input.IsActive);
        }
        else
        {
            type = new BenefitType(company, input.Code, input.Name, input.AdministrationMethod, input.Description,
                input.IsActive);
            store.Add(type);
        }
        await store.SaveAsync(ct);
        return BenefitTypeView.From(type);
    }

    public async Task<BenefitProviderView> SaveProviderAsync(Guid? id, BenefitProviderInput input, CancellationToken ct)
    {
        var company = WriteCompany(BenefitsPermissions.ProvidersManage);
        BenefitProvider provider;
        if (id is Guid key)
        {
            provider = await store.ProviderAsync(company, key, ct) ?? throw new KeyNotFoundException();
            CheckVersion(provider.RowVersion, input.RowVersion);
            provider.Update(input.Name, input.Kind, input.ContactPerson, input.Email, input.Phone, input.Address,
                input.Notes, input.IsActive);
        }
        else
        {
            provider = new BenefitProvider(company, input.Code, input.Name, input.Kind, input.ContactPerson,
                input.Email, input.Phone, input.Address, input.Notes, input.IsActive);
            store.Add(provider);
        }
        await store.SaveAsync(ct);
        return BenefitProviderView.From(provider);
    }

    private Guid ReadCompany(string permission) => access.Require(permission, false).CompanyId;
    private Guid WriteCompany(string permission) => access.Require(permission, true).CompanyId;

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

public sealed record BenefitPlanInput(string Code, BenefitPlanDefinition Definition, byte[]? RowVersion);
public sealed record BenefitPlanAction(byte[] RowVersion);
public sealed record BenefitPlanView(Guid Id, string Code, BenefitPlanStatus Status, int PublishedRevision,
    BenefitPlanDefinition Definition, byte[] RowVersion)
{
    public static BenefitPlanView From(BenefitPlan x) =>
        new(x.Id, x.Code, x.Status, x.PublishedRevision, x.Definition(), x.RowVersion);
}

public sealed record BenefitPlanRevisionView(int Number, BenefitPlanDefinition Definition, string CategoryName,
    string BenefitTypeName, BenefitAdministrationMethod AdministrationMethod, string? ProviderName,
    DateTime PublishedAtUtc);
public sealed record BenefitPlanOptions(BenefitCategoryView[] Categories, BenefitTypeView[] Types,
    BenefitProviderView[] Providers);

public sealed class BenefitPlanService(IBenefitCatalog store, IBenefitsAccess access, TimeProvider clock,
    IBenefitsDirectory? directory = null)
{
    public async Task<BenefitPlanView[]> ListAsync(CancellationToken ct) =>
        (await store.PlansAsync(ReadCompany(), ct)).Select(BenefitPlanView.From).ToArray();

    public async Task<BenefitPlanOptions> OptionsAsync(CancellationToken ct)
    {
        var company = ReadCompany();
        var categories = (await store.CategoriesAsync(company, ct)).Select(BenefitCategoryView.From).ToArray();
        var types = (await store.TypesAsync(company, ct)).Select(BenefitTypeView.From).ToArray();
        var providers = (await store.ProvidersAsync(company, ct)).Select(BenefitProviderView.From).ToArray();
        return new(categories, types, providers);
    }

    public async Task<BenefitPlanRevisionView[]> RevisionsAsync(Guid id, CancellationToken ct)
    {
        var company = ReadCompany();
        _ = await store.PlanAsync(company, id, ct) ?? throw new KeyNotFoundException();
        return (await store.RevisionsAsync(company, id, ct)).Select(x => new BenefitPlanRevisionView(
            x.Number, x.Definition(), x.CategoryName, x.BenefitTypeName, x.AdministrationMethod, x.ProviderName,
            x.PublishedAtUtc)).ToArray();
    }

    public async Task<BenefitPlanView> SaveAsync(Guid? id, BenefitPlanInput input, CancellationToken ct)
    {
        var company = WriteCompany();
        ArgumentNullException.ThrowIfNull(input.Definition);
        await ValidateReferencesAsync(company, input.Definition, ct);
        if (id is not Guid key)
        {
            var created = new BenefitPlan(company, input.Code, input.Definition);
            store.Add(created);
            await store.SaveAsync(ct);
            return BenefitPlanView.From(created);
        }

        var plan = await FindAsync(company, key, ct);
        CheckVersion(plan.RowVersion, input.RowVersion);
        plan.SaveDraft(input.Definition);
        await store.SaveAsync(ct);
        return BenefitPlanView.From(plan);
    }

    public async Task<BenefitPlanView> PublishAsync(Guid id, BenefitPlanAction input, CancellationToken ct)
    {
        var company = WriteCompany();
        var plan = await FindAsync(company, id, ct);
        CheckVersion(plan.RowVersion, input.RowVersion);
        var (category, type, provider) = await ValidateReferencesAsync(company, plan.Definition(), ct);
        store.Add(plan.Publish(category, type, provider, clock.GetUtcNow()));
        await store.SaveAsync(ct);
        return BenefitPlanView.From(plan);
    }

    public async Task<BenefitPlanView> DeactivateAsync(Guid id, BenefitPlanAction input, CancellationToken ct)
    {
        var company = WriteCompany();
        var plan = await FindAsync(company, id, ct);
        CheckVersion(plan.RowVersion, input.RowVersion);
        plan.Deactivate();
        await store.SaveAsync(ct);
        return BenefitPlanView.From(plan);
    }

    private async Task<(BenefitCategory Category, BenefitType Type, BenefitProvider? Provider)> ValidateReferencesAsync(
        Guid company, BenefitPlanDefinition definition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var type = await store.TypeAsync(company, definition.BenefitTypeId, ct)
            ?? throw new ArgumentException("Select a benefit type from this company.");
        definition.Validate(false, type.RequiresCoverageAmount);
        if (definition.Eligibility is { } rules && directory is not null)
        {
            var options = await directory.OptionsAsync(company, ct);
            CheckReferences(rules.Departments(), options.Departments, "department");
            CheckReferences(rules.Positions(), options.Positions, "position");
            CheckReferences(rules.EmploymentTypes(), options.EmploymentTypes, "employment type");
            CheckReferences(rules.EmploymentStatuses(), options.EmploymentStatuses, "employment status");
        }
        var category = await store.CategoryAsync(company, definition.CategoryId, ct)
            ?? throw new ArgumentException("Select a benefit category from this company.");
        BenefitProvider? provider = null;
        if (definition.ProviderId is Guid providerId)
            provider = await store.ProviderAsync(company, providerId, ct)
                ?? throw new ArgumentException("Select a benefit provider from this company.");
        return (category, type, provider);
    }

    private static void CheckReferences(Guid[] values, BenefitChoice[] choices, string label)
    {
        if (values.Length == 0) return;
        var allowed = choices.Select(x => x.Id).ToHashSet();
        if (values.Any(x => !allowed.Contains(x)))
            throw new ArgumentException($"Select eligibility {label}s from this company.");
    }

    private async Task<BenefitPlan> FindAsync(Guid company, Guid id, CancellationToken ct) =>
        await store.PlanAsync(company, id, ct) ?? throw new KeyNotFoundException();

    private Guid ReadCompany() => access.Require(BenefitsPermissions.PlansRead, false).CompanyId;
    private Guid WriteCompany() => access.Require(BenefitsPermissions.PlansManage, true).CompanyId;

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

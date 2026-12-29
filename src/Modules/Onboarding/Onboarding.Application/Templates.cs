using Onboarding.Domain;

namespace Onboarding.Application;

public static class OnboardingPermissions
{
    public const string Read = "onboarding.employees.read";
    public const string Manage = "onboarding.employees.manage";
    public const string Act = "onboarding.tasks.act";
    public const string Own = "onboarding.self.own";
    public const string TemplatesRead = "onboarding.templates.read";
    public const string TemplatesManage = "onboarding.templates.manage";
}

public sealed record OnboardingActor(Guid CompanyId, Guid UserId, Guid? EmployeeId);
public interface IOnboardingAccess
{
    OnboardingActor Require(string permission, bool write);
    bool Has(string permission, bool write);
}

public sealed record Choice(Guid Id, string Name);
public sealed record PositionChoice(Guid Id, Guid DepartmentId);
public sealed record TemplateOptions(Choice[] Departments, Choice[] Positions, PositionChoice[] Assignments,
    Choice[] Employees, Choice[] DocumentTypes);
public interface IOnboardingDirectory
{
    Task<TemplateOptions> OptionsAsync(Guid companyId, CancellationToken ct);
}

public sealed record TemplateInput(string Name, string? Description, Guid? DepartmentId, Guid? PositionId,
    bool IsActive, bool IsDefault, ChecklistItem[] Tasks, byte[]? RowVersion);
public sealed record TemplateView(Guid Id, string Name, string? Description, Guid? DepartmentId, Guid? PositionId,
    bool IsActive, bool IsDefault, int Revision, ChecklistItem[] Tasks, byte[] RowVersion)
{
    public static TemplateView From(OnboardingTemplate x) => new(x.Id, x.Name, x.Description,
        x.DepartmentId, x.PositionId, x.IsActive, x.IsDefault, x.Revision, x.Checklist(), x.RowVersion);
}

public interface ITemplateRepository
{
    Task<OnboardingTemplate[]> ListAsync(Guid companyId, CancellationToken ct);
    Task<OnboardingTemplate?> FindAsync(Guid companyId, Guid id, CancellationToken ct);
    void Add(OnboardingTemplate template);
    Task SaveAsync(CancellationToken ct);
}

public sealed class TemplateService(ITemplateRepository templates, IOnboardingAccess access, IOnboardingDirectory directory)
{
    public async Task<TemplateView[]> ListAsync(CancellationToken ct) =>
        (await templates.ListAsync(access.Require(OnboardingPermissions.TemplatesRead, false).CompanyId, ct))
        .Select(TemplateView.From).ToArray();

    public Task<TemplateOptions> OptionsAsync(CancellationToken ct) =>
        directory.OptionsAsync(access.Require(OnboardingPermissions.TemplatesManage, false).CompanyId, ct);

    public async Task<TemplateView> SaveAsync(Guid? id, TemplateInput input, CancellationToken ct)
    {
        var company = access.Require(OnboardingPermissions.TemplatesManage, true).CompanyId;
        var template = id is Guid key
            ? await templates.FindAsync(company, key, ct) ?? throw new KeyNotFoundException()
            : new OnboardingTemplate(company);
        if (id.HasValue && (input.RowVersion is null || !template.RowVersion.SequenceEqual(input.RowVersion)))
            throw new InvalidOperationException("Template changed. Reload and try again.");

        template.Revise(input.Name, input.Description, input.DepartmentId, input.PositionId,
            input.IsActive, input.IsDefault, input.Tasks);
        var options = await directory.OptionsAsync(company, ct);
        if (input.DepartmentId.HasValue && !options.Departments.Any(x => x.Id == input.DepartmentId) ||
            input.PositionId.HasValue && !options.Positions.Any(x => x.Id == input.PositionId) ||
            input.DepartmentId.HasValue && input.PositionId.HasValue &&
            !options.Assignments.Any(x => x.Id == input.PositionId && x.DepartmentId == input.DepartmentId) ||
            input.Tasks.Any(x => x.EmployeeId.HasValue && !options.Employees.Any(e => e.Id == x.EmployeeId) ||
                x.DocumentTypeId.HasValue && !options.DocumentTypes.Any(d => d.Id == x.DocumentTypeId)))
            throw new ArgumentException("Select available references from the current company.");
        if (input.IsDefault && (await templates.ListAsync(company, ct)).Any(x => x.IsDefault && x.Id != id))
            throw new InvalidOperationException("Clear the existing company default before setting a new one.");
        if (!id.HasValue) templates.Add(template);
        await templates.SaveAsync(ct);
        return TemplateView.From(template);
    }
}

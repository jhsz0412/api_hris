using Offboarding.Domain;

namespace Offboarding.Application;

public static class OffboardingPermissions
{
    public const string Read = "offboarding.employees.read";
    public const string Manage = "offboarding.employees.manage";
    public const string Act = "offboarding.tasks.act";
    public const string Own = "offboarding.self.own";
    public const string RequestsRead = "offboarding.requests.read";
    public const string RequestsManage = "offboarding.requests.manage";
    public const string Confidential = "offboarding.confidential";
    public const string TemplatesRead = "offboarding.templates.read";
    public const string TemplatesManage = "offboarding.templates.manage";
}

public sealed record OffboardingActor(Guid CompanyId, Guid UserId, Guid? EmployeeId);
public interface IOffboardingAccess
{
    OffboardingActor Require(string permission, bool write);
    bool Has(string permission, bool write);
}

public sealed record Choice(Guid Id, string Name);
public sealed record PositionChoice(Guid Id, Guid DepartmentId);
public sealed record TemplateOptions(Choice[] Departments, Choice[] Positions, PositionChoice[] Assignments,
    Choice[] Employees, Choice[] DocumentTypes, Choice[] SeparationReasons);
public interface IOffboardingDirectory
{
    Task<TemplateOptions> OptionsAsync(Guid companyId, CancellationToken ct);
    Task<Choice[]> DepartmentsAsync(Guid companyId, CancellationToken ct);
}

public sealed record TemplateInput(string Name, string? Description, Guid? SeparationReasonId, Guid? DepartmentId, Guid? PositionId,
    bool IsActive, bool IsDefault, ChecklistItem[] Tasks, byte[]? RowVersion);
public sealed record TemplateView(Guid Id, string Name, string? Description, Guid? SeparationReasonId, Guid? DepartmentId, Guid? PositionId,
    bool IsActive, bool IsDefault, int Revision, ChecklistItem[] Tasks, byte[] RowVersion)
{
    public static TemplateView From(OffboardingTemplate x) => new(x.Id, x.Name, x.Description,
        x.SeparationReasonId, x.DepartmentId, x.PositionId, x.IsActive, x.IsDefault, x.Revision, x.Checklist(), x.RowVersion);
}

public interface ITemplateRepository
{
    Task<OffboardingTemplate[]> ListAsync(Guid companyId, CancellationToken ct);
    Task<OffboardingTemplate?> FindAsync(Guid companyId, Guid id, CancellationToken ct);
    void Add(OffboardingTemplate template);
    Task SaveAsync(CancellationToken ct);
}

public sealed class TemplateService(ITemplateRepository templates, IOffboardingAccess access, IOffboardingDirectory directory)
{
    public async Task<TemplateView[]> ListAsync(CancellationToken ct) =>
        (await templates.ListAsync(access.Require(OffboardingPermissions.TemplatesRead, false).CompanyId, ct))
        .Select(TemplateView.From).ToArray();

    public Task<TemplateOptions> OptionsAsync(CancellationToken ct) =>
        directory.OptionsAsync(access.Require(OffboardingPermissions.TemplatesManage, false).CompanyId, ct);

    public async Task<TemplateView> SaveAsync(Guid? id, TemplateInput input, CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.TemplatesManage, true).CompanyId;
        var template = id is Guid key
            ? await templates.FindAsync(company, key, ct) ?? throw new KeyNotFoundException()
            : new OffboardingTemplate(company);
        if (id.HasValue && (input.RowVersion is null || !template.RowVersion.SequenceEqual(input.RowVersion)))
            throw new InvalidOperationException("Template changed. Reload and try again.");

        template.Revise(input.Name, input.Description, input.SeparationReasonId, input.DepartmentId, input.PositionId,
            input.IsActive, input.IsDefault, input.Tasks);
        var options = await directory.OptionsAsync(company, ct);
        if (input.SeparationReasonId.HasValue && !options.SeparationReasons.Any(x => x.Id == input.SeparationReasonId) ||
            input.DepartmentId.HasValue && !options.Departments.Any(x => x.Id == input.DepartmentId) ||
            input.PositionId.HasValue && !options.Positions.Any(x => x.Id == input.PositionId) ||
            input.DepartmentId.HasValue && input.PositionId.HasValue &&
            !options.Assignments.Any(x => x.Id == input.PositionId && x.DepartmentId == input.DepartmentId) ||
            input.Tasks.Any(x => x.EmployeeId.HasValue && !options.Employees.Any(e => e.Id == x.EmployeeId) ||
                x.DocumentTypeId.HasValue && !options.DocumentTypes.Any(d => d.Id == x.DocumentTypeId) ||
                x.ResponsibleDepartmentId.HasValue && !options.Departments.Any(d => d.Id == x.ResponsibleDepartmentId)))
            throw new ArgumentException("Select available references from the current company.");
        if (input.IsDefault && (await templates.ListAsync(company, ct)).Any(x => x.IsDefault && x.Id != id))
            throw new InvalidOperationException("Clear the existing company default before setting a new one.");
        if (!id.HasValue) templates.Add(template);
        await templates.SaveAsync(ct);
        return TemplateView.From(template);
    }
}

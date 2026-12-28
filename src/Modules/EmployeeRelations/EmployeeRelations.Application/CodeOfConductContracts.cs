using System.ComponentModel.DataAnnotations;
using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsPolicyPermissions
{
    public const string PoliciesRead = "employee-relations.policies.read";
    public const string PoliciesManage = "employee-relations.policies.manage";
}

public sealed record ConductPolicyInput([Required] string Code, [Required] string Name, string? Description,
    [Required] DateOnly EffectiveFrom, DateOnly? EffectiveTo, [Required] string Title,
    [Required] string PolicyText, byte[]? RowVersion);

public sealed record ConductPolicyVersionResponse(Guid Id, int Version, string Title, string PolicyText,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, ConductPolicyVersionStatus Status,
    DateTime? PublishedAtUtc, DateTime CreatedAtUtc, byte[] RowVersion);

public sealed record ConductPolicyResponse(Guid Id, string Code, string Name, string? Description,
    ConductPolicyStatus Status, int CurrentVersion, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion,
    ConductPolicyVersionResponse[] Versions);

public sealed record ConductPolicyStatusInput([Required] ConductPolicyStatus Status, [Required] byte[] RowVersion);

public sealed record ViolationCategoryInput([Required] string Code, [Required] string Name, string? Description,
    Guid? SeverityLevelId, bool IsActive, byte[]? RowVersion);

public sealed record ViolationCategoryResponse(Guid Id, Guid? SeverityLevelId, string Code, string Name,
    string? Description, bool IsActive, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record ViolationCategoryStatusInput([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record PolicyOffenseInput([Required] string Code, [Required] string Name, string? Description,
    [Required] Guid ViolationCategoryId, Guid? PolicyId, Guid? PolicyVersionId, Guid? SeverityLevelId,
    Guid? RecommendedSanctionTypeId, [Required] DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    bool IsActive, byte[]? RowVersion);

public sealed record PolicyOffenseResponse(Guid Id, Guid ViolationCategoryId, Guid? PolicyId, Guid? PolicyVersionId,
    Guid? SeverityLevelId, Guid? RecommendedSanctionTypeId, string Code, string Name, string? Description,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive, DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record PolicyOffenseStatusInput([Required] bool? IsActive, [Required] byte[] RowVersion);

public interface ICodeOfConductRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
    Task<ConductPolicy[]> ListPoliciesAsync(Guid companyId, CancellationToken ct);
    Task<ConductPolicy?> GetPolicyAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> PolicyCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct);
    void AddPolicy(ConductPolicy policy);
    void AddPolicyVersion(ConductPolicyVersion version);
    Task<ViolationCategory[]> ListCategoriesAsync(Guid companyId, CancellationToken ct);
    Task<ViolationCategory?> GetCategoryAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> CategoryCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct);
    void AddCategory(ViolationCategory category);
    Task<PolicyOffense[]> ListOffensesAsync(Guid companyId, Guid? categoryId, CancellationToken ct);
    Task<PolicyOffense?> GetOffenseAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> OffenseCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct);
    void AddOffense(PolicyOffense offense);
}

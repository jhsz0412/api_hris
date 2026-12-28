using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public sealed class CodeOfConductService(IEmployeeRelationsAccess access, ICodeOfConductRepository repository)
{
    public async Task<ConductPolicyResponse[]> ListPoliciesAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesRead, false);
        return (await repository.ListPoliciesAsync(actor.CompanyId, ct)).Select(PolicyResponse).ToArray();
    }

    public async Task<ConductPolicyResponse> GetPolicyAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesRead, false);
        var policy = await repository.GetPolicyAsync(actor.CompanyId, id, false, ct)
            ?? throw new KeyNotFoundException("Code of Conduct policy not found.");
        return PolicyResponse(policy);
    }

    public async Task<ConductPolicyResponse> SavePolicyAsync(Guid? id, ConductPolicyInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesManage, true);
        ArgumentNullException.ThrowIfNull(input);
        var saved = await repository.WriteAsync(actor.CompanyId, "CodeOfConduct.Policies", async () =>
        {
            ConductPolicy? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetPolicyAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Code of Conduct policy not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
                if (existing.Status != ConductPolicyStatus.Draft)
                    throw new InvalidOperationException("Published or inactive policies cannot be edited directly; create a new policy revision.");
            }

            var policy = existing ?? new ConductPolicy { CompanyId = actor.CompanyId };
            policy.Code = input.Code;
            policy.Name = input.Name;
            policy.Description = input.Description;
            policy.EffectiveFrom = input.EffectiveFrom;
            policy.EffectiveTo = input.EffectiveTo;
            policy.Validate();
            if (await repository.PolicyCodeExistsAsync(actor.CompanyId, policy.NormalizedCode, id, ct))
                throw new InvalidOperationException("A Code of Conduct policy with this code already exists.");

            if (existing is null)
            {
                repository.AddPolicy(policy);
                var version = policy.CreateDraftVersion(input.Title, input.PolicyText);
                repository.AddPolicyVersion(version);
            }
            else
            {
                var version = policy.Versions.OrderByDescending(x => x.Version).FirstOrDefault()
                    ?? throw new InvalidOperationException("The draft policy has no policy version.");
                if (version.Status != ConductPolicyVersionStatus.Draft)
                    throw new InvalidOperationException("Only draft policy versions can be edited.");
                version.Title = input.Title;
                version.PolicyText = input.PolicyText;
                version.EffectiveFrom = input.EffectiveFrom;
                version.EffectiveTo = input.EffectiveTo;
                version.Validate();
            }
            return policy;
        }, ct);
        return PolicyResponse(saved);
    }

    public async Task<ConductPolicyResponse> PublishPolicyAsync(Guid id, ConductPolicyStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "CodeOfConduct.Policies", async () =>
        {
            var policy = await repository.GetPolicyAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Code of Conduct policy not found.");
            CheckVersion(policy.RowVersion, input.RowVersion);
            if (input.Status == ConductPolicyStatus.Published)
            {
                if (policy.Status != ConductPolicyStatus.Draft)
                    throw new InvalidOperationException("Only draft policies can be published.");
                var version = policy.Versions.Single(x => x.Version == policy.CurrentVersion);
                if (version.Status != ConductPolicyVersionStatus.Draft)
                    throw new InvalidOperationException("The current policy version is not a draft.");
                version.Status = ConductPolicyVersionStatus.Published;
                version.PublishedAtUtc = DateTime.UtcNow;
                policy.Status = ConductPolicyStatus.Published;
            }
            else if (input.Status == ConductPolicyStatus.Inactive)
            {
                if (policy.Status == ConductPolicyStatus.Draft)
                    throw new InvalidOperationException("Draft policies cannot be inactivated.");
                policy.Status = ConductPolicyStatus.Inactive;
                foreach (var version in policy.Versions.Where(x => x.Status == ConductPolicyVersionStatus.Published))
                    version.Status = ConductPolicyVersionStatus.Inactive;
            }
            else
                throw new ArgumentException("Policy status can only transition to Published or Inactive.");
            return policy;
        }, ct);
        return PolicyResponse(saved);
    }

    public async Task<ViolationCategoryResponse[]> ListCategoriesAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesRead, false);
        return (await repository.ListCategoriesAsync(actor.CompanyId, ct)).Select(CategoryResponse).ToArray();
    }

    public async Task<ViolationCategoryResponse> SaveCategoryAsync(Guid? id, ViolationCategoryInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "CodeOfConduct.Categories", async () =>
        {
            ViolationCategory? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetCategoryAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Violation category not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
            }
            var category = existing ?? new ViolationCategory { CompanyId = actor.CompanyId };
            category.Code = input.Code;
            category.Name = input.Name;
            category.Description = input.Description;
            category.SeverityLevelId = input.SeverityLevelId;
            category.IsActive = input.IsActive;
            category.Validate();
            if (await repository.CategoryCodeExistsAsync(actor.CompanyId, category.NormalizedCode, id, ct))
                throw new InvalidOperationException("A violation category with this code already exists.");
            if (existing is null) repository.AddCategory(category);
            return category;
        }, ct);
        return CategoryResponse(saved);
    }

    public async Task<PolicyOffenseResponse[]> ListOffensesAsync(Guid? categoryId, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesRead, false);
        return (await repository.ListOffensesAsync(actor.CompanyId, categoryId, ct)).Select(OffenseResponse).ToArray();
    }

    public async Task<PolicyOffenseResponse> SaveOffenseAsync(Guid? id, PolicyOffenseInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPolicyPermissions.PoliciesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "CodeOfConduct.Offenses", async () =>
        {
            PolicyOffense? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetOffenseAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Policy offense not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
            }
            var offense = existing ?? new PolicyOffense { CompanyId = actor.CompanyId };
            offense.Code = input.Code;
            offense.Name = input.Name;
            offense.Description = input.Description;
            offense.ViolationCategoryId = input.ViolationCategoryId;
            offense.PolicyId = input.PolicyId;
            offense.PolicyVersionId = input.PolicyVersionId;
            offense.SeverityLevelId = input.SeverityLevelId;
            offense.RecommendedSanctionTypeId = input.RecommendedSanctionTypeId;
            offense.EffectiveFrom = input.EffectiveFrom;
            offense.EffectiveTo = input.EffectiveTo;
            offense.IsActive = input.IsActive;
            offense.Validate();
            if (await repository.OffenseCodeExistsAsync(actor.CompanyId, offense.NormalizedCode, id, ct))
                throw new InvalidOperationException("A policy offense with this code already exists.");
            if (existing is null) repository.AddOffense(offense);
            return offense;
        }, ct);
        return OffenseResponse(saved);
    }

    private static ConductPolicyResponse PolicyResponse(ConductPolicy policy) =>
        new(policy.Id, policy.Code, policy.Name, policy.Description, policy.Status, policy.CurrentVersion,
            policy.EffectiveFrom, policy.EffectiveTo, policy.CreatedAtUtc, policy.UpdatedAtUtc, policy.RowVersion,
            policy.Versions.OrderByDescending(x => x.Version).Select(x =>
                new ConductPolicyVersionResponse(x.Id, x.Version, x.Title, x.PolicyText, x.EffectiveFrom,
                    x.EffectiveTo, x.Status, x.PublishedAtUtc, x.CreatedAtUtc, x.RowVersion)).ToArray());

    private static ViolationCategoryResponse CategoryResponse(ViolationCategory category) =>
        new(category.Id, category.SeverityLevelId, category.Code, category.Name, category.Description,
            category.IsActive, category.CreatedAtUtc, category.UpdatedAtUtc, category.RowVersion);

    private static PolicyOffenseResponse OffenseResponse(PolicyOffense offense) =>
        new(offense.Id, offense.ViolationCategoryId, offense.PolicyId, offense.PolicyVersionId,
            offense.SeverityLevelId, offense.RecommendedSanctionTypeId, offense.Code, offense.Name,
            offense.Description, offense.EffectiveFrom, offense.EffectiveTo, offense.IsActive,
            offense.CreatedAtUtc, offense.UpdatedAtUtc, offense.RowVersion);

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

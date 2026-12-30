using Benefits.Domain;

namespace Benefits.Application;

public sealed record BenefitStatutoryMembershipInput(Guid EmployeeId, BenefitStatutoryProgram Program);
public sealed record BenefitStatutoryMembershipUpdate(BenefitVerificationStatus VerificationStatus,
    string? RegistrationReference, DateOnly? RegistrationDate, string? EmployerCoverageContext,
    string? DocumentReference, string? Notes, byte[]? RowVersion);
public sealed record BenefitStatutoryMembershipView(Guid Id, Guid EmployeeId, string EmployeeName,
    string EmployeeNumber, BenefitStatutoryProgram Program, Guid? GovernmentIdentificationId,
    string? GovernmentIdNumber, string? GovernmentIdMasked, DateOnly? GovernmentIdExpiry,
    BenefitVerificationStatus VerificationStatus, string? RegistrationReference, DateOnly? RegistrationDate,
    string? EmployerCoverageContext, string? DocumentReference, string? Notes, DateTime? VerifiedAtUtc,
    Guid? VerifiedByUserId, byte[] RowVersion);
public sealed record BenefitMembershipReveal(string Number);

public sealed class BenefitStatutoryMembershipService(IBenefitEligibilityStore store, IBenefitsAccess access,
    IBenefitsDirectory directory, TimeProvider clock)
{
    public async Task<BenefitStatutoryMembershipView[]> ListAsync(Guid? employeeId, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.MembershipsRead, false);
        if (employeeId is Guid id)
            _ = await directory.EmploymentAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        return await ViewAsync(actor, employeeId, ct);
    }

    public async Task<BenefitStatutoryMembershipView[]> ListOwnAsync(CancellationToken ct)
    {
        var actor = access.RequireOwn(BenefitsPermissions.SelfOwn);
        if (actor.EmployeeId is not Guid employeeId) throw new UnauthorizedAccessException();
        var rows = await ViewAsync(actor with { Sensitive = false }, employeeId, ct);
        return rows.Select(row => row with
        {
            Notes = null, DocumentReference = null, VerifiedByUserId = null, GovernmentIdentificationId = null,
            EmployerCoverageContext = null, RegistrationReference = null
        }).ToArray();
    }

    public async Task<BenefitMembershipReveal> RevealAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.MembershipsRead, false);
        if (!actor.Sensitive) throw new UnauthorizedAccessException();
        var membership = await store.MembershipAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        var governmentId = await ResolveGovernmentIdAsync(actor.CompanyId, membership.EmployeeId, membership.Program,
            membership.GovernmentIdentificationId, ct) ?? throw new KeyNotFoundException();
        await store.RecordMembershipRevealAsync(actor.CompanyId, membership.Id, actor.UserId, ct);
        return new(governmentId.Number);
    }

    public async Task<BenefitStatutoryMembershipView> CreateAsync(BenefitStatutoryMembershipInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.MembershipsManage, true);
        var employment = await directory.EmploymentAsync(actor.CompanyId, input.EmployeeId, ct)
            ?? throw new ArgumentException("Select an employee from this company.");
        if (await store.MembershipExistsAsync(actor.CompanyId, input.EmployeeId, input.Program, null, ct))
            throw new InvalidOperationException("A membership record already exists for this employee and program.");
        var governmentId = await ResolveGovernmentIdAsync(actor.CompanyId, input.EmployeeId, input.Program, null, ct);
        var membership = new BenefitStatutoryMembership(actor.CompanyId, input.EmployeeId, input.Program,
            governmentId?.Id);
        store.Add(membership);
        await store.SaveAsync(ct);
        return await ToViewAsync(actor, membership, employment, ct);
    }

    public async Task<BenefitStatutoryMembershipView> UpdateAsync(Guid id, BenefitStatutoryMembershipUpdate input,
        CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.MembershipsManage, true);
        var membership = await store.MembershipAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (input.RowVersion is null || !membership.RowVersion.SequenceEqual(input.RowVersion))
            throw new InvalidOperationException("Record changed. Reload and try again.");
        if (!actor.Sensitive && (input.EmployerCoverageContext is not null || input.DocumentReference is not null ||
            input.Notes is not null))
            throw new UnauthorizedAccessException();
        membership.UpdateMetadata(input.VerificationStatus, input.RegistrationReference, input.RegistrationDate,
            actor.Sensitive ? input.EmployerCoverageContext : membership.EmployerCoverageContext,
            actor.Sensitive ? input.DocumentReference : membership.DocumentReference,
            actor.Sensitive ? input.Notes : membership.Notes, actor.UserId, clock.GetUtcNow());
        if (membership.GovernmentIdentificationId is null)
        {
            var governmentId = await ResolveGovernmentIdAsync(actor.CompanyId, membership.EmployeeId,
                membership.Program, null, ct);
            if (governmentId is not null) membership.LinkGovernmentId(governmentId.Id);
        }
        await store.SaveAsync(ct);
        var employment = await directory.EmploymentAsync(actor.CompanyId, membership.EmployeeId, ct)
            ?? throw new KeyNotFoundException();
        return await ToViewAsync(actor, membership, employment, ct);
    }

    private async Task<BenefitStatutoryMembershipView[]> ViewAsync(BenefitsActor actor, Guid? employeeId,
        CancellationToken ct)
    {
        var memberships = await store.MembershipsAsync(actor.CompanyId, employeeId, ct);
        var employments = (await directory.EmploymentsAsync(actor.CompanyId, ct)).ToDictionary(x => x.EmployeeId);
        var result = new List<BenefitStatutoryMembershipView>(memberships.Length);
        foreach (var membership in memberships.OrderBy(x => x.EmployeeId).ThenBy(x => x.Program))
        {
            if (!employments.TryGetValue(membership.EmployeeId, out var employment)) continue;
            result.Add(await ToViewAsync(actor, membership, employment, ct));
        }
        return result.ToArray();
    }

    private async Task<BenefitStatutoryMembershipView> ToViewAsync(BenefitsActor actor,
        BenefitStatutoryMembership membership, BenefitEmployment employment, CancellationToken ct)
    {
        var ids = await directory.GovernmentIdsAsync(actor.CompanyId, membership.EmployeeId, ct);
        var governmentId = ids.FirstOrDefault(x => x.Id == membership.GovernmentIdentificationId)
            ?? ResolveGovernmentId(ids, membership.Program);
        return new(membership.Id, membership.EmployeeId, employment.FullName, employment.EmployeeNumber,
            membership.Program, actor.Sensitive ? governmentId?.Id : null, null,
            governmentId is null ? null : Mask(governmentId.Number),
            governmentId?.ExpiryDate, membership.VerificationStatus, membership.RegistrationReference,
            membership.RegistrationDate, actor.Sensitive ? membership.EmployerCoverageContext : null,
            actor.Sensitive ? membership.DocumentReference : null, actor.Sensitive ? membership.Notes : null,
            membership.VerifiedAtUtc, membership.VerifiedByUserId, membership.RowVersion);
    }

    private async Task<BenefitGovernmentId?> ResolveGovernmentIdAsync(Guid company, Guid employeeId,
        BenefitStatutoryProgram program, Guid? existingId, CancellationToken ct)
    {
        var ids = await directory.GovernmentIdsAsync(company, employeeId, ct);
        return ids.FirstOrDefault(x => x.Id == existingId) ?? ResolveGovernmentId(ids, program);
    }

    private static BenefitGovernmentId? ResolveGovernmentId(IEnumerable<BenefitGovernmentId> ids,
        BenefitStatutoryProgram program)
    {
        var type = ProgramIdType(program);
        if (type is null) return null;
        return ids.FirstOrDefault(x => Normalize(x.IdType) == type);
    }

    private static string? ProgramIdType(BenefitStatutoryProgram program) => program switch
    {
        BenefitStatutoryProgram.Sss => "SSS",
        BenefitStatutoryProgram.PhilHealth => "PHILHEALTH",
        BenefitStatutoryProgram.PagIbig => "PAGIBIG",
        _ => null
    };

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string Mask(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length <= 4) return new string('•', Math.Max(4, trimmed.Length));
        return new string('•', trimmed.Length - 4) + trimmed[^4..];
    }
}

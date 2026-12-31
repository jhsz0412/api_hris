using Overtime.Domain;

namespace Overtime.Application;

public static partial class OvertimePermissions
{
    public const string PoliciesRead = "overtime.policies.read";
    public const string PoliciesManage = "overtime.policies.manage";
}

public sealed record OvertimeActor(Guid CompanyId, Guid UserId, Guid? EmployeeId);

public interface IOvertimeAccess
{
    OvertimeActor Require(string permission, bool write);
}

public partial interface IOvertimeStore
{
    Task<OvertimePolicyRevision[]> PoliciesAsync(Guid company, CancellationToken ct);
    Task<OvertimePolicyRevision?> PolicyAtAsync(Guid company, DateOnly date, CancellationToken ct);
    Task<T> WriteAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct);
    Task<T> WriteWithScheduleAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct) =>
        WriteAsync(company, action, ct);
    void Add(OvertimePolicyRevision revision);
}

public sealed record OvertimePolicyChoice(Guid Id, string Name);
public sealed record OvertimePolicyOptions(OvertimePolicyChoice[] EmploymentTypes, OvertimePolicyChoice[] EmploymentStatuses,
    OvertimePolicyChoice[] LeaveTypes);

public interface IOvertimePolicyDirectory
{
    Task<OvertimePolicyOptions> OptionsAsync(Guid company, CancellationToken ct);
}

public sealed record PublishOvertimePolicy(Guid OperationId, string Name, DateOnly EffectiveFrom, OvertimeRules Rules);
public sealed record OvertimePolicyView(Guid Id, string Name, DateOnly? EffectiveFrom, OvertimeRules Rules);

public sealed class OvertimePolicyService(IOvertimeAccess access, IOvertimeStore store, IOvertimePolicyDirectory directory)
{
    public async Task<OvertimePolicyView[]> ListAsync(CancellationToken ct) =>
        (await store.PoliciesAsync(access.Require(OvertimePermissions.PoliciesRead, false).CompanyId, ct)).Select(ToView).ToArray();

    public Task<OvertimePolicyOptions> OptionsAsync(CancellationToken ct) =>
        directory.OptionsAsync(access.Require(OvertimePermissions.PoliciesRead, false).CompanyId, ct);

    public Task<OvertimePolicyView> PublishAsync(PublishOvertimePolicy input, CancellationToken ct)
    {
        var company = access.Require(OvertimePermissions.PoliciesManage, true).CompanyId;
        var revision = OvertimePolicyRevision.Publish(company, input.OperationId, input.Name, input.EffectiveFrom, input.Rules);
        return store.WriteAsync(company, async () =>
        {
            var existing = await store.PoliciesAsync(company, ct);
            var replay = existing.SingleOrDefault(x => x.Id == revision.Id);
            if (replay is not null)
            {
                if (replay.Name != revision.Name || replay.EffectiveFrom != revision.EffectiveFrom || replay.RulesJson != revision.RulesJson)
                    throw new InvalidOperationException("This operation ID was used for a different policy revision.");
                return ToView(replay);
            }
            if (existing.Any(x => x.EffectiveFrom == revision.EffectiveFrom))
                throw new InvalidOperationException("A revision is already published for that effective date.");

            var rules = revision.Rules();
            var options = await directory.OptionsAsync(company, ct);
            if (rules.EmploymentTypeIds.Except(options.EmploymentTypes.Select(x => x.Id)).Any() ||
                rules.EmploymentStatusIds.Except(options.EmploymentStatuses.Select(x => x.Id)).Any())
                throw new ArgumentException("Select employment classifications available in this company.");
            if (rules.Cto is not null && !options.LeaveTypes.Any(x => x.Id == rules.Cto.LeaveTypeId))
                throw new ArgumentException("Select an active, balance-tracked Leave type in this company.");
            store.Add(revision);
            return ToView(revision);
        }, ct);
    }

    private static OvertimePolicyView ToView(OvertimePolicyRevision revision) =>
        new(revision.Id, revision.Name, revision.EffectiveFrom, revision.Rules());
}

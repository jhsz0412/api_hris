using Benefits.Domain;

namespace Benefits.Application;

public sealed record MyBenefitsView(Guid EmployeeId, string EmployeeName, DateOnly Today,
    BenefitEligiblePlanView[] Plans, BenefitEnrollmentView[] Enrollments, BenefitEntitlementView[] Entitlements,
    BenefitStatutoryMembershipView[] Memberships, BenefitDependent[] Dependents, BenefitRequestView[] Requests);

public sealed class MyBenefitsService(IBenefitsAccess access, IBenefitsDirectory directory,
    BenefitEligibilityService eligibility, BenefitStatutoryMembershipService memberships,
    BenefitEnrollmentService enrollments, BenefitEntitlementService entitlements,
    IBenefitEnrollmentStore enrollmentStore, IBenefitRequestStore requestStore, IBenefitEvidence evidence)
{
    public async Task<MyBenefitsView> GetAsync(CancellationToken ct)
    {
        var actor = access.RequireOwn(BenefitsPermissions.SelfOwn);
        var employee = actor.EmployeeId!.Value;
        var profile = await directory.ProfileAsync(actor.CompanyId, employee, ct) ?? throw new KeyNotFoundException();
        var today = await directory.TodayAsync(actor.CompanyId, ct);
        return new(employee, profile.Employment.FullName, today,
            await eligibility.DiscoverOwnAsync(ct),
            await enrollments.ListOwnAsync(actor, ct),
            await entitlements.ListOwnAsync(actor, today, ct),
            await memberships.ListOwnAsync(ct),
            profile.Dependents.Where(x => x.IsDependent).ToArray(),
            (await requestStore.RequestsAsync(actor.CompanyId, employee, null, ct))
                .Select(row => BenefitRequestService.ViewForActor(row, actor, true)).ToArray());
    }

    public async Task<BenefitEvidence[]> EvidenceAsync(CancellationToken ct)
    {
        var actor = access.RequireOwn(BenefitsPermissions.SelfOwn);
        return await evidence.ListAsync(actor.EmployeeId!.Value, true, ct);
    }

    public async Task<BenefitRequestEventView[]> RequestHistoryAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireOwn(BenefitsPermissions.SelfOwn);
        var request = await requestStore.RequestAsync(actor.CompanyId, id, false, ct);
        if (request is null || request.EmployeeId != actor.EmployeeId) throw new KeyNotFoundException();
        return (await requestStore.EventsAsync(actor.CompanyId, id, ct))
            .Select(row => new BenefitRequestEventView(row.Action, row.Status, row.OccurredAtUtc)).ToArray();
    }

    public async Task<BenefitEnrollmentHistoryView[]> EnrollmentHistoryAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireOwn(BenefitsPermissions.SelfOwn);
        var enrollment = await enrollmentStore.EnrollmentAsync(actor.CompanyId, id, ct);
        if (enrollment is null || enrollment.EmployeeId != actor.EmployeeId) throw new KeyNotFoundException();
        return (await enrollmentStore.HistoryAsync(actor.CompanyId, id, ct))
            .Select(row => BenefitEnrollmentHistoryView.From(row) with
            { ActorUserId = null, Details = null, Reason = null }).ToArray();
    }
}

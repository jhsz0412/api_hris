using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/entitlements")]
public sealed class BenefitEntitlementsController(BenefitEntitlementService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.EntitlementsRead;
    private const string Manage = "permission:" + BenefitsPermissions.EntitlementsManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitEntitlementView[]> List([FromQuery] Guid? enrollmentId, [FromQuery] Guid? employeeId,
        [FromQuery] Guid? planId, CancellationToken ct) =>
        service.ListAsync(enrollmentId, employeeId, planId, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<BenefitEntitlementView> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:guid}/ledger"), Authorize(Policy = Read)]
    public Task<BenefitLedgerEntryView[]> Ledger(Guid id, CancellationToken ct) => service.LedgerAsync(id, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<BenefitEntitlementView> Create(BenefitEntitlementInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitEntitlementView> Update(Guid id, BenefitEntitlementUpdateInput input, CancellationToken ct) =>
        service.UpdateAsync(id, input, ct);

    [HttpPost("{id:guid}/periods/ensure"), Authorize(Policy = Manage)]
    public Task<BenefitEntitlementView> EnsurePeriods(Guid id, [FromBody] BenefitPeriodEnsureInput? input,
        CancellationToken ct) => service.EnsurePeriodsAsync(id, input, ct);

    [HttpPost("{id:guid}/adjustments"), Authorize(Policy = Manage)]
    public Task<BenefitLedgerEntryView> Adjust(Guid id, BenefitAdjustmentInput input, CancellationToken ct) =>
        service.AdjustAsync(id, input, ct);

    [HttpPost("{id:guid}/reservations"), Authorize(Policy = Manage)]
    public Task<BenefitLedgerEntryView> Reserve(Guid id, BenefitReservationInput input, CancellationToken ct) =>
        service.ReserveAsync(id, input, ct);

    [HttpPost("{id:guid}/reservations/{reservationId:guid}/utilize"), Authorize(Policy = Manage)]
    public Task<BenefitLedgerEntryView> Utilize(Guid id, Guid reservationId, BenefitReservationActionInput input,
        CancellationToken ct) => service.UtilizeAsync(id, reservationId, input, ct);

    [HttpPost("{id:guid}/reservations/{reservationId:guid}/release"), Authorize(Policy = Manage)]
    public Task<BenefitLedgerEntryView> Release(Guid id, Guid reservationId, BenefitReservationActionInput input,
        CancellationToken ct) => service.ReleaseAsync(id, reservationId, input, ct);

    [HttpPost("{id:guid}/utilizations/{utilizationId:guid}/reverse"), Authorize(Policy = Manage)]
    public Task<BenefitLedgerEntryView> Reverse(Guid id, Guid utilizationId, BenefitReversalInput input,
        CancellationToken ct) => service.ReverseAsync(id, utilizationId, input, ct);
}

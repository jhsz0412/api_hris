using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Overtime.Application;

namespace Overtime.Presentation;

[ApiController]
[Route("api/overtime/compensation")]
public sealed class OvertimeCompensationController(OvertimeCompensationService service) : ControllerBase
{
    [HttpGet("payroll"), Authorize(Policy = "permission:" + OvertimePermissions.PayrollManage)]
    public Task<OvertimePayHandoff[]> PendingPayroll(int offset, CancellationToken ct) => service.PendingPayrollAsync(offset, ct);

    [HttpGet("{verification:guid}"), Authorize(Policy = "permission:" + OvertimePermissions.CompensationRead)]
    public Task<OvertimeCompensationView[]> History(Guid verification, CancellationToken ct) => service.HistoryAsync(verification, ct);

    [HttpPost("{verification:guid}"), Authorize(Policy = "permission:" + OvertimePermissions.CompensationManage)]
    public Task<OvertimeCompensationView> Prepare(Guid verification, PrepareOvertimeCompensation input, CancellationToken ct) =>
        service.PrepareAsync(verification, input, ct);

    [HttpPost("{verification:guid}/{disposition:guid}"), Authorize]
    public Task<OvertimeCompensationView> Change(Guid verification, Guid disposition, UpdateOvertimeCompensation input, CancellationToken ct) =>
        service.ChangeAsync(verification, disposition, input, ct);
}

using Leave.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leave.Presentation.Controllers;

[ApiController, Route("api/leave/balances")]
public sealed class LeaveBalancesController(LeaveBalanceService service, LeaveCreditService credits) : ControllerBase
{
    [HttpGet("me"), Authorize(Policy = "permission:" + LeavePermissions.BalancesRead)]
    public Task<LeaveBalanceResponse[]> My(CancellationToken ct) => service.MyBalancesAsync(ct);

    [HttpGet("me/history"), Authorize(Policy = "permission:" + LeavePermissions.BalancesRead)]
    public Task<LeaveLedgerEntryResponse[]> MyHistory([FromQuery] Guid leaveTypeId, [FromQuery] Guid leavePeriodId,
        CancellationToken ct) => service.MyHistoryAsync(leaveTypeId, leavePeriodId, ct);

    [HttpGet, Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeaveBalanceResponse[]> List([FromQuery] Guid? employeeId, [FromQuery] Guid? leaveTypeId,
        [FromQuery] Guid? leavePeriodId, CancellationToken ct) =>
        service.ListBalancesAsync(employeeId, leaveTypeId, leavePeriodId, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeaveBalanceOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("periods"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeavePeriodResponse[]> Periods([FromQuery] Guid? leaveTypeId, CancellationToken ct) =>
        service.PeriodsAsync(leaveTypeId, ct);

    [HttpPost("periods"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeavePeriodResponse> CreatePeriod(LeavePeriodInput input, CancellationToken ct) =>
        service.SavePeriodAsync(null, input, ct);

    [HttpPut("periods/{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeavePeriodResponse> UpdatePeriod(Guid id, LeavePeriodInput input, CancellationToken ct) =>
        service.SavePeriodAsync(id, input, ct);

    [HttpDelete("periods/{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public async Task<IActionResult> DeletePeriod(Guid id, [FromQuery] string? rowVersion, CancellationToken ct)
    {
        byte[]? version = null;
        if (rowVersion is not null)
        {
            try
            {
                version = Convert.FromBase64String(rowVersion);
            }
            catch (FormatException)
            {
                throw new ArgumentException("The row version is invalid.");
            }
        }
        await service.DeletePeriodAsync(id, version, ct);
        return NoContent();
    }

    [HttpPost("grants"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeaveBalanceMutationResponse> Grant(LeaveGrantInput input, CancellationToken ct) =>
        service.GrantAsync(input, ct);

    [HttpPost("adjustments"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeaveBalanceMutationResponse> Adjust(LeaveAdjustmentInput input, CancellationToken ct) =>
        service.AdjustAsync(input, ct);

    [HttpPost("credits/preview"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeaveCreditResult[]> PreviewCredits(LeaveCreditInput input, CancellationToken ct) =>
        credits.RunAsync(input, false, ct);

    [HttpPost("credits/execute"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeaveCreditResult[]> ExecuteCredits(LeaveCreditInput input, CancellationToken ct) =>
        credits.RunAsync(input, true, ct);

    [HttpGet("history"), Authorize(Policy = "permission:" + LeavePermissions.BalancesManage)]
    public Task<LeaveLedgerEntryResponse[]> History([FromQuery] Guid? employeeId, [FromQuery] Guid? leaveTypeId,
        [FromQuery] Guid? leavePeriodId, [FromQuery] int? take, CancellationToken ct) =>
        service.HistoryAsync(employeeId, leaveTypeId, leavePeriodId, take, ct);
}

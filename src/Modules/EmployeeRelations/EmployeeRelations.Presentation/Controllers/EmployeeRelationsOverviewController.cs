using EmployeeRelations.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations")]
public sealed class EmployeeRelationsOverviewController(EmployeeRelationsOverviewService service) : ControllerBase
{
    [HttpGet("overview"), Authorize(Policy = "permission:" + EmployeeRelationsOverviewPermissions.OverviewRead)]
    public Task<EmployeeRelationsOverviewResponse> Overview(CancellationToken ct) => service.OverviewAsync(ct);

    [HttpGet("history"), Authorize(Policy = "permission:" + EmployeeRelationsOverviewPermissions.HistoryRead)]
    public Task<EmployeeRelationsHistoryEntry[]> History([FromQuery] Guid? employeeId, CancellationToken ct) =>
        service.HistoryAsync(employeeId, ct);
}

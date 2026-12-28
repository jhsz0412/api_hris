using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonnelManagement.Application;

namespace PersonnelManagement.Presentation.Controllers;

[ApiController, Route("api/personnel")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PersonnelOverviewController(PersonnelOverviewService service) : ControllerBase
{
    [HttpGet("overview"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.OverviewRead)]
    public Task<PersonnelOverviewResponse> Overview([FromQuery] PersonnelOverviewFilter filter, CancellationToken ct) =>
        service.OverviewAsync(filter, ct);

    [HttpGet("history"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.HistoryRead)]
    public Task<EmploymentHistoryEntry[]> History([FromQuery] EmploymentHistoryFilter filter, CancellationToken ct) =>
        service.HistoryAsync(filter, ct);
}

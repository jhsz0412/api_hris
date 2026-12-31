using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timekeeping.Application;

namespace Timekeeping.Presentation;

[ApiController, Route("api/timekeeping/expected-work")]
public sealed class ExpectedWorkController(ExpectedWorkService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + TimekeepingPermissions.AttendanceRead)]
    public Task<ExpectedWorkResponse> List([FromQuery] ExpectedWorkQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);
}

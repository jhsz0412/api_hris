using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timekeeping.Application;

namespace Timekeeping.Presentation;

[ApiController, Route("api/timekeeping/attendance")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RawAttendanceController(RawAttendanceService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + TimekeepingPermissions.AttendanceRead)]
    public Task<RawAttendancePageResponse> List([FromQuery] RawAttendanceQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + TimekeepingPermissions.AttendanceRead)]
    public Task<RawAttendanceOptionsResponse> Options(CancellationToken ct) =>
        service.OptionsAsync(ct);
}

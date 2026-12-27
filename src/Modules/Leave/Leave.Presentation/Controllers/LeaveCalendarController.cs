using Leave.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leave.Presentation.Controllers;

[ApiController, Route("api/leave/calendar")]
public sealed class LeaveCalendarController(LeaveCalendarService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + LeavePermissions.CalendarRead)]
    public Task<LeaveCalendarResponse> Get(CancellationToken ct) => service.GetAsync(ct);

    [HttpPut("workweek"), Authorize(Policy = "permission:" + LeavePermissions.CalendarManage)]
    public Task<LeaveWorkweekResponse> SaveWorkweek(LeaveWorkweekInput input, CancellationToken ct) =>
        service.SaveWorkweekAsync(input, ct);

    [HttpPost("holidays"), Authorize(Policy = "permission:" + LeavePermissions.CalendarManage)]
    public Task<LeaveHolidayResponse> AddHoliday(LeaveHolidayInput input, CancellationToken ct) =>
        service.AddHolidayAsync(input, ct);

    [HttpPut("holidays/{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.CalendarManage)]
    public Task<LeaveHolidayResponse> UpdateHoliday(Guid id, LeaveHolidayInput input, CancellationToken ct) =>
        service.UpdateHolidayAsync(id, input, ct);

    [HttpDelete("holidays/{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.CalendarManage)]
    public async Task<IActionResult> DeleteHoliday(Guid id, [FromQuery] string? rowVersion, CancellationToken ct)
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
        await service.DeleteHolidayAsync(id, version, ct);
        return NoContent();
    }
}

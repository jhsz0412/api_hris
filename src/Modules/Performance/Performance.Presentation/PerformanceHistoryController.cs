using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;

namespace Performance.Presentation;

[ApiController, Route("api/performance")]
public sealed class PerformanceHistoryController(PerformanceHistoryService service, PerformanceSourceService sources) : ControllerBase
{
    [HttpGet("overview"), Authorize(Policy = "permission:" + PerformancePermissions.OverviewRead)]
    public Task<PerformanceOverviewData> Overview(Guid? period, Guid? department, CancellationToken ct) =>
        service.OverviewAsync(period, department, ct);

    [HttpGet("history/{employee:guid}"), Authorize(Policy = "permission:" + PerformancePermissions.HistoryRead)]
    public Task<PerformanceEmployeeHistory> Employee(Guid employee, CancellationToken ct) => service.EmployeeAsync(employee, ct);

    [HttpGet("evaluations/{id:guid}/sources"), Authorize(Policy = "permission:" + PerformancePermissions.EvaluationsManage)]
    public Task<PerformanceSourceView> Sources(Guid id, CancellationToken ct) => sources.ReadAsync(id, ct);

    [HttpPost("evaluations/{id:guid}/sources"), Authorize(Policy = "permission:" + PerformancePermissions.EvaluationsManage)]
    public Task<Guid> SaveSource(Guid id, PerformanceSourceCommand input, CancellationToken ct) => sources.CommandAsync(id, input, ct);
}

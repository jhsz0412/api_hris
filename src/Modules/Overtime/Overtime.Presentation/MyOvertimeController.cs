using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Overtime.Application;
using Overtime.Domain;

namespace Overtime.Presentation;

[ApiController, Route("api/overtime/mine"), Authorize(Policy = "permission:" + OvertimePermissions.SelfOwn)]
public sealed class MyOvertimeController(OvertimeRequestService requests, MyOvertimeActivity activity) : ControllerBase
{
    [HttpGet]
    public Task<OvertimeRequestRow[]> List(DateOnly? from, DateOnly? to, OvertimeRequestState? state, int offset, CancellationToken ct) =>
        requests.ListAsync(from, to, state, offset, ct, self: true);

    [HttpGet("{id:guid}")]
    public Task<OvertimeRequestView> Get(Guid id, CancellationToken ct) => requests.GetAsync(id, ct, self: true);

    [HttpGet("options")]
    public Task<OvertimeEmployeeChoice[]> Options(CancellationToken ct) => requests.OptionsAsync(ct, self: true);

    [HttpGet("context")]
    public Task<MyOvertimeContext> Context(DateOnly workDate, CancellationToken ct) => activity.ContextAsync(workDate, ct);

    [HttpGet("activity")]
    public Task<MyOvertimeActivityRow[]> Activity(DateOnly? from, DateOnly? to, CancellationToken ct) => activity.ListAsync(from, to, ct);

    [HttpGet("evidence/{employee:guid}")]
    public Task<OvertimeEvidenceChoice[]> Evidence(Guid employee, CancellationToken ct) => requests.EvidenceAsync(employee, ct, self: true);

    [HttpPost("preview")]
    public Task<OvertimePreview> Preview(Guid? requestId, OvertimeDraft input, CancellationToken ct) => requests.PreviewAsync(requestId, input, ct, self: true);

    [HttpPut("{id:guid}")]
    public Task<OvertimeRequestView> Save(Guid id, OvertimeDraftWrite input, CancellationToken ct) => requests.SaveAsync(id, input, ct, self: true);

    [HttpPost("{id:guid}/submit")]
    public Task<OvertimeRequestView> Submit(Guid id, OvertimeAction input, CancellationToken ct) => requests.SubmitAsync(id, input, ct, self: true);

    [HttpPost("{id:guid}/withdraw")]
    public Task<OvertimeRequestView> Withdraw(Guid id, OvertimeAction input, CancellationToken ct) => requests.WithdrawAsync(id, input, ct, self: true);
}

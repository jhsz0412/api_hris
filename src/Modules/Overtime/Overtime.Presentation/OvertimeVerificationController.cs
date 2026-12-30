using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Overtime.Application;

namespace Overtime.Presentation;

[ApiController]
[Route("api/overtime/verification")]
public sealed class OvertimeVerificationController(OvertimeVerificationService service) : ControllerBase
{
    private const string Read = "permission:" + OvertimePermissions.VerificationRead;
    private const string Manage = "permission:" + OvertimePermissions.VerificationManage;
    private const string Review = "permission:" + OvertimePermissions.VerificationReview;

    [HttpGet, Authorize(Policy = Read)]
    public Task<OvertimeVerificationRow[]> Queue(DateOnly? from, DateOnly? to, Guid? employee, string? view, int offset, CancellationToken ct) =>
        service.QueueAsync(from, to, offset, ct, employee, view);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<OvertimeVerificationDetail> Detail(Guid id, CancellationToken ct) => service.DetailAsync(id, ct);

    [HttpGet("options"), Authorize(Policy = Manage)]
    public Task<OvertimeEmployeeChoice[]> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("punches/{employee:guid}"), Authorize(Policy = Read)]
    public Task<OvertimePunch[]> Punches(Guid employee, DateOnly date, CancellationToken ct) => service.PunchesAsync(employee, date, ct);

    [HttpGet("documents/{employee:guid}"), Authorize(Policy = Manage)]
    public Task<OvertimeEvidenceChoice[]> Documents(Guid employee, CancellationToken ct) => service.DocumentsAsync(employee, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<OvertimeVerificationView> Record(Guid id, OvertimeVerificationInput input, CancellationToken ct) =>
        service.RecordAsync(id, input with { ResolveReview = false }, ct);

    [HttpPost("{id:guid}/resolve"), Authorize(Policy = Review)]
    public Task<OvertimeVerificationView> Resolve(Guid id, OvertimeVerificationInput input, CancellationToken ct) =>
        service.RecordAsync(id, input with { ResolveReview = true }, ct);

    [HttpPost("{id:guid}/reopen"), Authorize(Policy = Review)]
    public Task<OvertimeVerificationView> Reopen(Guid id, OvertimeReopenInput input, CancellationToken ct) => service.ReopenAsync(id, input, ct);
}

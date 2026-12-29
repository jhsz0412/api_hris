using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;

namespace Performance.Presentation;

[ApiController]
[Route("api/performance/templates")]
public sealed class PerformanceTemplatesController(EvaluationTemplateService service) : ControllerBase
{
    private const string Read = "permission:" + PerformancePermissions.TemplatesRead;
    private const string Manage = "permission:" + PerformancePermissions.TemplatesManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<PerformanceTemplateView[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("options"), Authorize(Policy = Read)]
    public Task<PerformanceApplicability> Options(CancellationToken ct) => service.ApplicabilityAsync(ct);

    [HttpGet("{id:guid}/revisions"), Authorize(Policy = Read)]
    public Task<PerformanceRevisionView[]> Revisions(Guid id, CancellationToken ct) => service.RevisionsAsync(id, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<PerformanceTemplateView> Create(PerformanceTemplateInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<PerformanceTemplateView> Update(Guid id, PerformanceTemplateInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/publish"), Authorize(Policy = Manage)]
    public Task<PerformanceTemplateView> Publish(Guid id, PerformanceTemplateAction input, CancellationToken ct) =>
        service.PublishAsync(id, input, ct);

    [HttpPost("{id:guid}/deactivate"), Authorize(Policy = Manage)]
    public Task<PerformanceTemplateView> Deactivate(Guid id, PerformanceTemplateAction input, CancellationToken ct) =>
        service.DeactivateAsync(id, input, ct);

    [HttpGet("scales"), Authorize(Policy = Read)]
    public Task<PerformanceScaleView[]> Scales(CancellationToken ct) => service.ScalesAsync(ct);

    [HttpPost("scales"), Authorize(Policy = Manage)]
    public Task<PerformanceScaleView> CreateScale(PerformanceScaleInput input, CancellationToken ct) =>
        service.SaveScaleAsync(null, input, ct);

    [HttpPut("scales/{id:guid}"), Authorize(Policy = Manage)]
    public Task<PerformanceScaleView> UpdateScale(Guid id, PerformanceScaleInput input, CancellationToken ct) =>
        service.SaveScaleAsync(id, input, ct);

    [HttpGet("types"), Authorize(Policy = Read)]
    public Task<PerformanceTypeView[]> Types(CancellationToken ct) => service.TypesAsync(ct);

    [HttpPost("types"), Authorize(Policy = Manage)]
    public Task<PerformanceTypeView> CreateType(PerformanceTypeInput input, CancellationToken ct) =>
        service.SaveTypeAsync(null, input, ct);

    [HttpPut("types/{id:guid}"), Authorize(Policy = Manage)]
    public Task<PerformanceTypeView> UpdateType(Guid id, PerformanceTypeInput input, CancellationToken ct) =>
        service.SaveTypeAsync(id, input, ct);
}

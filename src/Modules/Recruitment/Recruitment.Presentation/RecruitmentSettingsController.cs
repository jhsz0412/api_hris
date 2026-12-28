using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Presentation;

[ApiController]
[Route("api/recruitment/settings")]
public sealed class RecruitmentSettingsController(RecruitmentSettingsService service) : ControllerBase
{
    private const string Read = "permission:" + RecruitmentPermissions.SettingsRead;
    private const string Manage = "permission:" + RecruitmentPermissions.SettingsManage;

    [HttpGet("references/{kind}"), Authorize(Policy = Read)]
    public Task<ReferenceResponse[]> References(ReferenceKind kind, CancellationToken ct) => service.ListReferencesAsync(kind, ct);

    [HttpPost("references/{kind}"), Authorize(Policy = Manage)]
    public Task<ReferenceResponse> CreateReference(ReferenceKind kind, ReferenceInput input, CancellationToken ct) =>
        service.SaveReferenceAsync(kind, null, input, ct);

    [HttpPut("references/{kind}/{id:guid}"), Authorize(Policy = Manage)]
    public Task<ReferenceResponse> UpdateReference(ReferenceKind kind, Guid id, ReferenceInput input, CancellationToken ct) =>
        service.SaveReferenceAsync(kind, id, input, ct);

    [HttpGet("pipelines"), Authorize(Policy = Read)]
    public Task<PipelineResponse[]> Pipelines(CancellationToken ct) => service.ListPipelinesAsync(ct);

    [HttpPost("pipelines"), Authorize(Policy = Manage)]
    public Task<PipelineResponse> CreatePipeline(PipelineInput input, CancellationToken ct) => service.SavePipelineAsync(null, input, ct);

    [HttpPut("pipelines/{id:guid}"), Authorize(Policy = Manage)]
    public Task<PipelineResponse> UpdatePipeline(Guid id, PipelineInput input, CancellationToken ct) => service.SavePipelineAsync(id, input, ct);
}

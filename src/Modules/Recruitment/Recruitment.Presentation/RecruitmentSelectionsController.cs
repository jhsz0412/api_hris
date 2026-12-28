using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/selections")]
public sealed class RecruitmentSelectionsController(CandidateSelectionService service) : ControllerBase
{
    [HttpGet("options"), Authorize(Policy = "permission:" + RecruitmentPermissions.SelectionsRead)]
    public Task<SelectionWorkspaceOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("comparisons"), Authorize(Policy = "permission:" + RecruitmentPermissions.SelectionsRead)]
    public Task<SelectionComparison[]> Compare([FromQuery] Guid vacancyId, [FromQuery] int offset, CancellationToken ct) =>
        service.CompareAsync(vacancyId, offset, ct);

    [HttpGet, Authorize(Policy = "permission:" + RecruitmentPermissions.SelectionsRead)]
    public Task<CandidateSelectionItem[]> List([FromQuery] CandidateSelectionFilter filter, CancellationToken ct) =>
        service.ListAsync(filter, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.SelectionsRead)]
    public Task<CandidateSelectionDetail> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + RecruitmentPermissions.SelectionsManage)]
    public Task<CandidateSelectionDetail> Save(CandidateSelectionInput input, CancellationToken ct) =>
        service.SaveAsync(input, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + RecruitmentPermissions.SelectionsManage)]
    public Task<CandidateSelectionDetail> Submit(Guid id, CandidateSelectionSubmitInput input, CancellationToken ct) =>
        service.SubmitAsync(id, input, ct);
}

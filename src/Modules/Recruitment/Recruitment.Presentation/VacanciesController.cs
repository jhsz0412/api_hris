using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/vacancies")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VacanciesController(VacancyService service) : ControllerBase
{
    [HttpGet]
    public Task<VacancySummary[]> List(int offset, bool forPosting, CancellationToken ct) => service.ListAsync(offset, forPosting, ct);

    [HttpGet("options")]
    public Task<VacancyOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("{id:guid}")]
    public Task<VacancyResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    public Task<VacancyResponse> Create(VacancyInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}")]
    public Task<VacancyResponse> Update(Guid id, VacancyInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/status")]
    public Task<VacancyResponse> ChangeStatus(Guid id, VacancyStatusInput input, CancellationToken ct) => service.ChangeStatusAsync(id, input, ct);
}

[ApiController, Authorize, Route("api/recruitment/postings")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class JobPostingsController(VacancyService service) : ControllerBase
{
    [HttpGet]
    public Task<PostingSummary[]> List(int offset, CancellationToken ct) => service.PostingsAsync(offset, ct);

    [HttpGet("{id:guid}")]
    public Task<PostingPreview> Preview(Guid id, CancellationToken ct) => service.PreviewAsync(id, ct);

    [HttpPost]
    public Task<PostingSummary> Create(PostingInput input, CancellationToken ct) => service.CreatePostingAsync(input, ct);

    [HttpPost("{id:guid}/status")]
    public Task<PostingSummary> ChangeStatus(Guid id, PostingStatusInput input, CancellationToken ct) => service.ChangePostingAsync(id, input, ct);
}

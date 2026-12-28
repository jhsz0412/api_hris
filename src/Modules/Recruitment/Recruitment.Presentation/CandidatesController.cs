using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/candidates")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CandidatesController(CandidateService service) : ControllerBase
{
    [HttpGet]
    public Task<CandidateSummary[]> List([FromQuery] CandidateListQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("options")]
    public Task<CandidateOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("{id:guid}")]
    public Task<CandidateResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    public Task<CandidateResponse> Create(CandidateInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}")]
    public Task<CandidateResponse> Update(Guid id, CandidateInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpPut("{id:guid}/talent")]
    public Task<CandidateResponse> Talent(Guid id, CandidateTalentInput input, CancellationToken ct) => service.TalentAsync(id, input, ct);

    [HttpPost("{id:guid}/consent")]
    public Task<CandidateResponse> Consent(Guid id, CandidateConsentInput input, CancellationToken ct) => service.ConsentAsync(id, input, ct);

    [HttpPut("{id:guid}/retention")]
    public Task<CandidateResponse> Retention(Guid id, CandidateRetentionInput input, CancellationToken ct) => service.RetentionAsync(id, input, ct);

    [HttpPut("{id:guid}/archive")]
    public Task<CandidateResponse> Archive(Guid id, CandidateArchiveInput input, CancellationToken ct) => service.ArchiveAsync(id, input, ct);

    [HttpGet("{id:guid}/duplicates")]
    public Task<CandidateDuplicate[]> Duplicates(Guid id, CancellationToken ct) => service.DuplicatesAsync(id, ct);

    [HttpPost("{id:guid}/merge")]
    public Task<CandidateResponse> Merge(Guid id, CandidateMergeInput input, CancellationToken ct) => service.MergeAsync(id, input, ct);

    [HttpPost("{id:guid}/notes")]
    public Task<CandidateNote> Note(Guid id, CandidateNoteInput input, CancellationToken ct) => service.AddNoteAsync(id, input, ct);

    [HttpPost("{id:guid}/applications")]
    public Task<CandidateApplicationItem> Apply(Guid id, CandidateApplicationInput input, CancellationToken ct) => service.ApplyAsync(id, input, ct);

    [HttpPost("{id:guid}/files")]
    public async Task<CandidateFileItem> Upload(Guid id, IFormFile file, [FromForm] string purpose, [FromForm] string rowVersion, CancellationToken ct)
    {
        var version = new byte[8];
        if (!Convert.TryFromBase64String(rowVersion, version, out var written) || written != version.Length)
            throw new ArgumentException("A valid row version is required.");
        await using var content = file.OpenReadStream();
        return await service.UploadAsync(id, purpose, version, new(content, file.Length, file.FileName), ct);
    }

    [HttpGet("{id:guid}/files/{fileId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid fileId, CancellationToken ct)
    {
        var file = await service.OpenAsync(id, fileId, ct);
        return File(file.Stream, file.ContentType, file.FileName);
    }
}

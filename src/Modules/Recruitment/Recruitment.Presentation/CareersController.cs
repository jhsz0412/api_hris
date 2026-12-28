using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Presentation;

[ApiController, AllowAnonymous, Route("api/careers/{company}")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CareersController(CareersService service, JobOfferService offers) : ControllerBase
{
    [HttpGet("jobs"), EnableRateLimiting("careers-read")]
    public Task<CareerJobList> Jobs(string company, string? search, WorkArrangement? arrangement, int offset, CancellationToken ct) =>
        service.PublicJobsAsync(company, search, arrangement, offset, ct);

    [HttpGet("jobs/{posting:guid}"), EnableRateLimiting("careers-read")]
    public Task<CareerOpening> Job(string company, Guid posting, CancellationToken ct) => service.PublicJobAsync(company, posting, ct);

    [HttpPost("jobs/{posting:guid}/verify"), EnableRateLimiting("careers-email")]
    public async Task<IActionResult> StartVerification(string company, Guid posting, CareerEmailInput input, CancellationToken ct)
    {
        await service.StartVerificationAsync(company, posting, input.Email, ct);
        return Accepted(new { accepted = true });
    }

    [HttpPost("jobs/{posting:guid}/verified-contact"), EnableRateLimiting("careers-write")]
    public Task<CareerVerifiedContact> Check(string company, Guid posting, CareerVerificationInput input, CancellationToken ct) =>
        service.CheckVerificationAsync(company, posting, input, ct);

    [HttpPost("jobs/{posting:guid}/apply"), EnableRateLimiting("careers-write")]
    public Task<CareerApplicationConfirmation> Apply(string company, Guid posting, CareerApplicationInput input, CancellationToken ct) =>
        service.PublicApplyAsync(company, posting, input, ct);

    [HttpPost("tracking"), EnableRateLimiting("careers-write")]
    public Task<CareerStatus> Track(string company, CareerTrackingInput input, CancellationToken ct) => service.TrackAsync(company, input, ct);

    [HttpPost("tracking/revoke"), EnableRateLimiting("careers-write")]
    public async Task<IActionResult> Revoke(string company, CareerTrackingInput input, CancellationToken ct)
    {
        await service.RevokeAsync(company, input, ct);
        return NoContent();
    }

    [HttpPost("resume"), EnableRateLimiting("careers-write")]
    public async Task<IActionResult> Resume(string company, IFormFile file, [FromForm] string accessCode, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        await service.UploadResumeAsync(company, accessCode, new(stream, file.Length, file.FileName), ct);
        return NoContent();
    }

    [HttpPost("pre-employment/documents"), EnableRateLimiting("careers-write")]
    public async Task<IActionResult> PreEmploymentDocument(string company, IFormFile file,
        [FromForm] string accessCode, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        await service.UploadPreEmploymentDocumentAsync(company, accessCode,
            new(stream, file.Length, file.FileName), ct);
        return NoContent();
    }

    [HttpPost("offer"), EnableRateLimiting("careers-write")]
    public Task<JobOfferCandidateView> CandidateOffer(string company, JobOfferAccessInput input, CancellationToken ct) =>
        offers.CandidateOfferAsync(company, input.AccessCode, ct);

    [HttpPost("offer/respond"), EnableRateLimiting("careers-write")]
    public Task<JobOfferResponseReceipt> RespondToOffer(string company, JobOfferResponseInput input, CancellationToken ct) =>
        offers.RespondExternalAsync(company, input, ct);
}

[ApiController, Authorize(Policy = "permission:" + CareersService.InternalPermission), Route("api/recruitment/opportunities")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InternalOpportunitiesController(CareersService service, JobOfferService offers) : ControllerBase
{
    [HttpGet]
    public Task<CareerJobList> Jobs(string? search, WorkArrangement? arrangement, int offset, CancellationToken ct) =>
        service.InternalJobsAsync(search, arrangement, offset, ct);

    [HttpGet("{posting:guid}")]
    public Task<CareerOpening> Job(Guid posting, CancellationToken ct) => service.InternalJobAsync(posting, ct);

    [HttpGet("options")]
    public Task<InternalOpportunityOptions> Options(CancellationToken ct) => service.InternalOptionsAsync(ct);

    [HttpGet("applications")]
    public Task<CandidateApplicationItem[]> Applications(CancellationToken ct) => service.MyApplicationsAsync(ct);

    [HttpGet("offers")]
    public Task<InternalJobOfferItem[]> Offers(CancellationToken ct) => offers.MyOffersAsync(ct);

    [HttpPost("{posting:guid}/apply")]
    public Task<CandidateApplicationItem> Apply(Guid posting, InternalApplicationInput input, CancellationToken ct) => service.InternalApplyAsync(posting, input, ct);
}

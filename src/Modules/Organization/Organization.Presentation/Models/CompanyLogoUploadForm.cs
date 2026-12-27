using Microsoft.AspNetCore.Http;

namespace Organization.Presentation.Models;

public sealed class CompanyLogoUploadForm
{
    public IFormFile? File { get; init; }
}

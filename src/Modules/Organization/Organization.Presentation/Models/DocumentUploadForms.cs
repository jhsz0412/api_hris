using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Organization.Presentation.Models;

public sealed class EmployeeDocumentUploadForm
{
    public IFormFile? File { get; init; }
    public Guid DocumentTypeId { get; init; }
    public string? IssueDate { get; init; }
    [StringLength(200)] public string? IssuingAuthority { get; init; }
    public string? ExpirationDate { get; init; }
    [StringLength(1000)] public string? Remarks { get; init; }
    public bool AllowDuplicate { get; init; }
}

public sealed class EmployeeDocumentReplaceForm
{
    public IFormFile? File { get; init; }
    public string? IssueDate { get; init; }
    [StringLength(200)] public string? IssuingAuthority { get; init; }
    public string? ExpirationDate { get; init; }
    [StringLength(1000)] public string? Remarks { get; init; }
    public string? RowVersion { get; init; }
    public bool AllowDuplicate { get; init; }
}

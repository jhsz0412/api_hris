using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed class CompanyRequest
{
    [Required, MaxLength(30)] public string Code { get; set; } = string.Empty;
    [Required, MaxLength(200)] public string LegalName { get; set; } = string.Empty;
    [Required, MaxLength(100)] public string DisplayName { get; set; } = string.Empty;
    [MaxLength(500)] public string? Address { get; set; }
    [Required] public string Country { get; set; } = "PH";
    [Required] public string Currency { get; set; } = "PHP";
    [Required] public string TimeZone { get; set; } = "Asia/Manila";
    public bool IsActive { get; set; } = true;
    public byte[]? RowVersion { get; set; }
}
public sealed record CompanyStatusRequest(bool IsActive, byte[] RowVersion);
public sealed record CompanyResponse(Guid Id, string Code, string LegalName, string DisplayName, string? Address,
    string Country, string Currency, string TimeZone, bool IsActive, string? LogoUrl, DateTime CreatedAtUtc, Guid? CreatedByUserId,
    DateTime? UpdatedAtUtc, Guid? UpdatedByUserId, byte[] RowVersion)
{
    public static CompanyResponse From(Company c) => new(c.Id, c.Code, c.LegalName, c.DisplayName, c.Address,
        c.Country, c.Currency, c.TimeZone, c.IsActive, c.LogoUrl is null ? null : $"/api/companies/{c.Id}/logo",
        c.CreatedAtUtc, c.CreatedByUserId, c.UpdatedAtUtc, c.UpdatedByUserId, c.RowVersion);
}

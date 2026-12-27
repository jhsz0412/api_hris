using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Identity.Domain.Entities;

namespace Identity.Application.DTOs;

public sealed record CreateServiceAccountRequest(
    [Required, MaxLength(100)] string Name, Guid OwnerUserId,
    [MaxLength(500)] string? Description = null, DateTime? ExpiresAtUtc = null,
    DateTime? CredentialExpiresAtUtc = null);

public sealed record UpdateServiceAccountRequest(
    [Required, MaxLength(100)] string Name, Guid OwnerUserId, [MaxLength(500)] string? Description,
    DateTime? ExpiresAtUtc, [Required] byte[] RowVersion);

public sealed record ServiceAccountStatusRequest([Required] bool? IsActive, [Required] byte[] RowVersion);
public sealed record RotateServiceCredentialRequest([Required] byte[] RowVersion,
    DateTime? CredentialExpiresAtUtc = null, [Range(0, 1440)] int OverlapMinutes = 0);
public sealed record RevokeServiceCredentialRequest([Required] byte[] RowVersion);

public sealed record ServicePermissionGrant(Guid PermissionId,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ScopeType>))] ScopeType ScopeType,
    Guid? DepartmentId = null)
{
    public Guid CompanyId { get; init; } = CompanySecurity.DefaultCompanyId;
}
public sealed record ServicePermissionsRequest(
    [Required, MaxLength(100)] ServicePermissionGrant[] Grants, [Required] byte[] RowVersion);

public sealed record ServiceAuthenticationRequest(
    [Required, MaxLength(32)] string ClientId, [Required, MaxLength(256)] string ClientSecret)
{
    public override string ToString() => nameof(ServiceAuthenticationRequest);
}

public sealed record IssuedServiceCredential(Guid Id, string ClientId, Guid CredentialId,
    string ClientSecret, DateTime CredentialExpiresAtUtc, byte[] RowVersion)
{
    public override string ToString() => nameof(IssuedServiceCredential);
}

public sealed record ServiceAccountResponse(Guid Id, string Name, string? Description, string ClientId,
    Guid OwnerUserId, bool IsActive, DateTime? ExpiresAtUtc, DateTime CreatedAtUtc, Guid? CreatedByUserId,
    DateTime? UpdatedAtUtc, Guid? UpdatedByUserId, byte[] RowVersion);

public sealed record ServiceCredentialResponse(Guid Id, DateTime CreatedAtUtc, DateTime ExpiresAtUtc,
    DateTime? RevokedAtUtc, DateTime? LastUsedAtUtc);
public sealed record ServiceAccountDetails(ServiceAccountResponse Account, ServiceCredentialResponse[] Credentials,
    ServicePermissionGrant[] Grants);

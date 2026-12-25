using System.ComponentModel.DataAnnotations;
using Identity.Domain.Entities;

namespace Identity.Application.DTOs;

public sealed record AuditRetentionResponse(bool IsEnabled, int Value, AuditRetentionUnit Unit,
    DateTime? LastCleanedAtUtc, int? LastDeletedCount, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record UpdateAuditRetentionRequest(
    [Required] bool? IsEnabled,
    [Required, Range(1, 3650)] int? Value,
    [Required] AuditRetentionUnit? Unit,
    byte[]? RowVersion = null);

public sealed record PurgeAuditRequest(
    [Required, Range(1, 3650)] int? Value,
    [Required] AuditRetentionUnit? Unit);

public sealed record AuditPurgeResult(int Deleted, DateTime? CutoffUtc);

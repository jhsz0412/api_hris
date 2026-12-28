using System.ComponentModel.DataAnnotations;
using EmployeeRelations.Domain;
using Microsoft.AspNetCore.Http;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsIncidentPermissions
{
    public const string IncidentsRead = "employee-relations.incidents.read";
    public const string IncidentsManage = "employee-relations.incidents.manage";
    public const string IncidentsAssess = "employee-relations.incidents.assess";
}

public sealed record IncidentParticipantInput([Required] Guid EmployeeId, IncidentParticipantRole Role, string? Remarks);
public sealed record IncidentWitnessInput(Guid? EmployeeId, [Required] string Name, string? ContactDetails, string? Remarks);

public sealed record IncidentReportInput([Required] string ReportNumber, [Required] Guid ReporterEmployeeId,
    Guid? IncidentTypeId, [Required] DateTime IncidentAtUtc, [Required] string Location,
    [Required] string Description, string? AllegedViolations, string? EvidenceRemarks, string? Remarks,
    IncidentParticipantInput[]? Participants, IncidentWitnessInput[]? Witnesses, byte[]? RowVersion);

public sealed record IncidentAssessmentInput([Required] IncidentReportStatus Status, string? AssessmentRemarks,
    string? DismissalReason, byte[] RowVersion);

public sealed record IncidentAttachmentResponse(Guid Id, string FileName, string ContentType, long FileSize,
    DateTime UploadedAtUtc);

public sealed record IncidentParticipantResponse(Guid Id, Guid EmployeeId, IncidentParticipantRole Role, string? Remarks);
public sealed record IncidentWitnessResponse(Guid Id, Guid? EmployeeId, string Name, string? ContactDetails, string? Remarks);

public sealed record IncidentReportResponse(Guid Id, string ReportNumber, Guid ReporterEmployeeId,
    Guid? IncidentTypeId, DateTime IncidentAtUtc, string Location, string Description, string? AllegedViolations,
    string? EvidenceRemarks, string? Remarks, IncidentReportStatus Status, string? AssessmentRemarks,
    string? DismissalReason, Guid? ConvertedCaseId, DateTime? SubmittedAtUtc, DateTime? AssessedAtUtc,
    DateTime? CompletedAtUtc, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion,
    IncidentParticipantResponse[] Participants, IncidentWitnessResponse[] Witnesses,
    IncidentAttachmentResponse[] Attachments);

public interface IIncidentAttachmentStorage
{
    Task<(string StorageKey, long FileSize)> SaveAsync(Guid companyId, Guid incidentId, IFormFile file, CancellationToken ct);
    Task<(byte[] Bytes, string FileName, string ContentType)> ReadAsync(string storageKey, CancellationToken ct);
    Task RemoveAsync(string storageKey, CancellationToken ct);
}

public interface IIncidentReportRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
    Task<IncidentReport[]> ListAsync(Guid companyId, IncidentReportStatus? status, CancellationToken ct);
    Task<IncidentReport?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> ReportNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct);
    void Add(IncidentReport report);
    void RemoveParticipant(IncidentParticipant participant);
    void RemoveWitness(IncidentWitness witness);
    void AddParticipant(IncidentParticipant participant);
    void AddWitness(IncidentWitness witness);
    void AddAttachment(IncidentAttachment attachment);
}

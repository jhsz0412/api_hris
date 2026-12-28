using Organization.Domain.Entities;

namespace Organization.Application.Interfaces;

public interface IEmployeeDocumentRepository
{
    Task<List<EmployeeDocumentType>> DocumentTypesAsync(CancellationToken ct);
    Task<EmployeeDocumentType> GetDocumentTypeEntityAsync(Guid id, CancellationToken ct);
    Task<bool> DocumentTypeCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct);
    Task<bool> DocumentTypeNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct);
    Task<bool> DocumentTypeReferencedAsync(Guid id, CancellationToken ct);
    Task<Dictionary<Guid, int>> DocumentCountsByTypeAsync(CancellationToken ct);
    Task<EmployeeDocumentType> WriteDocumentTypeAsync(Func<Task<EmployeeDocumentType>> change, CancellationToken ct);
    void AddDocumentType(EmployeeDocumentType documentType);
    Task DeleteDocumentTypeAsync(EmployeeDocumentType documentType, CancellationToken ct);

    Task<List<EmployeeDocument>> ReadEmployeeDocumentsAsync(Guid employeeId, CancellationToken ct);
    Task<EmployeeDocument?> ReadDocumentAsync(Guid employeeId, Guid documentId, CancellationToken ct);
    Task<EmployeeDocument?> FindDocumentForUpdateAsync(Guid employeeId, Guid documentId, CancellationToken ct);
    Task<bool> HasFileHashAsync(Guid employeeId, Guid documentTypeId, string contentSha256,
        Guid? excludeDocumentId, CancellationToken ct);
    void AddVerificationHistory(EmployeeDocumentVerificationHistory history);
    void AddDocument(EmployeeDocument document);
    void AddDocumentVersion(EmployeeDocumentVersion version);
    Task<T> WriteAsync<T>(Func<Task<T>> change, CancellationToken ct);
}

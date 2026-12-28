using System.Data;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Repositories;

public sealed class EmployeeDocumentRepository(OrganizationDbContext db) : IEmployeeDocumentRepository
{
    public Task<List<EmployeeDocumentType>> DocumentTypesAsync(CancellationToken ct) =>
        db.EmployeeDocumentTypes.AsNoTracking()
            .OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ThenBy(t => t.Id).ToListAsync(ct);

    public async Task<EmployeeDocumentType> GetDocumentTypeEntityAsync(Guid id, CancellationToken ct) =>
        await db.EmployeeDocumentTypes.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<bool> DocumentTypeCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.EmployeeDocumentTypes.AnyAsync(t => t.NormalizedCode == normalizedCode &&
            (exceptId == null || t.Id != exceptId), ct);

    public Task<bool> DocumentTypeNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct) =>
        db.EmployeeDocumentTypes.AnyAsync(t => t.Name.ToUpper() == normalizedName &&
            (exceptId == null || t.Id != exceptId), ct);

    public Task<bool> DocumentTypeReferencedAsync(Guid id, CancellationToken ct) =>
        db.EmployeeDocuments.AnyAsync(d => d.DocumentTypeId == id, ct);

    public async Task ValidateRequirementScopeAsync(EmployeeDocumentType documentType, CancellationToken ct)
    {
        if (documentType.RequiredDepartmentId is Guid departmentId &&
            !await db.Departments.AnyAsync(x => x.Id == departmentId, ct))
            throw new ArgumentException("Select a department in the current company.");
        if (documentType.RequiredPositionId is Guid positionId &&
            !await db.Positions.AnyAsync(x => x.Id == positionId, ct))
            throw new ArgumentException("Select a position in the current company.");
        if (documentType.RequiredEmploymentTypeId is Guid employmentTypeId &&
            !await db.EmploymentTypes.AnyAsync(x => x.Id == employmentTypeId, ct))
            throw new ArgumentException("Select an employment type in the current company.");
        if (documentType.RequiredEmploymentStatusId is Guid employmentStatusId &&
            !await db.EmploymentStatuses.AnyAsync(x => x.Id == employmentStatusId, ct))
            throw new ArgumentException("Select an employment status in the current company.");
    }

    public async Task<Dictionary<Guid, int>> DocumentCountsByTypeAsync(CancellationToken ct) =>
        await db.EmployeeDocuments.AsNoTracking().GroupBy(d => d.DocumentTypeId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    public void AddDocumentType(EmployeeDocumentType documentType) => db.EmployeeDocumentTypes.Add(documentType);

    public async Task<EmployeeDocumentType> WriteDocumentTypeAsync(Func<Task<EmployeeDocumentType>> change,
        CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        EmployeeDocumentType type;
        try
        {
            type = await change();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve the original failure; disposing the transaction also rolls back.
                }
            }
            db.ChangeTracker.Clear();
            throw;
        }
        return type;
    }

    public async Task DeleteDocumentTypeAsync(EmployeeDocumentType documentType, CancellationToken ct)
    {
        db.EmployeeDocumentTypes.Remove(documentType);
        await db.SaveChangesAsync(ct);
    }

    public Task<List<EmployeeDocument>> ReadEmployeeDocumentsAsync(Guid employeeId, CancellationToken ct) =>
        db.EmployeeDocuments.AsNoTracking()
            .Include(d => d.DocumentType)
            .Include(d => d.Versions)
            .Include(d => d.VerificationHistory)
            .Where(d => d.EmployeeId == employeeId)
            .ToListAsync(ct);

    public Task<EmployeeDocument?> ReadDocumentAsync(Guid employeeId, Guid documentId, CancellationToken ct) =>
        db.EmployeeDocuments.AsNoTracking()
            .Include(d => d.DocumentType)
            .Include(d => d.Versions)
            .Include(d => d.VerificationHistory)
            .SingleOrDefaultAsync(d => d.EmployeeId == employeeId && d.Id == documentId, ct);

    public Task<EmployeeDocument?> FindDocumentForUpdateAsync(Guid employeeId, Guid documentId, CancellationToken ct) =>
        db.EmployeeDocuments
            .Include(d => d.DocumentType)
            .Include(d => d.Versions)
            .Include(d => d.VerificationHistory)
            .SingleOrDefaultAsync(d => d.EmployeeId == employeeId && d.Id == documentId, ct);

    public Task<bool> HasFileHashAsync(Guid employeeId, Guid documentTypeId, string contentSha256,
        Guid? excludeDocumentId, CancellationToken ct) =>
        db.EmployeeDocumentVersions.AsNoTracking().AnyAsync(v =>
            v.ContentSha256 == contentSha256 &&
            db.EmployeeDocuments.Any(d => d.Id == v.DocumentId && d.EmployeeId == employeeId &&
                d.DocumentTypeId == documentTypeId &&
                (!excludeDocumentId.HasValue || d.Id != excludeDocumentId.Value)), ct);

    public void AddDocument(EmployeeDocument document) => db.EmployeeDocuments.Add(document);

    public void AddDocumentVersion(EmployeeDocumentVersion version) => db.EmployeeDocumentVersions.Add(version);
    public void AddVerificationHistory(EmployeeDocumentVerificationHistory history) =>
        db.EmployeeDocumentVerificationHistories.Add(history);

    public Task<List<EmployeeDocumentRequirementExemption>> ReadRequirementExemptionsAsync(
        Guid employeeId, CancellationToken ct) =>
        db.EmployeeDocumentRequirementExemptions.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId).ToListAsync(ct);

    public Task<EmployeeDocumentRequirementExemption?> FindRequirementExemptionForUpdateAsync(
        Guid employeeId, Guid exemptionId, CancellationToken ct) =>
        db.EmployeeDocumentRequirementExemptions
            .SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == exemptionId, ct);

    public void AddRequirementExemption(EmployeeDocumentRequirementExemption exemption) =>
        db.EmployeeDocumentRequirementExemptions.Add(exemption);

    public async Task<T> WriteRequirementExemptionAsync<T>(Func<Task<T>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        try
        {
            var result = await change();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return result;
        }
        catch
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve the original failure; disposing the transaction also rolls back.
                }
            }
            db.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<T> WriteAsync<T>(Func<Task<T>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        T result;
        try
        {
            result = await change();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve the original failure; disposing the transaction also rolls back.
                }
            }
            db.ChangeTracker.Clear();
            throw;
        }
        return result;
    }
}

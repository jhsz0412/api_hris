using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class EmployeeRelationsReferenceRepository(
    EmployeeRelationsDbContext db,
    EmployeeRelationsWriteTransaction transaction) : IEmployeeRelationsReferenceRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<EmployeeRelationsReferenceRecord[]> ListAsync(EmployeeRelationsReferenceKind kind, Guid companyId, CancellationToken ct) =>
        Query(kind).AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public async Task<EmployeeRelationsReferenceRecord?> GetAsync(EmployeeRelationsReferenceKind kind, Guid companyId, Guid id,
        bool track, CancellationToken ct)
    {
        var query = Query(kind);
        if (!track) query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public async Task<bool> CodeExistsAsync(EmployeeRelationsReferenceKind kind, Guid companyId, string normalizedCode,
        Guid? exceptId, CancellationToken ct) =>
        await Query(kind).AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);

    public void Add(EmployeeRelationsReferenceKind kind, EmployeeRelationsReferenceRecord item)
    {
        switch (kind)
        {
            case EmployeeRelationsReferenceKind.IncidentTypes:
                db.IncidentTypes.Add((IncidentType)item); break;
            case EmployeeRelationsReferenceKind.ViolationClassifications:
                db.ViolationClassifications.Add((ViolationClassification)item); break;
            case EmployeeRelationsReferenceKind.SeverityLevels:
                db.SeverityLevels.Add((SeverityLevel)item); break;
            case EmployeeRelationsReferenceKind.DisciplinaryActionTypes:
                db.DisciplinaryActionTypes.Add((DisciplinaryActionType)item); break;
            case EmployeeRelationsReferenceKind.CaseClosureReasons:
                db.CaseClosureReasons.Add((CaseClosureReason)item); break;
        }
    }

    private IQueryable<EmployeeRelationsReferenceRecord> Query(EmployeeRelationsReferenceKind kind) =>
        kind switch
        {
            EmployeeRelationsReferenceKind.IncidentTypes => db.IncidentTypes.Cast<EmployeeRelationsReferenceRecord>(),
            EmployeeRelationsReferenceKind.ViolationClassifications => db.ViolationClassifications.Cast<EmployeeRelationsReferenceRecord>(),
            EmployeeRelationsReferenceKind.SeverityLevels => db.SeverityLevels.Cast<EmployeeRelationsReferenceRecord>(),
            EmployeeRelationsReferenceKind.DisciplinaryActionTypes => db.DisciplinaryActionTypes.Cast<EmployeeRelationsReferenceRecord>(),
            EmployeeRelationsReferenceKind.CaseClosureReasons => db.CaseClosureReasons.Cast<EmployeeRelationsReferenceRecord>(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
}

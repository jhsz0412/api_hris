using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class DisciplinaryCaseRepository(
    EmployeeRelationsDbContext db,
    EmployeeRelationsWriteTransaction transaction) : IDisciplinaryCaseRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<DisciplinaryCase[]> ListAsync(Guid companyId, DisciplinaryCaseStatus? status, CancellationToken ct) =>
        db.DisciplinaryCases.AsNoTracking().Include(x => x.Incidents).Include(x => x.Assignments).Include(x => x.History)
            .Where(x => x.CompanyId == companyId && (!status.HasValue || x.Status == status))
            .OrderByDescending(x => x.OpenedDate).ThenBy(x => x.CaseNumber).ToArrayAsync(ct);

    public Task<DisciplinaryCase?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<DisciplinaryCase> query = db.DisciplinaryCases.Include(x => x.Incidents)
            .Include(x => x.Assignments).Include(x => x.History);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> CaseNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct) =>
        db.DisciplinaryCases.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCaseNumber == normalizedNumber &&
            (exceptId == null || x.Id != exceptId), ct);
    public void Add(DisciplinaryCase item) => db.DisciplinaryCases.Add(item);
    public void AddIncident(CaseIncident link) => db.CaseIncidents.Add(link);
    public void RemoveIncident(CaseIncident link) => db.CaseIncidents.Remove(link);
    public void AddAssignment(CaseAssignment assignment) => db.CaseAssignments.Add(assignment);
    public void AddHistory(CaseHistory history) => db.CaseHistories.Add(history);
}

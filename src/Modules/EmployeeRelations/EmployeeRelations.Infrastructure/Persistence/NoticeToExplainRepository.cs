using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class NoticeToExplainRepository(
    EmployeeRelationsDbContext db,
    EmployeeRelationsWriteTransaction transaction) : INoticeToExplainRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<NoticeToExplain[]> ListAsync(Guid companyId, Guid? employeeId, CancellationToken ct) =>
        db.NoticeToExplains.AsNoTracking().Include(x => x.ServiceRecords).Include(x => x.Explanations)
            .Where(x => x.CompanyId == companyId && (!employeeId.HasValue || x.RespondentEmployeeId == employeeId))
            .OrderByDescending(x => x.IssuanceDate).ToArrayAsync(ct);

    public Task<NoticeToExplain?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<NoticeToExplain> query = db.NoticeToExplains.Include(x => x.ServiceRecords).Include(x => x.Explanations);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> NoticeNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct) =>
        db.NoticeToExplains.AnyAsync(x => x.CompanyId == companyId && x.NormalizedNoticeNumber == normalizedNumber &&
            (exceptId == null || x.Id != exceptId), ct);
    public void Add(NoticeToExplain notice) => db.NoticeToExplains.Add(notice);
    public void AddService(NoticeServiceRecord record) => db.NoticeServiceRecords.Add(record);
    public void AddExplanation(EmployeeExplanation explanation) => db.EmployeeExplanations.Add(explanation);
}

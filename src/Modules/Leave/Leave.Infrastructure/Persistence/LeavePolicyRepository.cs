using Leave.Application;
using Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeavePolicyRepository(LeaveDbContext db, LeaveWriteTransaction transaction) : ILeavePolicyRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<LeaveType[]> ListTypesAsync(Guid companyId, CancellationToken ct) =>
        db.LeaveTypes.AsNoTracking().Where(x => x.CompanyId == companyId)
            .Include(x => x.EmploymentTypeEligibilities)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<LeaveType?> GetTypeAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<LeaveType> query = db.LeaveTypes.Include(x => x.EmploymentTypeEligibilities);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.LeaveTypes.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);

    public void AddType(LeaveType leaveType) => db.LeaveTypes.Add(leaveType);

    public void AddEligibility(LeaveTypeEligibility eligibility) => db.LeaveTypeEligibilities.Add(eligibility);

    public void RemoveEligibility(LeaveTypeEligibility eligibility) => db.LeaveTypeEligibilities.Remove(eligibility);
}

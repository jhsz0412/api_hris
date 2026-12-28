using Microsoft.EntityFrameworkCore;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

internal sealed class EmployeeMovementRepository(
    PersonnelManagementDbContext db,
    PersonnelWriteTransaction transactions,
    TimeProvider clock) : IEmployeeMovementRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transactions.RunAsync(companyId, resource, change, ct);

    public Task<EmployeeMovement[]> ListAsync(Guid companyId, CancellationToken ct) =>
        db.EmployeeMovements.AsNoTracking()
            .Include(x => x.Changes)
            .Where(x => x.CompanyId == companyId)
            .OrderByDescending(x => x.EffectiveDate)
            .ThenBy(x => x.MovementNumber)
            .ToArrayAsync(ct);

    public Task<EmployeeMovement?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<EmployeeMovement> query = db.EmployeeMovements.Include(x => x.Changes);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> MovementNumberExistsAsync(Guid companyId, string normalizedMovementNumber, Guid? exceptId, CancellationToken ct) =>
        db.EmployeeMovements.AsNoTracking().AnyAsync(x =>
            x.CompanyId == companyId &&
            x.NormalizedMovementNumber == normalizedMovementNumber &&
            (exceptId == null || x.Id != exceptId), ct);

    public void Add(EmployeeMovement movement) => db.EmployeeMovements.Add(movement);
    public void RemoveChanges(IEnumerable<EmployeeMovementChange> changes) => db.EmployeeMovementChanges.RemoveRange(changes);

    public Task<EmployeeMovementAttachment[]> AttachmentsAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.EmployeeMovementAttachments.AsNoTracking()
            .Where(x => x.CompanyId == companyId && x.MovementId == id && !x.IsRemoved)
            .OrderByDescending(x => x.UploadedAtUtc)
            .ToArrayAsync(ct);

    public Task<EmployeeMovementAttachment?> AttachmentAsync(Guid companyId, Guid id, Guid attachmentId, bool track, CancellationToken ct)
    {
        IQueryable<EmployeeMovementAttachment> query = db.EmployeeMovementAttachments;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x =>
            x.CompanyId == companyId && x.MovementId == id && x.Id == attachmentId && !x.IsRemoved, ct);
    }

    public void AddAttachment(EmployeeMovementAttachment attachment) => db.EmployeeMovementAttachments.Add(attachment);

    public async Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct)
    {
        var zoneId = await db.Set<PersonnelCompanyReference>().AsNoTracking()
            .Where(x => x.Id == companyId).Select(x => x.TimeZone).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Company not found.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    public Task<EmployeeMovement[]> DueAsync(CancellationToken ct) =>
        db.EmployeeMovements.AsNoTracking().Where(x =>
            x.Status == EmployeeMovementStatus.PendingApproval ||
            x.Status == EmployeeMovementStatus.Approved ||
            x.Status == EmployeeMovementStatus.Scheduled).ToArrayAsync(ct);

    public Task<MovementApprovalReceipt?> ReceiptAsync(Guid companyId, Guid eventId, CancellationToken ct) =>
        db.MovementApprovalReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == companyId && x.EventId == eventId, ct);

    public void AddReceipt(MovementApprovalReceipt receipt) => db.MovementApprovalReceipts.Add(receipt);
}

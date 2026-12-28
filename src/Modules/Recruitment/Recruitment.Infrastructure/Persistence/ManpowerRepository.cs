using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class ManpowerRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction) : IManpowerRepository
{
    public Task<ManpowerRequest[]> ListAsync(Guid company, Guid? employee, int offset, CancellationToken ct) =>
        db.ManpowerRequests.AsNoTracking().Where(x => x.CompanyId == company && (!employee.HasValue || x.RequesterEmployeeId == employee))
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(50).ToArrayAsync(ct);

    public Task<ManpowerRequest?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.ManpowerRequests : db.ManpowerRequests.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<ManpowerHistory[]> HistoryAsync(Guid company, Guid id, CancellationToken ct) =>
        db.ManpowerHistories.AsNoTracking().Where(x => x.CompanyId == company && x.RequestId == id)
            .OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);

    public Task<ManpowerAttachment[]> AttachmentsAsync(Guid company, Guid id, CancellationToken ct) =>
        db.ManpowerAttachments.AsNoTracking().Where(x => x.CompanyId == company && x.RequestId == id)
            .OrderBy(x => x.UploadedAtUtc).ToArrayAsync(ct);

    public Task<ManpowerAttachment?> AttachmentAsync(Guid company, Guid id, Guid fileId, CancellationToken ct) =>
        db.ManpowerAttachments.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.RequestId == id && x.Id == fileId, ct);

    public Task<bool> HasReceiptAsync(Guid company, Guid eventId, CancellationToken ct) =>
        db.ManpowerReceipts.AnyAsync(x => x.CompanyId == company && x.EventId == eventId, ct);

    public void Add(ManpowerRequest request) => db.ManpowerRequests.Add(request);
    public void Add(ManpowerHistory history) => db.ManpowerHistories.Add(history);
    public void Add(ManpowerAttachment attachment) => db.ManpowerAttachments.Add(attachment);
    public void Add(ManpowerOutcomeReceipt receipt) => db.ManpowerReceipts.Add(receipt);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);
}

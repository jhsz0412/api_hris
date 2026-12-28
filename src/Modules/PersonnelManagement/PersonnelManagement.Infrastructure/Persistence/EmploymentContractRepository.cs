using Microsoft.EntityFrameworkCore;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

internal sealed class EmploymentContractRepository(
    PersonnelManagementDbContext db,
    PersonnelWriteTransaction transaction, TimeProvider clock) : IEmploymentContractRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        return transaction.RunAsync(companyId, resource, change, ct);
    }

    public Task<EmploymentContract[]> ListAsync(Guid companyId, CancellationToken ct) =>
        db.EmploymentContracts.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.ContractNumber).ThenBy(x => x.Id)
            .ToArrayAsync(ct);

    public Task<EmploymentContract?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<EmploymentContract> query = db.EmploymentContracts;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> ContractNumberExistsAsync(Guid companyId, string normalizedContractNumber, Guid? exceptId,
        CancellationToken ct) =>
        db.EmploymentContracts.AnyAsync(x => x.CompanyId == companyId &&
            x.NormalizedContractNumber == normalizedContractNumber &&
            (exceptId == null || x.Id != exceptId), ct);

    public void Add(EmploymentContract contract) => db.EmploymentContracts.Add(contract);

    public Task<EmploymentContractVersion[]> VersionsAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.EmploymentContractVersions.AsNoTracking().Where(x => x.CompanyId == companyId && x.ContractId == id)
            .OrderByDescending(x => x.Version).ToArrayAsync(ct);

    public Task<EmploymentContractAttachment[]> AttachmentsAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.EmploymentContractAttachments.AsNoTracking().Where(x => x.CompanyId == companyId && x.ContractId == id && !x.IsRemoved)
            .OrderByDescending(x => x.UploadedAtUtc).ToArrayAsync(ct);

    public Task<EmploymentContractAttachment?> AttachmentAsync(Guid companyId, Guid id, Guid attachmentId, bool track, CancellationToken ct)
    {
        IQueryable<EmploymentContractAttachment> query = db.EmploymentContractAttachments;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.ContractId == id && x.Id == attachmentId && !x.IsRemoved, ct);
    }

    public void AddAttachment(EmploymentContractAttachment attachment) => db.EmploymentContractAttachments.Add(attachment);

    public async Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct)
    {
        var zoneId = await db.Set<PersonnelCompanyReference>().AsNoTracking()
            .Where(x => x.Id == companyId).Select(x => x.TimeZone).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Company not found.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    public Task<EmploymentContract[]> DueAsync(CancellationToken ct) =>
        db.EmploymentContracts.AsNoTracking().Where(x => x.Status == EmploymentContractStatus.PendingApproval ||
            x.Status == EmploymentContractStatus.Signed || x.Status == EmploymentContractStatus.Active)
            .ToArrayAsync(ct);

    public Task<ContractApprovalReceipt?> ReceiptAsync(Guid companyId, Guid eventId, CancellationToken ct) =>
        db.ContractApprovalReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == companyId && x.EventId == eventId, ct);

    public void AddReceipt(ContractApprovalReceipt receipt) => db.ContractApprovalReceipts.Add(receipt);
}

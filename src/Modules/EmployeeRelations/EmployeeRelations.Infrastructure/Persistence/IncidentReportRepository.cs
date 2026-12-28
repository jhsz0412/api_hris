using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class IncidentReportRepository(
    EmployeeRelationsDbContext db,
    EmployeeRelationsWriteTransaction transaction) : IIncidentReportRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<IncidentReport[]> ListAsync(Guid companyId, IncidentReportStatus? status, CancellationToken ct) =>
        db.IncidentReports.AsNoTracking().Include(x => x.Participants).Include(x => x.Witnesses).Include(x => x.Attachments)
            .Where(x => x.CompanyId == companyId && (!status.HasValue || x.Status == status))
            .OrderByDescending(x => x.IncidentAtUtc).ThenBy(x => x.ReportNumber).ToArrayAsync(ct);

    public Task<IncidentReport?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<IncidentReport> query = db.IncidentReports.Include(x => x.Participants).Include(x => x.Witnesses).Include(x => x.Attachments);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> ReportNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct) =>
        db.IncidentReports.AnyAsync(x => x.CompanyId == companyId && x.NormalizedReportNumber == normalizedNumber &&
            (exceptId == null || x.Id != exceptId), ct);

    public void Add(IncidentReport report) => db.IncidentReports.Add(report);
    public void RemoveParticipant(IncidentParticipant participant) => db.IncidentParticipants.Remove(participant);
    public void RemoveWitness(IncidentWitness witness) => db.IncidentWitnesses.Remove(witness);
    public void AddParticipant(IncidentParticipant participant) => db.IncidentParticipants.Add(participant);
    public void AddWitness(IncidentWitness witness) => db.IncidentWitnesses.Add(witness);
    public void AddAttachment(IncidentAttachment attachment) => db.IncidentAttachments.Add(attachment);
}

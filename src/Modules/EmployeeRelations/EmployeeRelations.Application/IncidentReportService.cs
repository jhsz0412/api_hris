using EmployeeRelations.Domain;
using Microsoft.AspNetCore.Http;

namespace EmployeeRelations.Application;

public sealed class IncidentReportService(
    IEmployeeRelationsAccess access,
    IIncidentReportRepository repository,
    IIncidentAttachmentStorage storage)
{
    public async Task<IncidentReportResponse[]> ListAsync(IncidentReportStatus? status, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsRead, false);
        return (await repository.ListAsync(actor.CompanyId, status, ct)).Select(Describe).ToArray();
    }

    public async Task<IncidentReportResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsRead, false);
        var report = await repository.GetAsync(actor.CompanyId, id, false, ct)
            ?? throw new KeyNotFoundException("Incident report not found.");
        return Describe(report);
    }

    public async Task<IncidentReportResponse> SaveAsync(Guid? id, IncidentReportInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsManage, true);
        ArgumentNullException.ThrowIfNull(input);
        var saved = await repository.WriteAsync(actor.CompanyId, "Incidents", async () =>
        {
            IncidentReport? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Incident report not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
                if (existing.Status != IncidentReportStatus.Draft)
                    throw new InvalidOperationException("Only draft incident reports can be edited.");
            }

            var report = existing ?? new IncidentReport { CompanyId = actor.CompanyId };
            report.ReportNumber = input.ReportNumber;
            report.ReporterEmployeeId = input.ReporterEmployeeId;
            report.IncidentTypeId = input.IncidentTypeId;
            report.IncidentAtUtc = input.IncidentAtUtc;
            report.Location = input.Location;
            report.Description = input.Description;
            report.AllegedViolations = input.AllegedViolations;
            report.EvidenceRemarks = input.EvidenceRemarks;
            report.Remarks = input.Remarks;
            report.Validate();
            if (await repository.ReportNumberExistsAsync(actor.CompanyId, report.NormalizedReportNumber, id, ct))
                throw new InvalidOperationException("An incident report with this report number already exists.");

            if (existing is null) repository.Add(report);

            var participantKeys = new HashSet<(Guid EmployeeId, IncidentParticipantRole Role)>();
            foreach (var participantInput in input.Participants ?? [])
            {
                if (!participantKeys.Add((participantInput.EmployeeId, participantInput.Role)))
                    throw new ArgumentException("An employee and role cannot appear more than once in incident participants.");
                var existingParticipant = existing?.Participants.FirstOrDefault(x =>
                    x.EmployeeId == participantInput.EmployeeId && x.Role == participantInput.Role);
                if (existingParticipant is null)
                    repository.AddParticipant(new IncidentParticipant
                    {
                        CompanyId = actor.CompanyId,
                        IncidentReportId = report.Id,
                        EmployeeId = participantInput.EmployeeId,
                        Role = participantInput.Role,
                        Remarks = string.IsNullOrWhiteSpace(participantInput.Remarks) ? null : participantInput.Remarks.Trim()
                    });
                else existingParticipant.Remarks = string.IsNullOrWhiteSpace(participantInput.Remarks) ? null : participantInput.Remarks.Trim();
            }
            if (existing is not null)
                foreach (var removed in existing.Participants.Where(x =>
                    !participantKeys.Contains((x.EmployeeId, x.Role))).ToArray())
                {
                    repository.RemoveParticipant(removed);
                    existing.Participants.Remove(removed);
                }

            var witnessKeys = new HashSet<(Guid? EmployeeId, string Name)>();
            foreach (var witnessInput in input.Witnesses ?? [])
            {
                var name = witnessInput.Name?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
                    throw new ArgumentException("Witness name is required and must be at most 200 characters.");
                if (!witnessKeys.Add((witnessInput.EmployeeId, name)))
                    throw new ArgumentException("Duplicate witnesses are not allowed.");
                var existingWitness = existing?.Witnesses.FirstOrDefault(x =>
                    x.EmployeeId == witnessInput.EmployeeId && x.Name == name);
                if (existingWitness is null)
                    repository.AddWitness(new IncidentWitness
                    {
                        CompanyId = actor.CompanyId,
                        IncidentReportId = report.Id,
                        EmployeeId = witnessInput.EmployeeId,
                        Name = name,
                        ContactDetails = string.IsNullOrWhiteSpace(witnessInput.ContactDetails) ? null : witnessInput.ContactDetails.Trim(),
                        Remarks = string.IsNullOrWhiteSpace(witnessInput.Remarks) ? null : witnessInput.Remarks.Trim()
                    });
                else
                {
                    existingWitness.ContactDetails = string.IsNullOrWhiteSpace(witnessInput.ContactDetails) ? null : witnessInput.ContactDetails.Trim();
                    existingWitness.Remarks = string.IsNullOrWhiteSpace(witnessInput.Remarks) ? null : witnessInput.Remarks.Trim();
                }
            }
            if (existing is not null)
                foreach (var removed in existing.Witnesses.Where(x =>
                    !witnessKeys.Contains((x.EmployeeId, x.Name))).ToArray())
                {
                    repository.RemoveWitness(removed);
                    existing.Witnesses.Remove(removed);
                }
            return report;
        }, ct);
        return Describe(saved);
    }

    public async Task<IncidentReportResponse> SubmitAsync(Guid id, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "Incidents", async () =>
        {
            var report = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Incident report not found.");
            CheckVersion(report.RowVersion, rowVersion);
            if (report.Status != IncidentReportStatus.Draft)
                throw new InvalidOperationException("Only draft incident reports can be submitted.");
            report.Status = IncidentReportStatus.Submitted;
            report.SubmittedAtUtc = DateTime.UtcNow;
            return report;
        }, ct);
        return Describe(saved);
    }

    public async Task<IncidentReportResponse> AssessAsync(Guid id, IncidentAssessmentInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsAssess, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "Incidents", async () =>
        {
            var report = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Incident report not found.");
            CheckVersion(report.RowVersion, input.RowVersion);
            if (report.Status is not (IncidentReportStatus.Submitted or IncidentReportStatus.UnderReview))
                throw new InvalidOperationException("Only submitted or under-review reports can be assessed.");
            if (input.Status == IncidentReportStatus.UnderReview)
            {
                report.Status = IncidentReportStatus.UnderReview;
                report.AssessmentRemarks = input.AssessmentRemarks;
            }
            else if (input.Status == IncidentReportStatus.Accepted)
            {
                report.Status = IncidentReportStatus.Accepted;
                report.AssessmentRemarks = input.AssessmentRemarks;
                report.AssessedAtUtc = DateTime.UtcNow;
                report.CompletedAtUtc = DateTime.UtcNow;
            }
            else if (input.Status == IncidentReportStatus.Dismissed)
            {
                if (string.IsNullOrWhiteSpace(input.DismissalReason))
                    throw new ArgumentException("A dismissal reason is required.");
                report.Status = IncidentReportStatus.Dismissed;
                report.DismissalReason = input.DismissalReason.Trim();
                report.AssessmentRemarks = input.AssessmentRemarks;
                report.AssessedAtUtc = DateTime.UtcNow;
                report.CompletedAtUtc = DateTime.UtcNow;
            }
            else throw new ArgumentException("Assessment status must be UnderReview, Accepted or Dismissed.");
            return report;
        }, ct);
        return Describe(saved);
    }

    public async Task<IncidentAttachmentResponse> UploadAttachmentAsync(Guid id, IFormFile file, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsManage, true);
        if (file.Length <= 0 || file.Length > 10 * 1024 * 1024)
            throw new ArgumentException("Attachment must be greater than zero and at most 10 MB.");
        var allowed = new[] { "application/pdf", "image/jpeg", "image/png", "application/vnd.openxmlformats-officedocument.wordprocessingml.document" };
        if (!allowed.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Attachment type is not allowed.");
        var saved = await repository.WriteAsync(actor.CompanyId, "Incidents.Attachments", async () =>
        {
            var report = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Incident report not found.");
            CheckVersion(report.RowVersion, rowVersion);
            if (report.Status is not (IncidentReportStatus.Draft or IncidentReportStatus.Submitted or IncidentReportStatus.UnderReview))
                throw new InvalidOperationException("Attachments can only be added while the report is draft or in review.");
            var (storageKey, fileSize) = await storage.SaveAsync(actor.CompanyId, report.Id, file, ct);
            var attachment = new IncidentAttachment
            {
                CompanyId = actor.CompanyId,
                IncidentReportId = report.Id,
                FileName = Path.GetFileName(file.FileName),
                ContentType = file.ContentType,
                FileSize = fileSize,
                StorageKey = storageKey
            };
            repository.AddAttachment(attachment);
            return attachment;
        }, ct);
        return new(saved.Id, saved.FileName, saved.ContentType, saved.FileSize, saved.UploadedAtUtc);
    }

    public async Task RemoveAttachmentAsync(Guid reportId, Guid attachmentId, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsManage, true);
        await repository.WriteAsync(actor.CompanyId, "Incidents.Attachments", async () =>
        {
            var report = await repository.GetAsync(actor.CompanyId, reportId, true, ct)
                ?? throw new KeyNotFoundException("Incident report not found.");
            CheckVersion(report.RowVersion, rowVersion);
            var attachment = report.Attachments.SingleOrNull(a => a.Id == attachmentId && !a.IsRemoved)
                ?? throw new KeyNotFoundException("Attachment not found.");
            if (report.Status is not (IncidentReportStatus.Draft or IncidentReportStatus.Submitted or IncidentReportStatus.UnderReview))
                throw new InvalidOperationException("Attachments can only be removed while the report is draft or in review.");
            attachment.IsRemoved = true;
            await storage.RemoveAsync(attachment.StorageKey, ct);
            return true;
        }, ct);
    }

    public async Task<(byte[] Bytes, string FileName, string ContentType)> DownloadAttachmentAsync(
        Guid reportId, Guid attachmentId, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsIncidentPermissions.IncidentsRead, false);
        var report = await repository.GetAsync(actor.CompanyId, reportId, false, ct)
            ?? throw new KeyNotFoundException("Incident report not found.");
        var attachment = report.Attachments.SingleOrDefault(x => x.Id == attachmentId && !x.IsRemoved)
            ?? throw new KeyNotFoundException("Attachment not found.");
        return await storage.ReadAsync(attachment.StorageKey, ct);
    }

    private static IncidentReportResponse Describe(IncidentReport report) =>
        new(report.Id, report.ReportNumber, report.ReporterEmployeeId, report.IncidentTypeId,
            report.IncidentAtUtc, report.Location, report.Description, report.AllegedViolations,
            report.EvidenceRemarks, report.Remarks, report.Status, report.AssessmentRemarks,
            report.DismissalReason, report.ConvertedCaseId, report.SubmittedAtUtc, report.AssessedAtUtc,
            report.CompletedAtUtc, report.CreatedAtUtc, report.UpdatedAtUtc, report.RowVersion,
            report.Participants.OrderBy(x => x.Role).Select(x =>
                new IncidentParticipantResponse(x.Id, x.EmployeeId, x.Role, x.Remarks)).ToArray(),
            report.Witnesses.OrderBy(x => x.Name).Select(x =>
                new IncidentWitnessResponse(x.Id, x.EmployeeId, x.Name, x.ContactDetails, x.Remarks)).ToArray(),
            report.Attachments.Where(x => !x.IsRemoved).Select(x =>
                new IncidentAttachmentResponse(x.Id, x.FileName, x.ContentType, x.FileSize, x.UploadedAtUtc)).ToArray());

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}

internal static class EnumerableIncidentExtensions
{
    internal static T? SingleOrNull<T>(this IEnumerable<T> source, Func<T, bool> predicate)
        where T : class =>
        source.Where(predicate).Take(2).ToArray().Length == 1
            ? source.First(predicate)
            : null;
}

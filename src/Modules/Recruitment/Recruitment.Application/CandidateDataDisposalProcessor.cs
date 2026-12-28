using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class CandidateDataDisposalProcessor(
    ICandidateRepository repository,
    ICandidateFileStorage storage,
    IVacancyDirectory businessDates,
    TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task ProcessDueAsync(CancellationToken ct)
    {
        foreach (var company in await repository.RetentionCompaniesAsync(ct))
        {
            var today = await businessDates.BusinessDateAsync(company, ct);
            foreach (var candidate in await repository.DueRetentionCandidatesAsync(company, today, 50, ct))
            {
                await repository.WriteAsync(async () =>
                {
                    var current = await repository.FindAsync(company, candidate.Id, true, ct);
                    if (current is null || current.DataDisposed || current.LegalHold || current.EmployeeId.HasValue ||
                        current.RetainUntil is not { } retainUntil || retainUntil > today)
                        return false;

                    var root = current.Disposition == CandidateDisposition.Merged && current.MergedIntoId is Guid canonicalId
                        ? await repository.FindAsync(company, canonicalId, false, ct)
                        : current;
                    if (root is null) return false;

                    var aliases = await repository.AliasesAsync(company, root.Id, ct);
                    var profiles = aliases.Prepend(root).ToArray();
                    var ids = profiles.Select(x => x.Id).ToArray();
                    if (profiles.Any(x => x.LegalHold || x.EmployeeId.HasValue) ||
                        profiles.Any(x => !x.DataDisposed && (x.RetainUntil is not { } aliasDate || aliasDate > today)) ||
                        await repository.HasActiveApplicationsAsync(company, ids, ct))
                        return false;

                    var dueProfiles = profiles.Where(x => !x.DataDisposed).ToArray();
                    foreach (var profile in dueProfiles) profile.DisposePersonalData();
                    var dueIds = dueProfiles.Select(x => x.Id).ToArray();
                    await repository.RemoveCandidateProfileDetailsAsync(company, dueIds, Now, ct);
                    repository.Add(new CandidateEvent(Guid.NewGuid(), company, current.Id, Guid.Empty,
                        "Candidate data disposed", null, null, null, null, null, Now));
                    return true;
                }, ct);
            }
        }

        var failures = new List<Exception>();
        foreach (var deletion in await repository.PendingFileDeletionsAsync(Now, 100, ct))
        {
            try
            {
                await storage.DeleteAsync(deletion.StorageKey, ct);
                await repository.CompleteFileDeletionAsync(deletion.Id, ct);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                await repository.RetryFileDeletionAsync(deletion.Id, Now, ct);
                failures.Add(new InvalidOperationException($"Candidate file disposal failed ({error.GetType().Name}).", error));
            }
        }
        if (failures.Count > 0) throw new AggregateException("One or more candidate file deletions will be retried.", failures);
    }
}

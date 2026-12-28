using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class CandidateService(IRecruitmentAccess access, ICandidateRepository repository, ICandidateEmploymentDirectory employees,
    IRecruitmentSettingsRepository settings, ICandidateFileStorage storage, IVacancyRepository vacancies, IVacancyDirectory date,
    ApplicationRegistration registration, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<CandidateSummary[]> ListAsync(CandidateListQuery query, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesRead, false);
        var search = query.Search?.Trim();
        if (query.Offset < 0 || search?.Length > 200 || query.Availability is { } availability && !Enum.IsDefined(availability))
            throw new ArgumentException("Check the candidate filters.");
        var matches = string.IsNullOrEmpty(search) ? [] : (await employees.EmployeesAsync(actor.CompanyId, null, ct))
            .Where(x => x.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || x.EmployeeNumber.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Id).ToArray();
        var rows = await repository.ListAsync(actor.CompanyId, query with { Search = search }, matches, ct);
        var identities = await EmploymentNamesAsync(actor.CompanyId, rows, ct);
        return rows.Select(x => Describe(x, identities)).ToArray();
    }

    public async Task<CandidateOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesRead, false);
        var source = await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.Source, ct);
        var categories = await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.TalentPoolCategory, ct);
        return new(source.Where(x => x.IsActive).Select(x => new ManpowerOption(x.Id, x.Name)).ToArray(),
            categories.Where(x => x.IsActive).Select(x => new ManpowerOption(x.Id, x.Name)).ToArray(),
            Permit(actor, RecruitmentPermissions.CandidatesManage) ? await employees.EmployeesAsync(actor.CompanyId, null, ct) : []);
    }

    public async Task<CandidateResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesRead, false);
        return await DetailAsync(actor, await FindAsync(actor, id, false, ct), ct);
    }

    public async Task<CandidateResponse> SaveAsync(Guid? id, CandidateInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesManage, true);
        if (input.Profile is null) throw new ArgumentException("Candidate profile details are required.");
        if (id is null && input.EmployeeId is Guid employee && !(await employees.EmployeesAsync(actor.CompanyId, [employee], ct)).Any(x => x.Id == employee && x.Eligible))
            throw new ArgumentException("Select an eligible employee in the selected company.");
        var saved = await repository.WriteAsync(async () =>
        {
            if (id is null && await repository.ReplayAsync(actor.CompanyId, input.CreationKey, ct) is { } replay)
            {
                if (replay.EmployeeId != input.EmployeeId) throw new InvalidOperationException("The creation key is already in use.");
                return replay;
            }
            var item = id is Guid key ? await FindAsync(actor, key, true, ct) : new Candidate(actor.CompanyId, input.CreationKey, input.EmployeeId, Now);
            if (id.HasValue)
            {
                CheckVersion(item, input.RowVersion);
                if (item.EmployeeId != input.EmployeeId) throw new ArgumentException("The employee association cannot be changed from the candidate editor.");
            }
            if (input.Profile.SourceId is Guid source && await settings.LoadReferenceAsync(actor.CompanyId, ReferenceKind.Source, source, ct) is not { IsActive: true })
                throw new ArgumentException("Select an active recruitment source in this company.");
            item.Configure(input.Profile);
            if (!id.HasValue) repository.Add(item);
            Record(actor, item, id.HasValue ? "Profile updated" : "Candidate registered");
            return item;
        }, ct);
        return await DetailAsync(actor, saved, ct);
    }

    public Task<CandidateResponse> TalentAsync(Guid id, CandidateTalentInput input, CancellationToken ct) =>
        ChangeAsync(id, RecruitmentPermissions.CandidatesManage, input.RowVersion, async (actor, item) =>
        {
            if (input.CategoryId is Guid category && await settings.LoadReferenceAsync(actor.CompanyId, ReferenceKind.TalentPoolCategory, category, ct) is not { IsActive: true })
                throw new ArgumentException("Select an active talent pool category in this company.");
            item.SetTalentPool(input.CategoryId, input.Availability, input.Tags ?? []);
            Record(actor, item, "Talent pool updated");
        }, ct);

    public Task<CandidateResponse> ConsentAsync(Guid id, CandidateConsentInput input, CancellationToken ct) =>
        ChangeAsync(id, RecruitmentPermissions.CandidatePrivacy, input.RowVersion, (actor, item) =>
        {
            var version = Required(input.NoticeVersion, 80, "Enter the privacy notice version.");
            item.SetConsent(input.RecruitmentConsent, input.TalentPoolConsent);
            repository.Add(new CandidateEvent(Guid.NewGuid(), actor.CompanyId, item.Id, actor.UserId, "Consent recorded",
                Required(input.Reason, 500, "Record how the consent was obtained or withdrawn."), version,
                input.RecruitmentConsent, input.TalentPoolConsent, null, Now));
            return Task.CompletedTask;
        }, ct);

    public Task<CandidateResponse> RetentionAsync(Guid id, CandidateRetentionInput input, CancellationToken ct) =>
        ChangeAsync(id, RecruitmentPermissions.CandidatePrivacy, input.RowVersion, (actor, item) =>
        {
            item.SetRetention(input.RetainUntil, input.LegalHold);
            Record(actor, item, input.LegalHold ? "Retention updated with legal hold" : "Retention updated",
                Required(input.Reason, 500, "Enter a retention or hold reason."));
            return Task.CompletedTask;
        }, ct);

    public Task<CandidateResponse> ArchiveAsync(Guid id, CandidateArchiveInput input, CancellationToken ct) =>
        ChangeAsync(id, RecruitmentPermissions.CandidatesManage, input.RowVersion, (actor, item) =>
        {
            item.SetArchive(input.Archived);
            Record(actor, item, input.Archived ? "Archived" : "Restored", Required(input.Reason, 500, "Enter an archive or restore reason."));
            return Task.CompletedTask;
        }, ct);

    public async Task<CandidateDuplicate[]> DuplicatesAsync(Guid id, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesMerge, false);
        var candidate = await FindAsync(actor, id, false, ct);
        var duplicates = await repository.DuplicatesAsync(actor.CompanyId, candidate, ct);
        var identities = await EmploymentNamesAsync(actor.CompanyId, duplicates, ct);
        return duplicates.Select(x => new CandidateDuplicate(Describe(x, identities),
            candidate.NormalizedEmail is not null && candidate.NormalizedEmail == x.NormalizedEmail,
            candidate.NormalizedPhone is not null && candidate.NormalizedPhone == x.NormalizedPhone,
            candidate.EmployeeId.HasValue && candidate.EmployeeId == x.EmployeeId)).ToArray();
    }

    public async Task<CandidateResponse> MergeAsync(Guid id, CandidateMergeInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesMerge, true);
        var reason = Required(input.Reason, 500, "Enter the basis for treating the profiles as one candidate.");
        var result = await repository.WriteAsync(async () =>
        {
            var source = await FindAsync(actor, id, true, ct);
            var target = await FindAsync(actor, input.TargetId, true, ct);
            if (source.Disposition == CandidateDisposition.Merged && source.MergedIntoId == target.Id) return target;
            CheckVersion(source, input.SourceVersion);
            CheckVersion(target, input.TargetVersion);
            source.MergeInto(target);
            var applications = await repository.TrackedApplicationsAsync(actor.CompanyId, source.Id, ct);
            foreach (var application in applications)
            {
                if (application.IsActive && await repository.HasActiveApplicationAsync(actor.CompanyId, target.Id, application.VacancyId, ct))
                    throw new InvalidOperationException("Both profiles have an active application to the same vacancy. Resolve that conflict before merging.");
                application.Relink(target);
            }
            foreach (var alias in await repository.AliasesAsync(actor.CompanyId, source.Id, ct)) alias.RepointAlias(source, target);
            target.Touch();
            Record(actor, source, "Merged into candidate", reason, target.Id);
            Record(actor, target, "Candidate linked", reason, source.Id);
            return target;
        }, ct);
        return await DetailAsync(actor, result, ct);
    }

    public async Task<CandidateNote> AddNoteAsync(Guid id, CandidateNoteInput input, CancellationToken ct)
    {
        var actor = Require(input.Confidential ? RecruitmentPermissions.CandidateNotesManage : RecruitmentPermissions.CandidatesManage, true);
        var text = Required(input.Text, 2500, "Enter a note of 1 to 2500 characters.");
        return await repository.WriteAsync(async () =>
        {
            (await FindAsync(actor, id, true, ct)).RequireActive();
            var note = new CandidateNote(Guid.NewGuid(), actor.CompanyId, id, actor.UserId, text, input.Confidential, Now);
            repository.Add(note);
            return note;
        }, ct);
    }

    public async Task<CandidateFileItem> UploadAsync(Guid id, string purpose, byte[] version, ManpowerUpload upload, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesManage, true);
        if (purpose is not ("Resume" or "Supporting")) throw new ArgumentException("Choose a resume or supporting document.");
        var candidate = await FindAsync(actor, id, false, ct);
        candidate.RequireActive();
        CheckVersion(candidate, version);
        var saved = await storage.SaveAsync(actor.CompanyId, id, upload, ct);
        var fileId = Guid.NewGuid();
        try
        {
            return await repository.WriteAsync(async () =>
            {
                var current = await FindAsync(actor, id, true, ct);
                current.RequireActive();
                CheckVersion(current, version);
                var files = await repository.FilesAsync(actor.CompanyId, id, ct);
                if (files.Any(x => x.Checksum == saved.Checksum)) throw new InvalidOperationException("This file is already on the candidate profile.");
                if (files.Length >= 30) throw new InvalidOperationException("A candidate can have up to 30 attachments.");
                var file = new CandidateFile(fileId, actor.CompanyId, id, actor.UserId, purpose, saved.Name, saved.ContentType, saved.Size, saved.Key, saved.Checksum, Now);
                repository.Add(file);
                current.Touch();
                Record(actor, current, "Document uploaded");
                return Describe(file);
            }, ct);
        }
        catch
        {
            try
            {
                if (await repository.FileAsync(actor.CompanyId, fileId, CancellationToken.None) is null)
                    await storage.DeleteAsync(saved.Key, CancellationToken.None);
            }
            catch { }
            throw;
        }
    }

    public async Task<ManpowerFileContent> OpenAsync(Guid id, Guid fileId, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesRead, false);
        var candidate = await FindAsync(actor, id, false, ct);
        var file = (await repository.FilesAsync(actor.CompanyId, id, ct)).FirstOrDefault(x => x.Id == fileId) ?? throw new KeyNotFoundException();
        await repository.WriteAsync(() => { Record(actor, candidate, "Document accessed"); return Task.FromResult(true); }, ct);
        var content = await storage.OpenAsync(file.StorageKey, ct) ?? throw new KeyNotFoundException();
        return new(content, file.Name, file.ContentType);
    }

    public async Task<CandidateApplicationItem> ApplyAsync(Guid id, CandidateApplicationInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.CandidatesManage, true);
        if (!Permit(actor, RecruitmentPermissions.VacanciesRead)) throw new UnauthorizedAccessException();
        var today = await date.BusinessDateAsync(actor.CompanyId, ct);
        return await repository.WriteAsync(async () =>
        {
            var candidate = await FindAsync(actor, id, true, ct);
            var vacancy = await vacancies.VacancyAsync(actor.CompanyId, input.VacancyId, false, ct) ?? throw new KeyNotFoundException();
            if (await repository.ApplicationReplayAsync(actor.CompanyId, input.SubmissionKey, ct) is { } prior)
            {
                if (prior.CandidateId != candidate.Id || prior.VacancyId != vacancy.Id) throw new InvalidOperationException("The submission key is already in use.");
                return Describe(prior, vacancy.Title);
            }
            if (await repository.HasActiveApplicationAsync(actor.CompanyId, id, vacancy.Id, ct))
                throw new InvalidOperationException("This candidate already has an active application to the vacancy.");
            if (!await registration.AllowsReapplicationAsync(actor.CompanyId, vacancy.Id, ct) &&
                await repository.HasApplicationAsync(actor.CompanyId, candidate.Id, vacancy.Id, ct))
                throw new InvalidOperationException("Reapplication to this vacancy is not enabled.");
            var item = await registration.CreateAsync(candidate, vacancy, null, input.SubmissionKey, actor.UserId, today, Now, ct);
            repository.Add(item);
            if (candidate.EmployeeId is null && candidate.RecruitmentConsent && candidate.EmailVerifiedAtUtc.HasValue)
                repository.Add(new ApplicantCommunication(actor.CompanyId, candidate.Id, item.Id, null,
                    ApplicantCommunicationType.ApplicationReceived, null, null, Now));
            Record(actor, candidate, "Application registered");
            return Describe(item, vacancy.Title);
        }, ct);
    }

    private async Task<CandidateResponse> ChangeAsync(Guid id, string permission, byte[]? version, Func<RecruitmentActor, Candidate, Task> change, CancellationToken ct)
    {
        var actor = Require(permission, true);
        var item = await repository.WriteAsync(async () =>
        {
            var candidate = await FindAsync(actor, id, true, ct);
            CheckVersion(candidate, version);
            await change(actor, candidate);
            return candidate;
        }, ct);
        return await DetailAsync(actor, item, ct);
    }

    private async Task<CandidateResponse> DetailAsync(RecruitmentActor actor, Candidate item, CancellationToken ct)
    {
        var employer = await EmploymentNamesAsync(actor.CompanyId, [item], ct);
        var profile = new CandidateProfile(item.FirstName, item.LastName, item.Email, item.Phone, item.Address, item.SourceId, item.Background());
        var history = (await repository.HistoryAsync(actor.CompanyId, item.Id, ct)).Select(x =>
            !Permit(actor, RecruitmentPermissions.CandidatePrivacy) && x.EventType.StartsWith("Retention", StringComparison.Ordinal)
                ? x with { Reason = null } : x).ToArray();
        var files = await repository.FilesAsync(actor.CompanyId, item.Id, ct);
        var notes = await repository.NotesAsync(actor.CompanyId, item.Id,
            Permit(actor, RecruitmentPermissions.CandidateNotesRead) || Permit(actor, RecruitmentPermissions.CandidateNotesManage), ct);
        var applications = await repository.ApplicationsAsync(actor.CompanyId, item.Id, ct);
        return new(Describe(item, employer), profile, item.EmployeeId, item.RecruitmentConsent, item.TalentPoolConsent, item.RetainUntil, item.LegalHold,
            files.DistinctBy(x => x.Checksum).Select(Describe).ToArray(), notes, history,
            applications.Select(x => Describe(x.Application, x.VacancyTitle)).ToArray());
    }

    private async Task<Dictionary<Guid, string>> EmploymentNamesAsync(Guid company, Candidate[] candidates, CancellationToken ct)
    {
        var ids = candidates.Where(x => x.EmployeeId.HasValue).Select(x => x.EmployeeId!.Value).Distinct().ToArray();
        return ids.Length == 0 ? [] : (await employees.EmployeesAsync(company, ids, ct)).ToDictionary(x => x.Id, x => x.Name);
    }

    private RecruitmentActor Require(string permission, bool write)
    {
        var actor = access.RequireCompany(permission, write);
        if (permission != RecruitmentPermissions.CandidatesRead && !Permit(actor, RecruitmentPermissions.CandidatesRead))
            throw new UnauthorizedAccessException();
        return actor;
    }

    private bool Permit(RecruitmentActor actor, string permission) => access.HasCompanyPermission(actor.CompanyId, permission);

    private async Task<Candidate> FindAsync(RecruitmentActor actor, Guid id, bool track, CancellationToken ct) =>
        await repository.FindAsync(actor.CompanyId, id, track, ct) ?? throw new KeyNotFoundException();

    private static void CheckVersion(Candidate candidate, byte[]? version)
    {
        if (version is not { Length: 8 } || !candidate.RowVersion.SequenceEqual(version))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private void Record(RecruitmentActor actor, Candidate item, string action, string? reason = null, Guid? related = null) =>
        repository.Add(new CandidateEvent(Guid.NewGuid(), actor.CompanyId, item.Id, actor.UserId, action, reason, null, null, null, related, Now));

    private static string Required(string? value, int maximum, string message) =>
        value?.Trim() is { Length: > 0 } text && text.Length <= maximum ? text : throw new ArgumentException(message);

    private static CandidateSummary Describe(Candidate x, IReadOnlyDictionary<Guid, string> employees) =>
        new(x.Id, x.Number, x.EmployeeId is Guid id ? employees.GetValueOrDefault(id, "Internal employee") : $"{x.FirstName} {x.LastName}",
            x.EmployeeId.HasValue, x.SourceId, x.TalentCategoryId, x.Availability.ToString(), x.Disposition.ToString(), x.MergedIntoId, x.Tags(), x.RowVersion);

    private static CandidateFileItem Describe(CandidateFile x) => new(x.Id, x.CandidateId, x.Name, x.Purpose, x.ContentType, x.Size, x.UploadedAtUtc);
    private static CandidateApplicationItem Describe(JobApplication x, string title) => new(x.Id, x.Number, x.VacancyId, title,
        x.PipelineSnapshot().First(stage => stage.StageId == x.CurrentStageId).Name, x.IsActive, x.SubmittedAtUtc);
}

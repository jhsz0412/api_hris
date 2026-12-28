using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class ApplicationPipelineService(IRecruitmentAccess access, IApplicationPipelineRepository pipeline,
    IVacancyRepository vacancies, IRecruitmentSettingsRepository settings,
    ICandidateEmploymentDirectory employees, ICareersDirectory companies, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<PipelineRow[]> ListAsync(PipelineFilter filter, CancellationToken ct)
    {
        var (actor, assigned) = Require(false);
        if (filter.Offset < 0 || filter.From.HasValue && filter.To < filter.From || filter.To == DateOnly.MaxValue)
            throw new ArgumentException("Check the pipeline date filters and offset.");
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
        var rows = await pipeline.ListAsync(actor.CompanyId, assigned, filter, ToUtc(filter.From, zone), ToUtc(filter.To?.AddDays(1), zone), ct);
        var roster = await NamesAsync(actor.CompanyId, rows, ct);
        return rows.Select(x => Describe(x, roster)).ToArray();
    }

    public async Task<PipelineOptions> OptionsAsync(CancellationToken ct)
    {
        var (actor, _) = Require(false);
        var options = (await vacancies.ListAsync(actor.CompanyId, 0, false, ct)).Select(x => new ManpowerOption(x.Vacancy.Id, x.Vacancy.Title)).ToArray();
        var roster = (await employees.EmployeesAsync(actor.CompanyId, null, ct)).Select(x => new ManpowerOption(x.Id, x.Name)).ToArray();
        var stages = await ReferencesAsync(actor.CompanyId, ReferenceKind.Stage, false, ct);
        var sources = await ReferencesAsync(actor.CompanyId, ReferenceKind.Source, false, ct);
        var rejection = await ReferencesAsync(actor.CompanyId, ReferenceKind.RejectionReason, true, ct);
        var withdrawal = await ReferencesAsync(actor.CompanyId, ReferenceKind.WithdrawalReason, true, ct);
        return new(options, roster, stages, sources, rejection, withdrawal,
            access.HasCompanyWidePermission(actor.CompanyId, RecruitmentPermissions.PipelineManage));
    }

    public async Task<PipelineDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var (actor, assigned) = Require(false);
        var row = await pipeline.LoadDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (assigned.HasValue && row.Application.RecruiterEmployeeId != assigned) throw new KeyNotFoundException();
        var roster = await NamesAsync(actor.CompanyId, [row], ct);
        return new(Describe(row, roster), row.Application.PipelineSnapshot(), row.Application.Screening(), row.Application.ScreeningRecommendation,
            await pipeline.ActivityAsync(actor.CompanyId, id, ct));
    }

    public async Task ChangeAsync(Guid id, PipelineTransitionInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(true);
        await ApplyAsync(actor, assigned, id, input, false, ct);
    }

    public async Task<PipelineBulkResult[]> BulkAsync(PipelineBulkInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(true);
        if (input.Applications is not { Length: > 0 and <= 40 } apps || apps.Any(x => x is null) || apps.Select(x => x.Id).Distinct().Count() != apps.Length ||
            (input.Advance && (input.Outcome.HasValue || input.ReasonId.HasValue)) || (!input.Advance && !input.Outcome.HasValue))
            throw new ArgumentException("Choose one action and up to 40 distinct applications.");
        var result = new List<PipelineBulkResult>(apps.Length);
        foreach (var app in apps)
        {
            try
            {
                await ApplyAsync(actor, assigned, app.Id, new(null, input.Outcome, input.ReasonId, input.Note, app.RowVersion), input.Advance, ct);
                result.Add(new(app.Id, true, null));
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException)
            {
                result.Add(new(app.Id, false, error.Message));
            }
            catch (KeyNotFoundException) { result.Add(new(app.Id, false, "Application unavailable.")); }
        }
        return result.ToArray();
    }

    public async Task ReviewAsync(Guid id, ScreeningReviewInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(true);
        var note = Note(input.Note) ?? throw new ArgumentException("Record the evidence for the screening recommendation.");
        await pipeline.WriteAsync(async () =>
        {
            var application = await LoadAsync(actor, assigned, id, input.RowVersion, ct);
            if (application.CurrentStage().Code != "SCREENING")
                throw new InvalidOperationException("Move the application to Screening before recording a screening review.");
            var configured = application.ScreeningTemplate() ?? new ScreeningSnapshot([], [], []);
            var snapshot = configured.WithAnswers(input.Answers ?? [], true);
            application.ReviewScreening(input.Recommendation ?? "", snapshot, Now);
            Record(actor, application, "Screening reviewed", application.CurrentStageId, application.CurrentStageId, $"{input.Recommendation}: {note}");
            return true;
        }, ct);
    }

    public async Task AssignAsync(Guid id, PipelineAssignmentInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(true);
        if (assigned.HasValue) throw new UnauthorizedAccessException();
        if (input.RecruiterId is Guid recruiter && !(await employees.EmployeesAsync(actor.CompanyId, [recruiter], ct)).Any(x => x.Id == recruiter && x.Eligible))
            throw new ArgumentException("Choose an eligible recruiter in this company.");
        await pipeline.WriteAsync(async () =>
        {
            var application = await LoadAsync(actor, null, id, input.RowVersion, ct);
            application.Assign(input.RecruiterId);
            Record(actor, application, "Recruiter assignment changed", null, null, null);
            return true;
        }, ct);
    }

    public async Task<ScreeningResponse> ScreeningAsync(Guid vacancyId, CancellationToken ct)
    {
        var (actor, assigned) = Require(false);
        if (assigned.HasValue) throw new UnauthorizedAccessException();
        await RequireVacancy(actor.CompanyId, vacancyId, ct);
        return Describe(await pipeline.ScreeningAsync(actor.CompanyId, vacancyId, false, ct));
    }

    public async Task<ScreeningResponse> SaveScreeningAsync(Guid vacancyId, ScreeningInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(true);
        if (assigned.HasValue) throw new UnauthorizedAccessException();
        var result = await pipeline.WriteAsync(async () =>
        {
            await RequireVacancy(actor.CompanyId, vacancyId, ct);
            var existing = await pipeline.ScreeningAsync(actor.CompanyId, vacancyId, true, ct);
            if (existing is not null) CheckVersion(existing.RowVersion, input.RowVersion);
            else if (input.RowVersion is not null) throw new InvalidOperationException("Reload the screening configuration.");
            var item = existing ?? new VacancyScreening(actor.CompanyId, vacancyId);
            item.Configure(input.Questions ?? [], input.Criteria ?? [], input.StageTargetDays, input.AllowReapplication);
            if (existing is null) pipeline.Add(item);
            return item;
        }, ct);
        return Describe(result);
    }

    private Task<bool> ApplyAsync(RecruitmentActor actor, Guid? assigned, Guid id, PipelineTransitionInput input, bool next, CancellationToken ct) =>
        pipeline.WriteAsync(async () =>
        {
            var row = await pipeline.LoadDetailAsync(actor.CompanyId, id, ct);
            if (row is null || assigned.HasValue && row.Application.RecruiterEmployeeId != assigned)
                throw new KeyNotFoundException();
            var item = row.Application;
            CheckVersion(item.RowVersion, input.RowVersion);
            var from = item.CurrentStageId;
            var note = Note(input.Note);
            if (input.Outcome is { } outcome)
            {
                var kind = outcome switch
                {
                    ApplicationOutcome.Rejected => ReferenceKind.RejectionReason,
                    ApplicationOutcome.Withdrawn => ReferenceKind.WithdrawalReason,
                    _ => throw new ArgumentException("Use the offer workflow for an offer decline.")
                };
                if (input.StageId.HasValue || input.ReasonId is not Guid reason ||
                    await settings.LoadReferenceAsync(actor.CompanyId, kind, reason, ct) is not { IsActive: true })
                    throw new ArgumentException("Select an active reason for the selected outcome.");
                item.End(outcome, reason, Now);
                Record(actor, item, "Application closed", from, null, note);
                NotifyApplicant(actor.CompanyId, row.Candidate, item, ApplicantCommunicationType.ApplicationClosed, null);
            }
            else
            {
                if (input.ReasonId.HasValue) throw new ArgumentException("Reasons are used for terminal outcomes.");
                var to = next ? item.NextStage()?.StageId : input.StageId;
                if (!to.HasValue) throw new ArgumentException("Choose a destination stage.");
                item.Advance(to.Value, Now);
                Record(actor, item, "Stage changed", from, to, note);
                NotifyApplicant(actor.CompanyId, row.Candidate, item, ApplicantCommunicationType.ApplicationStageUpdated,
                    item.CurrentStage().Code);
            }
            return true;
        }, ct);

    private (RecruitmentActor Actor, Guid? Assigned) Require(bool write)
    {
        var permission = write ? RecruitmentPermissions.PipelineManage : RecruitmentPermissions.PipelineRead;
        var actor = access.RequireCompany(permission, write);
        if (!access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CandidatesRead))
            throw new UnauthorizedAccessException();
        return (actor, access.HasCompanyWidePermission(actor.CompanyId, permission) ? null : actor.EmployeeId ?? throw new UnauthorizedAccessException());
    }

    private async Task<JobApplication> LoadAsync(RecruitmentActor actor, Guid? assigned, Guid id, byte[]? version, CancellationToken ct)
    {
        var item = await pipeline.LoadAsync(actor.CompanyId, id, ct);
        if (item is null || assigned.HasValue && item.RecruiterEmployeeId != assigned) throw new KeyNotFoundException();
        CheckVersion(item.RowVersion, version);
        return item;
    }

    private async Task RequireVacancy(Guid company, Guid id, CancellationToken ct)
    {
        if (await vacancies.VacancyAsync(company, id, false, ct) is null) throw new KeyNotFoundException();
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(Guid company, PipelineApplicationRow[] rows, CancellationToken ct)
    {
        var ids = rows.SelectMany(x => new[] { x.Candidate.EmployeeId, x.Application.RecruiterEmployeeId }).OfType<Guid>().Distinct().ToArray();
        return ids.Length == 0 ? [] : (await employees.EmployeesAsync(company, ids, ct)).ToDictionary(x => x.Id, x => x.Name);
    }

    private async Task<ManpowerOption[]> ReferencesAsync(Guid company, ReferenceKind kind, bool activeOnly, CancellationToken ct) =>
        (await settings.ListReferencesAsync(company, kind, ct)).Where(x => x.IsActive || !activeOnly).Select(x => new ManpowerOption(x.Id, x.Name)).ToArray();

    private PipelineRow Describe(PipelineApplicationRow row, IReadOnlyDictionary<Guid, string> roster)
    {
        var item = row.Application;
        var stage = item.CurrentStage();
        var entered = DateTime.SpecifyKind(item.StageEnteredAtUtc ?? item.SubmittedAtUtc, DateTimeKind.Utc);
        var days = Math.Max(0, (int)(((item.OutcomeAtUtc ?? Now) - entered).TotalDays));
        var next = item.CanAdvance() ? item.NextStage() : null;
        return new(item.Id, item.Number, row.Candidate.Id, row.Candidate.EmployeeId is Guid employee ? roster.GetValueOrDefault(employee, "Internal employee") :
            $"{row.Candidate.FirstName} {row.Candidate.LastName}", row.Vacancy.Id, row.Vacancy.Title, item.RecruiterEmployeeId,
            item.RecruiterEmployeeId is Guid recruiter ? roster.GetValueOrDefault(recruiter) : null, stage.StageId, stage.Name, item.Outcome?.ToString(),
            entered, days, item.IsActive && days >= (stage.TargetDays ?? 7), next?.StageId, next?.Name, item.RowVersion);
    }

    private void Record(RecruitmentActor actor, JobApplication application, string action, Guid? from, Guid? to, string? note) =>
        pipeline.Add(new ApplicationActivity(Guid.NewGuid(), actor.CompanyId, application.Id, action, from, to,
            application.Outcome, application.OutcomeReasonId, application.RecruiterEmployeeId, note, actor.UserId, Now));

    private void NotifyApplicant(Guid company, Candidate candidate, JobApplication application,
        ApplicantCommunicationType type, string? stageCode)
    {
        if (candidate.EmployeeId is null && candidate.RecruitmentConsent && candidate.EmailVerifiedAtUtc.HasValue)
            pipeline.Add(new ApplicantCommunication(company, candidate.Id, application.Id, null, type, stageCode, null, Now));
    }

    private static ScreeningResponse Describe(VacancyScreening? screening) => screening is null ? new([], [], 7, false, null)
        : new(screening.Questions(), screening.Criteria(), screening.StageTargetDays, screening.AllowReapplication, screening.RowVersion);

    private static void CheckVersion(byte[] current, byte[]? version)
    {
        if (version is not { Length: 8 } || !current.SequenceEqual(version)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private static string? Note(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Trim().Length > 1800) throw new ArgumentException("Keep the activity note within 1800 characters.");
        return value.Trim();
    }

    private static DateTime? ToUtc(DateOnly? date, TimeZoneInfo zone) => date is { } day ? TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone) : null;
}

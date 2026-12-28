using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class InterviewService(
    IRecruitmentAccess access,
    IInterviewRepository interviews,
    IApplicationPipelineRepository applications,
    IRecruitmentSettingsRepository settings,
    ICandidateEmploymentDirectory employees,
    ICareersDirectory companies,
    IInterviewAvailability availability,
    TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<InterviewOptions> OptionsAsync(CancellationToken ct)
    {
        var (actor, _) = RequireRead(false);
        var types = await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.InterviewType, ct);
        var roster = await employees.EmployeesAsync(actor.CompanyId, null, ct);
        var templates = await interviews.TemplatesAsync(actor.CompanyId, true, ct);
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var stageReferences = await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.Stage, ct);
        var interviewStages = stageReferences.Where(stage => stage.Code is "INTERVIEW" or "FINAL_INTERVIEW").ToArray();
        var applicationRows = new List<PipelineApplicationRow>();
        foreach (var stage in interviewStages)
            applicationRows.AddRange(await applications.ListAsync(actor.CompanyId, null,
                new(null, null, stage.Id, null, null, null, false, 0), null, null, ct));
        var candidateEmployeeIds = applicationRows.Select(item => item.Candidate.EmployeeId).OfType<Guid>().Distinct().ToArray();
        var candidateNames = candidateEmployeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(actor.CompanyId, candidateEmployeeIds, ct)).ToDictionary(item => item.Id, item => item.Name);
        var applicationOptions = applicationRows.Select(item => new InterviewApplicationOption(item.Application.Id,
            item.Application.Number, item.Candidate.EmployeeId is Guid employee
                ? candidateNames.GetValueOrDefault(employee, "Internal employee")
                : $"{item.Candidate.FirstName} {item.Candidate.LastName}", item.Vacancy.Title,
            stageReferences.Single(stage => stage.Id == item.Application.CurrentStageId).Name)).ToArray();
        return new(types.Where(x => x.IsActive).Select(x => new InterviewOption(x.Id, x.Name)).ToArray(),
            roster.Where(x => x.Eligible).Select(x => new InterviewOption(x.Id, x.Name)).ToArray(),
            templates.Select(Describe).ToArray(),
            applicationOptions,
            company.TimeZone,
            access.HasCompanyWidePermission(actor.CompanyId, RecruitmentPermissions.InterviewsManage));
    }

    public async Task<ScorecardTemplateDto[]> TemplatesAsync(CancellationToken ct)
    {
        var (actor, _) = RequireRead(false);
        return (await interviews.TemplatesAsync(actor.CompanyId, false, ct)).Select(Describe).ToArray();
    }

    public async Task<ScorecardTemplateDto> SaveTemplateAsync(Guid? id, ScorecardTemplateInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.InterviewsManage, true);
        var type = await settings.LoadReferenceAsync(actor.CompanyId, ReferenceKind.InterviewType, input.TypeId, ct);
        if (type is not { IsActive: true }) throw new ArgumentException("Select an active interview type in this company.");
        var saved = await interviews.WriteAsync(async () =>
        {
            InterviewScorecardTemplate template;
            if (id is Guid key)
            {
                template = await interviews.TemplateAsync(actor.CompanyId, key, true, ct) ?? throw new KeyNotFoundException();
                CheckVersion(template.RowVersion, input.RowVersion);
            }
            else
            {
                if (input.RowVersion is not null) throw new ArgumentException("A new scorecard cannot have a row version.");
                template = new InterviewScorecardTemplate(actor.CompanyId, input.TypeId);
            }
            template.Configure(input.Name ?? "", input.TypeId, input.Competencies ?? [], input.IsActive);
            if (id is null) interviews.Add(template);
            return template;
        }, ct);
        return Describe(saved);
    }

    public async Task<InterviewSummary[]> ListAsync(InterviewFilter filter, bool mine, CancellationToken ct)
    {
        var (actor, assigned) = RequireRead(mine);
        if (filter.Offset < 0 || filter.From.HasValue && filter.To < filter.From || filter.To == DateOnly.MaxValue ||
            filter.Status.HasValue && !Enum.IsDefined(filter.Status.Value))
            throw new ArgumentException("Check the interview filters.");
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
        var from = ToUtc(filter.From, zone);
        var until = ToUtc(filter.To?.AddDays(1), zone);
        var rows = await interviews.ListAsync(actor.CompanyId, assigned, from, until, filter.Status, filter.Offset, ct);
        var roster = await RosterAsync(actor.CompanyId, rows, ct);
        var typeNames = (await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.InterviewType, ct))
            .ToDictionary(x => x.Id, x => x.Name);
        return rows.Select(row => Describe(row, roster, typeNames)).ToArray();
    }

    public Task<InterviewDetail> GetAsync(Guid id, CancellationToken ct) => DetailAsync(id, false, ct);

    public Task<InterviewDetail> GetMineAsync(Guid id, CancellationToken ct) => DetailAsync(id, true, ct);

    private async Task<InterviewDetail> DetailAsync(Guid id, bool mine, CancellationToken ct)
    {
        var (actor, assigned) = RequireRead(mine);
        var row = await interviews.DetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (assigned.HasValue && !row.ParticipantIds.Contains(assigned.Value)) throw new KeyNotFoundException();
        var ownEmployee = actor.EmployeeId;
        var evaluations = await interviews.EvaluationsAsync(actor.CompanyId, id, ct);
        if (!access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.InterviewEvaluationsRead))
            evaluations = ownEmployee.HasValue && row.ParticipantIds.Contains(ownEmployee.Value)
                ? evaluations.Where(x => x.EvaluatorEmployeeId == ownEmployee.Value).ToArray() : [];
        var roster = await RosterAsync(actor.CompanyId, [row], ct);
        var typeNames = (await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.InterviewType, ct))
            .ToDictionary(x => x.Id, x => x.Name);
        var summaries = evaluations.Select(evaluation => new InterviewEvaluationDto(
            evaluation.Id, evaluation.EvaluatorEmployeeId,
            roster.GetValueOrDefault(evaluation.EvaluatorEmployeeId, "Unavailable evaluator"),
            evaluation.Status.ToString(), evaluation.Recommendation, evaluation.Summary, evaluation.Ratings(),
            evaluation.SubmittedAtUtc, evaluation.RowVersion)).ToArray();
        return new(Describe(row, roster, typeNames), row.Interview.Scorecard(), summaries,
            await interviews.HistoryAsync(actor.CompanyId, id, ct));
    }

    public async Task<InterviewSummary> ScheduleAsync(InterviewScheduleInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.InterviewsManage, true);
        var ids = InterviewerIds(input.InterviewerIds);
        await EligibleInterviewersAsync(actor.CompanyId, ids, ct);
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
        var (starts, ends) = NormalizeTimes(input.StartsAtLocal, input.EndsAtLocal, zone);
        var conflicts = await availability.ConflictsAsync(actor.CompanyId, ids, starts, ends, zone.Id, ct);
        if (conflicts.Length > 0) throw new InvalidOperationException(conflicts[0]);
        var type = await settings.LoadReferenceAsync(actor.CompanyId, ReferenceKind.InterviewType, input.TypeId, ct);
        if (type is not { IsActive: true }) throw new ArgumentException("Select an active interview type in this company.");
        InterviewScorecardSnapshot? scorecard = null;
        if (input.ScorecardTemplateId is Guid templateId)
        {
            var template = await interviews.TemplateAsync(actor.CompanyId, templateId, false, ct);
            if (template is not { IsActive: true } || template.TypeId != input.TypeId)
                throw new ArgumentException("Select an active scorecard for the selected interview type.");
            scorecard = template.Snapshot();
        }

        var row = await interviews.WriteAsync(async () =>
        {
            var applicationRow = await applications.LoadDetailAsync(actor.CompanyId, input.ApplicationId, ct) ?? throw new KeyNotFoundException();
            var application = applicationRow.Application;
            if (!application.IsActive || applicationRow.Candidate.Disposition != CandidateDisposition.Active ||
                !applicationRow.Candidate.RecruitmentConsent ||
                application.CurrentStage().Code is not ("INTERVIEW" or "FINAL_INTERVIEW"))
                throw new InvalidOperationException("Schedule interviews only for active applications in an interview stage.");
            if (await interviews.HasRoundAsync(actor.CompanyId, input.ApplicationId, input.Round, ct))
                throw new InvalidOperationException("That interview round already exists for this application.");
            if (await interviews.HasConflictAsync(actor.CompanyId, ids, starts, ends, null, ct))
                throw new InvalidOperationException("An interviewer already has an overlapping interview.");
            var item = new Interview(actor.CompanyId, input.ApplicationId, input.Round, input.TypeId, starts, ends, zone.Id,
                input.Location, input.MeetingUrl, input.Instructions, scorecard, actor.UserId, Now);
            interviews.Add(item);
            foreach (var employee in ids) interviews.Add(new InterviewParticipant(actor.CompanyId, item.Id, employee));
            Record(actor, item, "Interview scheduled", input.Round.ToString());
            NotifyApplicant(actor.CompanyId, applicationRow.Candidate, application, item,
                ApplicantCommunicationType.InterviewScheduled);
            return item;
        }, ct);
        var detail = await interviews.DetailAsync(actor.CompanyId, row.Id, ct) ?? throw new InvalidOperationException("The scheduled interview could not be reloaded.");
        var names = await RosterAsync(actor.CompanyId, [detail], ct);
        var typeNames = new Dictionary<Guid, string> { [type.Id] = type.Name };
        return Describe(detail, names, typeNames);
    }

    public async Task<InterviewSummary> RescheduleAsync(Guid id, InterviewChangeInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.InterviewsManage, true);
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
        var (starts, ends) = NormalizeTimes(input.StartsAtLocal, input.EndsAtLocal, zone);
        var ids = await interviews.ParticipantsAsync(actor.CompanyId, id, ct);
        if (ids.Length == 0) throw new KeyNotFoundException();
        var conflicts = await availability.ConflictsAsync(actor.CompanyId, ids, starts, ends, zone.Id, ct);
        if (conflicts.Length > 0) throw new InvalidOperationException(conflicts[0]);
        var row = await interviews.WriteAsync(async () =>
        {
            var item = await interviews.LoadAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, input.RowVersion);
            if (await interviews.HasConflictAsync(actor.CompanyId, ids, starts, ends, id, ct))
                throw new InvalidOperationException("An interviewer already has an overlapping interview.");
            item.Reschedule(starts, ends, zone.Id, input.Location, input.MeetingUrl, input.Instructions, actor.UserId);
            Record(actor, item, "Interview rescheduled", null);
            var application = await applications.LoadDetailAsync(actor.CompanyId, item.ApplicationId, ct);
            if (application is not null)
                NotifyApplicant(actor.CompanyId, application.Candidate, application.Application, item,
                    ApplicantCommunicationType.InterviewRescheduled);
            return item;
        }, ct);
        return await DescribeAsync(actor.CompanyId, row, ct);
    }

    public async Task CancelAsync(Guid id, InterviewCancelInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.InterviewsManage, true);
        var note = Text(input.Reason, 500, "Cancellation reason", true);
        await interviews.WriteAsync(async () =>
        {
            var item = await interviews.LoadAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, input.RowVersion);
            item.Cancel(actor.UserId);
            Record(actor, item, "Interview cancelled", note);
            var application = await applications.LoadDetailAsync(actor.CompanyId, item.ApplicationId, ct);
            if (application is not null)
                NotifyApplicant(actor.CompanyId, application.Candidate, application.Application, item,
                    ApplicantCommunicationType.InterviewCancelled);
            return true;
        }, ct);
    }

    public async Task ConfirmAsync(Guid id, InterviewConfirmationInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.InterviewsManage, true);
        await interviews.WriteAsync(async () =>
        {
            var item = await interviews.LoadAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, input.RowVersion);
            item.Confirm(input.Confirmation, actor.UserId);
            Record(actor, item, "Candidate confirmation updated", input.Confirmation.ToString());
            return true;
        }, ct);
    }

    public async Task AttendanceAsync(Guid id, InterviewAttendanceInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.InterviewsManage, true);
        await interviews.WriteAsync(async () =>
        {
            var item = await interviews.LoadAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, input.RowVersion);
            item.RecordAttendance(input.Attendance, actor.UserId);
            Record(actor, item, "Interview attendance recorded", input.Attendance.ToString());
            return true;
        }, ct);
    }

    public async Task<InterviewEvaluationDto> SaveEvaluationAsync(Guid id, InterviewEvaluationInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.InterviewsOwn, true);
        var employee = actor.EmployeeId ?? throw new UnauthorizedAccessException("An active company employment is required to evaluate.");
        var saved = await interviews.WriteAsync(async () =>
        {
            var interview = await interviews.LoadAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            if (interview.Status is InterviewStatus.Cancelled)
                throw new InvalidOperationException("Cancelled interviews cannot be evaluated.");
            if (!(await interviews.ParticipantsAsync(actor.CompanyId, id, ct)).Contains(employee))
                throw new KeyNotFoundException();
            var row = await interviews.EvaluationAsync(actor.CompanyId, id, employee, true, ct);
            if (row is null)
            {
                if (input.RowVersion is not null) throw new InvalidOperationException("Reload the evaluation before editing.");
                var scorecard = interview.Scorecard() ?? throw new InvalidOperationException("This interview has no configured scorecard.");
                row = new InterviewEvaluation(actor.CompanyId, id, employee, scorecard, Now);
                interviews.Add(row);
            }
            else CheckVersion(row.RowVersion, input.RowVersion);
            row.Save(input.Ratings ?? [], input.Summary, input.Recommendation, input.Submit, Now);
            if (input.Submit) Record(actor, interview, "Evaluation submitted", input.Recommendation?.ToString());
            return row;
        }, ct);
        var name = (await employees.EmployeesAsync(actor.CompanyId, [employee], ct)).SingleOrDefault()?.Name ?? "Unavailable evaluator";
        return new(saved.Id, employee, name, saved.Status.ToString(), saved.Recommendation, saved.Summary, saved.Ratings(),
            saved.SubmittedAtUtc, saved.RowVersion);
    }

    private async Task<InterviewSummary> DescribeAsync(Guid company, Interview item, CancellationToken ct)
    {
        var row = await interviews.DetailAsync(company, item.Id, ct) ?? throw new KeyNotFoundException();
        var roster = await RosterAsync(company, [row], ct);
        var types = (await settings.ListReferencesAsync(company, ReferenceKind.InterviewType, ct)).ToDictionary(x => x.Id, x => x.Name);
        return Describe(row, roster, types);
    }

    private async Task<Dictionary<Guid, string>> RosterAsync(Guid company, InterviewRow[] rows, CancellationToken ct)
    {
        var ids = rows.SelectMany(row => row.ParticipantIds
            .Concat(row.Candidate.EmployeeId is Guid candidateEmployee ? [candidateEmployee] : []))
            .Distinct().ToArray();
        return ids.Length == 0 ? [] : (await employees.EmployeesAsync(company, ids, ct)).ToDictionary(x => x.Id, x => x.Name);
    }

    private static InterviewSummary Describe(InterviewRow row, IReadOnlyDictionary<Guid, string> roster,
        IReadOnlyDictionary<Guid, string> typeNames)
    {
        var candidateName = row.Candidate.EmployeeId is Guid employee
            ? roster.GetValueOrDefault(employee, "Internal employee")
            : $"{row.Candidate.FirstName} {row.Candidate.LastName}";
        var interviewers = row.ParticipantIds.Select(id =>
            new InterviewOption(id, roster.GetValueOrDefault(id, "Unavailable interviewer"))).ToArray();
        return new(row.Interview.Id, row.Interview.ApplicationId, row.Application.Number, candidateName, row.Vacancy.Id,
            row.Vacancy.Title, row.Interview.Round, row.Interview.TypeId, typeNames.GetValueOrDefault(row.Interview.TypeId, "Interview"),
            row.Interview.StartsAtUtc, row.Interview.EndsAtUtc, row.Interview.TimeZoneId, row.Interview.Location,
            row.Interview.MeetingUrl, row.Interview.Instructions, row.Interview.Status.ToString(),
            row.Interview.CandidateConfirmation.ToString(), row.Interview.Attendance.ToString(), interviewers, row.Interview.RowVersion);
    }

    private async Task<CandidateEmploymentOption[]> EligibleInterviewersAsync(Guid company, Guid[] ids, CancellationToken ct)
    {
        var roster = await employees.EmployeesAsync(company, ids, ct);
        if (roster.Length != ids.Length || roster.Any(item => !item.Eligible))
            throw new ArgumentException("Choose active interviewers in this company.");
        return roster;
    }

    private (RecruitmentActor Actor, Guid? Assigned) RequireRead(bool mine)
    {
        var permission = mine ? RecruitmentPermissions.InterviewsOwn : RecruitmentPermissions.InterviewsRead;
        var actor = access.RequireCompany(permission, false);
        if (!mine && !access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CandidatesRead))
            throw new UnauthorizedAccessException();
        if (!mine && access.HasCompanyWidePermission(actor.CompanyId, permission)) return (actor, null);
        return (actor, actor.EmployeeId ?? throw new UnauthorizedAccessException());
    }

    private RecruitmentActor Require(string permission, bool write)
    {
        var actor = access.RequireCompany(permission, write);
        if (permission != RecruitmentPermissions.InterviewsOwn &&
            !access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CandidatesRead))
            throw new UnauthorizedAccessException();
        return actor;
    }

    private (DateTimeOffset StartsAt, DateTimeOffset EndsAt) NormalizeTimes(
        DateTime startsAtLocal, DateTime endsAtLocal, TimeZoneInfo zone)
    {
        if (startsAtLocal.Kind != DateTimeKind.Unspecified || endsAtLocal.Kind != DateTimeKind.Unspecified ||
            zone.IsInvalidTime(startsAtLocal) || zone.IsInvalidTime(endsAtLocal) ||
            zone.IsAmbiguousTime(startsAtLocal) || zone.IsAmbiguousTime(endsAtLocal))
            throw new ArgumentException("Enter valid local times in the company time zone. Ambiguous daylight-saving times are not accepted.");
        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(startsAtLocal, zone), TimeSpan.Zero);
        var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(endsAtLocal, zone), TimeSpan.Zero);
        var now = new DateTimeOffset(Now, TimeSpan.Zero);
        if (start < now || end <= start || end - start < TimeSpan.FromMinutes(15) || end - start > TimeSpan.FromHours(8) ||
            TimeZoneInfo.ConvertTime(start, zone).Date > TimeZoneInfo.ConvertTime(now.AddDays(90), zone).Date)
            throw new ArgumentException("Schedule interviews in the future, within 90 days, and for no more than eight hours.");
        return (start, end);
    }

    private static Guid[] InterviewerIds(Guid[]? ids)
    {
        if (ids is not { Length: > 0 and <= 10 } || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Choose 1 to 10 distinct interviewers.");
        return ids;
    }

    private static ScorecardTemplateDto Describe(InterviewScorecardTemplate template) =>
        new(template.Id, template.Name, template.TypeId, template.Competencies(), template.IsActive, template.RowVersion);

    private static DateTimeOffset? ToUtc(DateOnly? day, TimeZoneInfo zone) => day is { } date
        ? new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero) : null;

    private static string Text(string? value, int max, string label, bool required)
    {
        var text = value?.Trim() ?? "";
        if (text.Length > max || required && text.Length == 0) throw new ArgumentException($"Provide {label.ToLowerInvariant()} within {max} characters.");
        return text;
    }

    private static void CheckVersion(byte[] current, byte[]? version)
    {
        if (version is not { Length: 8 } || !current.SequenceEqual(version))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private void Record(RecruitmentActor actor, Interview item, string action, string? note) =>
        interviews.Add(new InterviewHistory(Guid.NewGuid(), actor.CompanyId, item.Id, action, note, actor.UserId, Now));

    private void NotifyApplicant(Guid company, Candidate candidate, JobApplication application, Interview interview,
        ApplicantCommunicationType type)
    {
        if (application.IsActive && candidate.EmployeeId is null && candidate.RecruitmentConsent &&
            candidate.EmailVerifiedAtUtc.HasValue)
            interviews.Add(new ApplicantCommunication(company, candidate.Id, application.Id, interview.Id, type,
                null, interview.StartsAtUtc.UtcDateTime, Now));
    }
}

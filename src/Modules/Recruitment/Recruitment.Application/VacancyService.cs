using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class VacancyService(IRecruitmentAccess access, IManpowerRepository manpower, IRecruitmentSettingsRepository settings,
    IVacancyRepository vacancies, IVacancyDirectory directory, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<VacancyOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.VacanciesRead, false);
        var organization = await directory.OptionsAsync(actor, ct);
        var demand = await vacancies.ApprovedDemandAsync(actor.CompanyId, ct);
        var pipelines = await settings.ListPipelinesAsync(actor.CompanyId, ct);
        return new(organization, demand, pipelines.Where(x => x.IsActive).Select(x => new ManpowerOption(x.Id, x.Name)).ToArray(),
            MayManageCompensation(actor));
    }

    public async Task<VacancySummary[]> ListAsync(int offset, bool forPosting, CancellationToken ct)
    {
        var actor = access.RequireCompany(forPosting ? RecruitmentPermissions.PostingsRead : RecruitmentPermissions.VacanciesRead, false);
        CheckOffset(offset);
        return (await vacancies.ListAsync(actor.CompanyId, offset, forPosting, ct)).Select(x => Describe(x.Vacancy, x.RequisitionNumber)).ToArray();
    }

    public async Task<VacancyResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.VacanciesRead, false);
        var vacancy = await FindVacancy(actor.CompanyId, id, false, ct);
        return await DetailsAsync(actor, vacancy, await FindRequest(actor.CompanyId, vacancy.ManpowerRequestId, ct), ct);
    }

    public async Task<VacancyResponse> SaveAsync(Guid? id, VacancyInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.VacanciesManage, true);
        if (input.Content is null) throw new ArgumentException("Vacancy details are required.");
        if (id is null && input.CreationKey == Guid.Empty) throw new ArgumentException("A creation key is required.");
        var options = await directory.OptionsAsync(actor, ct);
        var result = await vacancies.WriteAsync(async () =>
        {
            if (id is null && await vacancies.VacancyReplayAsync(actor.CompanyId, input.CreationKey, ct) is { } replay)
            {
                if (replay.ManpowerRequestId != input.ManpowerRequestId) throw new InvalidOperationException("The creation key already belongs to another requisition.");
                return (replay, await FindRequest(actor.CompanyId, replay.ManpowerRequestId, ct));
            }
            var existing = id is Guid key ? await FindVacancy(actor.CompanyId, key, true, ct) : null;
            if (existing is not null) CheckVersion(existing.RowVersion, input.RowVersion);
            if (existing is not null && existing.ManpowerRequestId != input.ManpowerRequestId)
                throw new ArgumentException("An existing vacancy must keep its approved manpower request.");
            var request = await FindRequest(actor.CompanyId, existing?.ManpowerRequestId ?? input.ManpowerRequestId, ct);
            var vacancy = existing ?? new Vacancy(request, input.CreationKey, Now);
            if (input.Content.ShowCompensation != vacancy.ShowCompensation && !MayManageCompensation(actor))
                throw new UnauthorizedAccessException();
            if (input.Content.ShowCompensation && request.Currency is null)
                throw new ArgumentException("The approved requisition has no compensation range to publish.");
            vacancy.Configure(input.Content);
            await ValidateAsync(vacancy, request, options, ct);
            var allocated = await vacancies.AllocatedAsync(actor.CompanyId, request.Id, vacancy.Id, ct);
            if (request.ApprovedHeadcount is not int cap || allocated + (long)vacancy.Headcount > cap)
                throw new InvalidOperationException("This requisition has fewer approved positions remaining. Refresh the available headcount.");
            if (existing is null) vacancies.Add(vacancy);
            Record(actor, vacancy, existing is null ? "Created" : "Updated");
            return (vacancy, request);
        }, ct);
        return await DetailsAsync(actor, result.Item1, result.Item2, ct);
    }

    public async Task<VacancyResponse> ChangeStatusAsync(Guid id, VacancyStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.VacanciesManage, true);
        var options = input.Status == VacancyStatus.Open ? await directory.OptionsAsync(actor, ct) : null;
        var today = options?.Today ?? await directory.BusinessDateAsync(actor.CompanyId, ct);
        var (vacancy, request) = await vacancies.WriteAsync(async () =>
        {
            var item = await FindVacancy(actor.CompanyId, id, true, ct);
            CheckVersion(item.RowVersion, input.RowVersion);
            var demand = await FindRequest(actor.CompanyId, item.ManpowerRequestId, ct);
            if (options is not null) await ValidateAsync(item, demand, options, ct);
            item.ChangeStatus(input.Status, today);
            Record(actor, item, "Status changed");
            return (item, demand);
        }, ct);
        return await DetailsAsync(actor, vacancy, request, ct);
    }

    public async Task<PostingSummary[]> PostingsAsync(int offset, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.PostingsRead, false);
        CheckOffset(offset);
        return (await vacancies.PostingsAsync(actor.CompanyId, offset, ct)).Select(x => Describe(x.Posting, x.Vacancy)).ToArray();
    }

    public async Task<PostingPreview> PreviewAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.PostingsRead, false);
        var posting = await FindPosting(actor.CompanyId, id, false, ct);
        var vacancy = await FindVacancy(actor.CompanyId, posting.VacancyId, false, ct);
        var request = await FindRequest(actor.CompanyId, vacancy.ManpowerRequestId, ct);
        var options = await directory.OptionsAsync(actor, ct);
        var visible = posting.Status == PostingStatus.Published && vacancy.AcceptingApplications(options.Today) &&
            await settings.LoadPipelineAsync(actor.CompanyId, vacancy.PipelineId, ct) is { IsActive: true };
        return new(Describe(posting, vacancy), DescribeContent(vacancy), options.Departments.FirstOrDefault(x => x.Id == request.DepartmentId)?.Name,
            options.EmploymentTypes.FirstOrDefault(x => x.Id == request.EmploymentTypeId)?.Name,
            options.WorkLocations.FirstOrDefault(x => x.Id == vacancy.WorkLocationId)?.Name,
            vacancy.ShowCompensation ? Compensation(actor, request) : null, visible,
            await vacancies.HistoryAsync(actor.CompanyId, vacancy.Id, posting.Id, ct));
    }

    public async Task<PostingSummary> CreatePostingAsync(PostingInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.PostingsManage, true);
        if (input.CreationKey == Guid.Empty) throw new ArgumentException("A creation key is required.");
        var (posting, vacancy) = await vacancies.WriteAsync(async () =>
        {
            var source = await FindVacancy(actor.CompanyId, input.VacancyId, false, ct);
            if (await vacancies.PostingReplayAsync(actor.CompanyId, input.CreationKey, ct) is { } replay)
            {
                if (replay.VacancyId != source.Id || replay.Audience != input.Audience || replay.Channel != RecruitmentSetting.NormalizeCode(input.Channel))
                    throw new InvalidOperationException("The creation key already belongs to another posting.");
                return (replay, source);
            }
            var item = new JobPosting(source, input.Audience, input.Channel ?? "", input.CreationKey, Now);
            vacancies.Add(item);
            Record(actor, source, "Posting created", item);
            return (item, source);
        }, ct);
        return Describe(posting, vacancy);
    }

    public async Task<PostingSummary> ChangePostingAsync(Guid id, PostingStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.PostingsManage, true);
        var today = await directory.BusinessDateAsync(actor.CompanyId, ct);
        var (posting, vacancy) = await vacancies.WriteAsync(async () =>
        {
            var item = await FindPosting(actor.CompanyId, id, true, ct);
            CheckVersion(item.RowVersion, input.RowVersion);
            var source = await FindVacancy(actor.CompanyId, item.VacancyId, false, ct);
            if (input.Status == PostingStatus.Published && await settings.LoadPipelineAsync(actor.CompanyId, source.PipelineId, ct) is not { IsActive: true })
                throw new InvalidOperationException("Activate the recruitment pipeline before publishing this vacancy.");
            item.ChangeStatus(source, input.Status, today, Now);
            Record(actor, source, "Posting status changed", item);
            return (item, source);
        }, ct);
        return Describe(posting, vacancy);
    }

    private async Task ValidateAsync(Vacancy item, ManpowerRequest demand, VacancyDirectoryOptions options, CancellationToken ct)
    {
        if (!options.Positions.Any(x => x.DepartmentId == demand.DepartmentId && x.PositionId == demand.PositionId) ||
            !options.EmploymentTypes.Any(x => x.Id == demand.EmploymentTypeId))
            throw new InvalidOperationException("The approved department, position or employment type is no longer available.");
        if (item.WorkLocationId is Guid location && !options.WorkLocations.Any(x => x.Id == location))
            throw new ArgumentException("Select a work location in the selected company.");
        if (new[] { item.RecruiterId, item.HiringManagerId }.Any(id => id.HasValue && !options.Employees.Any(x => x.Id == id)))
            throw new ArgumentException("Choose active company employments for recruiter and hiring manager.");
        if (await settings.LoadPipelineAsync(item.CompanyId, item.PipelineId, ct) is not { IsActive: true })
            throw new ArgumentException("Select an active recruitment pipeline in the selected company.");
    }

    private async Task<VacancyResponse> DetailsAsync(RecruitmentActor actor, Vacancy item, ManpowerRequest request, CancellationToken ct) =>
        new(Describe(item, request.Number), request.DepartmentId, request.PositionId, request.EmploymentTypeId, DescribeContent(item),
            Compensation(actor, request), await vacancies.HistoryAsync(actor.CompanyId, item.Id, null, ct), item.RowVersion);

    private async Task<Vacancy> FindVacancy(Guid company, Guid id, bool track, CancellationToken ct) =>
        await vacancies.VacancyAsync(company, id, track, ct) ?? throw new KeyNotFoundException();

    private async Task<ManpowerRequest> FindRequest(Guid company, Guid id, CancellationToken ct) =>
        await manpower.FindAsync(company, id, false, ct) is { Status: ManpowerStatus.Approved } request ? request : throw new KeyNotFoundException();

    private async Task<JobPosting> FindPosting(Guid company, Guid id, bool track, CancellationToken ct) =>
        await vacancies.PostingAsync(company, id, track, ct) ?? throw new KeyNotFoundException();

    private CompensationRange? Compensation(RecruitmentActor actor, ManpowerRequest source) => source.Currency is not null &&
        (MayManageCompensation(actor) || access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationRead))
        ? new(source.CompensationMin, source.CompensationMax, source.Currency) : null;

    private bool MayManageCompensation(RecruitmentActor actor) => access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage);

    private static void CheckOffset(int offset) { if (offset < 0) throw new ArgumentException("Offset cannot be negative."); }

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is not { Length: 8 } || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private void Record(RecruitmentActor actor, Vacancy vacancy, string action, JobPosting? posting = null) => vacancies.Add(new VacancyHistory(
        Guid.NewGuid(), actor.CompanyId, vacancy.Id, posting?.Id, action, posting?.Status.ToString() ?? vacancy.Status.ToString(), Now, actor.UserId));

    private static VacancySummary Describe(Vacancy x, string number) => new(x.Id, x.Number, x.ManpowerRequestId, number, x.Title, x.Status.ToString(),
        x.Headcount, x.ReservedHeadcount, x.HiredHeadcount, x.Remaining, x.RecruiterId, x.ClosesOn);

    private static VacancyContent DescribeContent(Vacancy x) => new(x.Title, x.Description, x.Responsibilities, x.Qualifications, x.Skills,
        x.Experience, x.Education, x.Arrangement, x.WorkLocationId, x.RecruiterId, x.HiringManagerId, x.OpensOn, x.ClosesOn,
        x.PipelineId, x.Headcount, x.ShowCompensation);

    private static PostingSummary Describe(JobPosting item, Vacancy vacancy) => new(item.Id, item.Number, item.VacancyId, vacancy.Number,
        vacancy.Title, item.Audience.ToString(), item.Channel, item.Status.ToString(), vacancy.Status.ToString(), vacancy.OpensOn, vacancy.ClosesOn, item.RowVersion);
}

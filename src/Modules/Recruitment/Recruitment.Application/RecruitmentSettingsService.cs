using Recruitment.Domain;

namespace Recruitment.Application;

public static class RecruitmentPermissions
{
    public const string SettingsRead = "recruitment.settings.read";
    public const string SettingsManage = "recruitment.settings.manage";
    public const string ManpowerOwn = "recruitment.manpower.own";
    public const string ManpowerRead = "recruitment.manpower.read";
    public const string ManpowerManage = "recruitment.manpower.manage";
    public const string CompensationRead = "recruitment.compensation.read";
    public const string CompensationManage = "recruitment.compensation.manage";
    public const string VacanciesRead = "recruitment.vacancies.read";
    public const string VacanciesManage = "recruitment.vacancies.manage";
    public const string PostingsRead = "recruitment.postings.read";
    public const string PostingsManage = "recruitment.postings.manage";
    public const string CandidatesRead = "recruitment.candidates.read";
    public const string CandidatesManage = "recruitment.candidates.manage";
    public const string CandidatesMerge = "recruitment.candidates.merge";
    public const string CandidatePrivacy = "recruitment.candidates.privacy";
    public const string CandidateNotesRead = "recruitment.candidate-notes.read";
    public const string CandidateNotesManage = "recruitment.candidate-notes.manage";
    public const string PipelineRead = "recruitment.pipeline.read";
    public const string PipelineManage = "recruitment.pipeline.manage";
    public const string InterviewsRead = "recruitment.interviews.read";
    public const string InterviewsManage = "recruitment.interviews.manage";
    public const string InterviewsOwn = "recruitment.interviews.own";
    public const string InterviewEvaluationsRead = "recruitment.interviews.evaluations.read";
    public const string AssessmentsRead = "recruitment.assessments.read";
    public const string AssessmentsManage = "recruitment.assessments.manage";
    public const string AssessmentsSensitive = "recruitment.assessments.sensitive";
    public const string VerificationsRead = "recruitment.verifications.read";
    public const string VerificationsManage = "recruitment.verifications.manage";
    public const string VerificationsSensitive = "recruitment.verifications.sensitive";
    public const string SelectionsRead = "recruitment.selections.read";
    public const string SelectionsManage = "recruitment.selections.manage";
    public const string OffersRead = "recruitment.offers.read";
    public const string OffersManage = "recruitment.offers.manage";
}

public record RecruitmentActor(Guid CompanyId, Guid UserId, Guid? EmployeeId);

public interface IRecruitmentAccess
{
    RecruitmentActor RequireCompany(string permission, bool write);
    bool HasCompanyPermission(Guid companyId, string permission) => false;
    bool HasCompanyWidePermission(Guid companyId, string permission) => HasCompanyPermission(companyId, permission);
}

public record ReferenceInput(string? Code, string? Name, string? Description, bool IsActive, int SortOrder, byte[]? RowVersion);
public record PipelineInput(string? Code, string? Name, string? Description, bool IsActive, Guid[]? StageIds,
    byte[]? RowVersion, bool RequiresFinalSelectionApproval = false, bool RequiresOfferApproval = false);
public record ReferenceResponse(Guid Id, string Code, string Name, string? Description, bool IsActive, int SortOrder, byte[] RowVersion);
public record PipelineResponse(Guid Id, string Code, string Name, string? Description, bool IsActive, int Revision,
    Guid[] StageIds, byte[] RowVersion, bool RequiresFinalSelectionApproval, bool RequiresOfferApproval);

public interface IRecruitmentSettingsRepository
{
    Task<RecruitmentReference[]> ListReferencesAsync(Guid companyId, ReferenceKind kind, CancellationToken ct);
    Task<RecruitmentPipeline[]> ListPipelinesAsync(Guid companyId, CancellationToken ct);
    Task<RecruitmentReference?> LoadReferenceAsync(Guid companyId, ReferenceKind kind, Guid id, CancellationToken ct);
    Task<RecruitmentPipeline?> LoadPipelineAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<RecruitmentReference[]> LoadStagesAsync(Guid companyId, Guid[] ids, CancellationToken ct);
    Task<bool> IsInActivePipelineAsync(Guid companyId, Guid stageId, CancellationToken ct);
    void Add(RecruitmentReference reference);
    void Add(RecruitmentPipeline pipeline);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}

public sealed class RecruitmentSettingsService(IRecruitmentAccess access, IRecruitmentSettingsRepository repository)
{
    public async Task<ReferenceResponse[]> ListReferencesAsync(ReferenceKind kind, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.SettingsRead, false);
        ValidateKind(kind);
        return (await repository.ListReferencesAsync(actor.CompanyId, kind, ct)).Select(Describe).ToArray();
    }

    public async Task<PipelineResponse[]> ListPipelinesAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.SettingsRead, false);
        return (await repository.ListPipelinesAsync(actor.CompanyId, ct)).Select(Describe).ToArray();
    }

    public async Task<ReferenceResponse> SaveReferenceAsync(ReferenceKind kind, Guid? id, ReferenceInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.SettingsManage, true);
        ValidateKind(kind);
        var saved = await repository.WriteAsync(async () =>
        {
            var item = id is Guid key
                ? await repository.LoadReferenceAsync(actor.CompanyId, kind, key, ct) ?? throw new KeyNotFoundException()
                : new RecruitmentReference(actor.CompanyId, input.Code ?? "", kind);
            if (id.HasValue) CheckEdit(item, input.Code, input.RowVersion);
            if (kind is ReferenceKind.Stage && item.IsActive && !input.IsActive &&
                await repository.IsInActivePipelineAsync(actor.CompanyId, item.Id, ct))
                throw new InvalidOperationException("Remove the stage from active pipelines before deactivating it.");
            item.Configure(input.Name, input.Description, input.IsActive, input.SortOrder);
            if (!id.HasValue) repository.Add(item);
            return item;
        }, ct);
        return Describe(saved);
    }

    public async Task<PipelineResponse> SavePipelineAsync(Guid? id, PipelineInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.SettingsManage, true);
        if (input.StageIds is not { Length: >= 1 and <= 40 } ids || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Choose 1 to 40 different stages.");
        var saved = await repository.WriteAsync(async () =>
        {
            var item = id is Guid key
                ? await repository.LoadPipelineAsync(actor.CompanyId, key, ct) ?? throw new KeyNotFoundException()
                : new RecruitmentPipeline(actor.CompanyId, input.Code ?? "");
            if (id.HasValue) CheckEdit(item, input.Code, input.RowVersion);
            var found = (await repository.LoadStagesAsync(actor.CompanyId, ids, ct)).ToDictionary(stage => stage.Id);
            if (found.Count != ids.Length) throw new ArgumentException("One or more stages are unavailable for this company.");
            item.Configure(input.Name, input.Description, input.IsActive, ids.Select(stageId => found[stageId]).ToArray(),
                input.RequiresFinalSelectionApproval, input.RequiresOfferApproval);
            if (!id.HasValue) repository.Add(item);
            return item;
        }, ct);
        return Describe(saved);
    }

    private static void ValidateKind(ReferenceKind kind)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentException("Unknown recruitment reference type.");
    }

    private static void CheckEdit(RecruitmentSetting item, string? code, byte[]? version)
    {
        if (version is not { Length: 8 } || !version.SequenceEqual(item.RowVersion))
            throw new InvalidOperationException("Record changed. Reload and try again.");
        if (code is not null && item.Code != RecruitmentSetting.NormalizeCode(code))
            throw new ArgumentException("Codes cannot be changed after creation.");
    }

    private static ReferenceResponse Describe(RecruitmentReference item) =>
        new(item.Id, item.Code, item.Name, item.Description, item.IsActive, item.SortOrder, item.RowVersion);

    private static PipelineResponse Describe(RecruitmentPipeline item) =>
        new(item.Id, item.Code, item.Name, item.Description, item.IsActive, item.Revision,
            item.Stages.OrderBy(stage => stage.Position).Select(stage => stage.StageId).ToArray(), item.RowVersion,
            item.RequiresFinalSelectionApproval, item.RequiresOfferApproval);
}

using Recruitment.Domain;

namespace Recruitment.Application;

public record VacancyInput(Guid ManpowerRequestId, Guid CreationKey, VacancyContent Content, byte[]? RowVersion);
public record VacancyStatusInput(VacancyStatus Status, byte[]? RowVersion);
public record PostingInput(Guid VacancyId, PostingAudience Audience, string? Channel, Guid CreationKey);
public record PostingStatusInput(PostingStatus Status, byte[]? RowVersion);
public record DemandOption(Guid Id, string Number, Guid DepartmentId, Guid PositionId, Guid EmploymentTypeId,
    int Approved, int Available, DateOnly TargetHiringDate);
public record VacancyDirectoryOptions(ManpowerOption[] Departments, ManpowerPositionChoice[] Positions,
    ManpowerOption[] EmploymentTypes, ManpowerOption[] Employees, ManpowerOption[] WorkLocations, DateOnly Today);
public record VacancyOptions(VacancyDirectoryOptions Organization, DemandOption[] Requisitions, ManpowerOption[] Pipelines, bool CanPublishCompensation);
public record VacancySummary(Guid Id, string Number, Guid ManpowerRequestId, string RequisitionNumber, string Title, string Status,
    int Headcount, int Reserved, int Hired, int Remaining, Guid? RecruiterId, DateOnly ClosesOn);
public record VacancyResponse(VacancySummary Summary, Guid DepartmentId, Guid PositionId, Guid EmploymentTypeId, VacancyContent Content,
    CompensationRange? Compensation, VacancyHistory[] History, byte[] RowVersion);
public record PostingSummary(Guid Id, string Number, Guid VacancyId, string VacancyNumber, string Title, string Audience,
    string Channel, string Status, string VacancyStatus, DateOnly OpensOn, DateOnly ClosesOn, byte[] RowVersion);
public record PostingPreview(PostingSummary Posting, VacancyContent Content, string? Department, string? EmploymentType, string? WorkLocation,
    CompensationRange? Compensation, bool CurrentlyVisible, VacancyHistory[] History);

public interface IVacancyDirectory
{
    Task<VacancyDirectoryOptions> OptionsAsync(RecruitmentActor actor, CancellationToken ct);
    Task<DateOnly> BusinessDateAsync(Guid companyId, CancellationToken ct);
}

public interface IVacancyRepository
{
    Task<(Vacancy Vacancy, string RequisitionNumber)[]> ListAsync(Guid companyId, int offset, bool forPosting, CancellationToken ct);
    Task<(JobPosting Posting, Vacancy Vacancy)[]> PostingsAsync(Guid companyId, int offset, CancellationToken ct);
    Task<DemandOption[]> ApprovedDemandAsync(Guid companyId, CancellationToken ct);
    Task<int> AllocatedAsync(Guid companyId, Guid requestId, Guid exceptId, CancellationToken ct);
    Task<Vacancy?> VacancyAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<Vacancy?> VacancyReplayAsync(Guid companyId, Guid key, CancellationToken ct);
    Task<JobPosting?> PostingAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<JobPosting?> PostingReplayAsync(Guid companyId, Guid key, CancellationToken ct);
    Task<VacancyHistory[]> HistoryAsync(Guid companyId, Guid vacancyId, Guid? postingId, CancellationToken ct);
    void Add(Vacancy vacancy);
    void Add(JobPosting posting);
    void Add(VacancyHistory history);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}

using Recruitment.Domain;

namespace Recruitment.Application;

public record CandidateInput(Guid CreationKey, Guid? EmployeeId, CandidateProfile Profile, byte[]? RowVersion);
public record CandidateTalentInput(Guid? CategoryId, CandidateAvailability Availability, string[]? Tags, byte[]? RowVersion);
public record CandidateConsentInput(string? NoticeVersion, bool RecruitmentConsent, bool TalentPoolConsent, string? Reason, byte[]? RowVersion);
public record CandidateRetentionInput(DateOnly? RetainUntil, bool LegalHold, string? Reason, byte[]? RowVersion);
public record CandidateArchiveInput(bool Archived, string? Reason, byte[]? RowVersion);
public record CandidateMergeInput(Guid TargetId, string? Reason, byte[]? SourceVersion, byte[]? TargetVersion);
public record CandidateNoteInput(string? Text, bool Confidential);
public record CandidateApplicationInput(Guid VacancyId, Guid SubmissionKey);
public record CandidateListQuery(string? Search, Guid? SourceId, Guid? CategoryId, CandidateAvailability? Availability, bool TalentPool, bool Archived, int Offset);
public record CandidateEmploymentOption(Guid Id, string Name, string EmployeeNumber, bool Eligible);
public record CandidateOptions(ManpowerOption[] Sources, ManpowerOption[] TalentCategories, CandidateEmploymentOption[] Employees);
public record CandidateSummary(Guid Id, string Number, string Name, bool Internal, Guid? SourceId,
    Guid? TalentCategoryId, string Availability, string Disposition, Guid? MergedIntoId, string[] Tags, byte[] RowVersion);
public record CandidateFileItem(Guid Id, Guid OriginalCandidateId, string Name, string Purpose, string ContentType, long Size, DateTime UploadedAtUtc);
public record CandidateApplicationItem(Guid Id, string Number, Guid VacancyId, string VacancyTitle, string Stage, bool Active, DateTime SubmittedAtUtc);
public record CandidateResponse(CandidateSummary Summary, CandidateProfile Profile, Guid? EmployeeId, bool RecruitmentConsent, bool TalentPoolConsent,
    DateOnly? RetainUntil, bool LegalHold, CandidateFileItem[] Files, CandidateNote[] Notes, CandidateEvent[] History, CandidateApplicationItem[] Applications);
public record CandidateDuplicate(CandidateSummary Candidate, bool EmailMatch, bool PhoneMatch, bool EmploymentMatch);
public record CandidateStoredFile(string Key, string Name, string ContentType, long Size, string Checksum);

public interface ICandidateEmploymentDirectory
{
    Task<CandidateEmploymentOption[]> EmployeesAsync(Guid company, Guid[]? ids, CancellationToken ct);
}

public interface ICandidateFileStorage
{
    Task<CandidateStoredFile> SaveAsync(Guid company, Guid candidate, ManpowerUpload upload, CancellationToken ct);
    Task<Stream?> OpenAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public interface ICandidateRepository
{
    Task<Candidate[]> ListAsync(Guid company, CandidateListQuery query, Guid[] employeeMatches, CancellationToken ct);
    Task<Candidate?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<Candidate?> ReplayAsync(Guid company, Guid key, CancellationToken ct);
    Task<Candidate[]> DuplicatesAsync(Guid company, Candidate candidate, CancellationToken ct);
    Task<Candidate[]> AliasesAsync(Guid company, Guid canonical, CancellationToken ct);
    Task<Guid[]> RetentionCompaniesAsync(CancellationToken ct);
    Task<Candidate[]> DueRetentionCandidatesAsync(Guid company, DateOnly businessDate, int take, CancellationToken ct);
    Task<bool> HasActiveApplicationsAsync(Guid company, Guid[] candidateIds, CancellationToken ct);
    Task RemoveCandidateProfileDetailsAsync(Guid company, Guid[] candidateIds, DateTime now, CancellationToken ct);
    Task<CandidateFileDeletion[]> PendingFileDeletionsAsync(DateTime now, int take, CancellationToken ct);
    Task CompleteFileDeletionAsync(Guid id, CancellationToken ct);
    Task RetryFileDeletionAsync(Guid id, DateTime now, CancellationToken ct);
    Task<CandidateFile[]> FilesAsync(Guid company, Guid candidate, CancellationToken ct);
    Task<CandidateFile?> FileAsync(Guid company, Guid id, CancellationToken ct);
    Task<CandidateNote[]> NotesAsync(Guid company, Guid candidate, bool confidential, CancellationToken ct);
    Task<CandidateEvent[]> HistoryAsync(Guid company, Guid candidate, CancellationToken ct);
    Task<(JobApplication Application, string VacancyTitle)[]> ApplicationsAsync(Guid company, Guid candidate, CancellationToken ct);
    Task<JobApplication[]> TrackedApplicationsAsync(Guid company, Guid candidate, CancellationToken ct);
    Task<JobApplication?> ApplicationReplayAsync(Guid company, Guid key, CancellationToken ct);
    Task<bool> HasApplicationAsync(Guid company, Guid candidate, Guid vacancy, CancellationToken ct);
    Task<bool> HasActiveApplicationAsync(Guid company, Guid candidate, Guid vacancy, CancellationToken ct);
    void Add(Candidate candidate);
    void Add(CandidateFile file);
    void Add(CandidateNote note);
    void Add(CandidateEvent entry);
    void Add(ApplicantCommunication communication);
    void Add(CandidateFileDeletion deletion);
    void Add(JobApplication application);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}

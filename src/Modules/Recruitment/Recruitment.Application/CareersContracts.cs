using Recruitment.Domain;

namespace Recruitment.Application;

public record CareerEmployer(Guid Id, string Code, string Name, string TimeZone);
public record CareerPolicy(string Version, string Notice, bool ExternalEnabled);
public record CareerLabels(string? Department, string? EmploymentType, string? Location);
public record CareerListingRow(JobPosting Posting, Vacancy Vacancy, ManpowerRequest Requisition);
public record CareerJob(Guid PostingId, string Company, string Title, string Summary, string WorkArrangement, DateOnly ClosesOn);
public record CareerOpening(CareerJob Job, CareerLabels Labels, string Responsibilities, string Qualifications, string? Skills,
    string? Experience, string? Education, CompensationRange? Compensation, DateOnly OpensOn, string PrivacyVersion, string PrivacyNotice, bool ApplicationsEnabled);
public record CareerJobList(string Company, CareerJob[] Jobs);
public record CareerEmailInput(string? Email);
public record CareerVerificationInput(string? Code);
public record CareerVerifiedContact(string Email);
public record CareerApplicationInput(string? VerificationCode, string? EarlierAccessCode, Guid SubmissionKey,
    string? FirstName, string? LastName, string? Phone, string? PrivacyVersion, bool Consent);
public record CareerApplicationConfirmation(string Reference, string AccessCode, DateTime AccessExpiresAtUtc);
public record CareerTrackingInput(string? AccessCode);
public record CareerStatus(string Reference, string Status, DateTime ReceivedAtUtc);
public record InternalApplicationInput(Guid SubmissionKey, string? PrivacyVersion, bool Consent, Guid[]? EmployeeDocumentIds);
public record InternalDocumentOption(Guid Id, Guid VersionId, string Name);
public record InternalOpportunityOptions(string EmployeeName, InternalDocumentOption[] Documents);
public record EmployeeApplicationDocumentLink(Guid EmployeeId, Guid DocumentId, Guid VersionId);
public record EmployeeApplicationDocumentItem(Guid DocumentId, Guid VersionId, string DocumentTypeName, string Name,
    string ContentType, long FileSize, string VerificationStatus, DateOnly? ExpirationDate);
public record EmployeeApplicationDocumentContent(Stream Content, string ContentType, string FileName, long FileSize);

public interface ICareersDirectory
{
    Task<CareerEmployer?> EmployerAsync(string companyCode, CancellationToken ct);
    Task<CareerEmployer?> EmployeeEmployerAsync(Guid companyId, CancellationToken ct);
    Task<CareerLabels> LabelsAsync(Guid companyId, Guid departmentId, Guid employmentTypeId, Guid? locationId, CancellationToken ct);
    Task<InternalOpportunityOptions> EmployeeOptionsAsync(RecruitmentActor actor, CancellationToken ct);
}

public interface ICareersPolicy
{
    CareerPolicy? ForCompany(string companyCode);
}

public interface ICareerEmail
{
    bool Enabled { get; }
    Task SendVerificationAsync(string email, string company, Guid postingId, string code, CancellationToken ct);
    Task<bool> SendApplicantUpdateAsync(string email, string subject, string message, CancellationToken ct);
    Task<bool> SendOfferAsync(string email, string company, string offerNumber, DateOnly validThrough,
        string accessCode, CancellationToken ct);
}

public interface ICareersRepository
{
    Task<CareerListingRow[]> PublishedAsync(Guid company, PostingAudience audience, DateOnly today, string? search, WorkArrangement? arrangement, int offset, CancellationToken ct);
    Task<CareerListingRow?> PublishedAsync(Guid company, Guid posting, PostingAudience audience, DateOnly today, CancellationToken ct);
    Task<CareerVerification?> VerificationAsync(Guid company, Guid posting, string hash, bool track, CancellationToken ct);
    Task<bool> RecentVerificationAsync(Guid company, string normalizedEmail, DateTime after, CancellationToken ct);
    Task<CareerAccessGrant?> AccessAsync(Guid company, string hash, bool track, CancellationToken ct);
    Task<CareerAccessGrant?> ReceiptAsync(Guid company, Guid key, CancellationToken ct);
    Task<JobApplication?> ApplicationAsync(Guid company, Guid id, CancellationToken ct);
    Task<EmployeeApplicationDocumentLink[]> EmployeeDocumentsAsync(Guid company, Guid applicationId, CancellationToken ct);
    Task<Candidate?> InternalCandidateAsync(Guid company, Guid employee, CancellationToken ct);
    Task<bool> ActiveEmailApplicationAsync(Guid company, Guid vacancy, string normalizedEmail, CancellationToken ct);
    Task<bool> HasEmailApplicationAsync(Guid company, Guid vacancy, string normalizedEmail, CancellationToken ct);
    Task<(JobApplication Application, string VacancyTitle)[]> EmployeeApplicationsAsync(Guid company, Guid employee, CancellationToken ct);
    void Add(CareerVerification verification);
    void Add(CareerAccessGrant access);
    void Add(EmployeeApplicationDocument document);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}

public interface IEmployeeApplicationDocumentSource
{
    Task<EmployeeApplicationDocumentItem> GetAsync(Guid employeeId, Guid documentId, Guid versionId, CancellationToken ct);
    Task<EmployeeApplicationDocumentContent> ContentAsync(Guid employeeId, Guid documentId, Guid versionId, CancellationToken ct);
}

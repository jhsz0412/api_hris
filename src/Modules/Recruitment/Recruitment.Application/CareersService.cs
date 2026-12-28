using System.Security.Cryptography;
using System.Text;
using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class CareersService(ICareersDirectory directory, ICareersPolicy policies, ICareersRepository careers,
    ICandidateRepository candidates, ICandidateFileStorage files, ApplicationRegistration registration,
    ICareerEmail email, IRecruitmentAccess access, TimeProvider clock)
{
    public const string InternalPermission = "recruitment.opportunities.own";
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<CareerJobList> PublicJobsAsync(string company, string? search, WorkArrangement? arrangement, int offset, CancellationToken ct)
    {
        var (employer, _) = await PublicEmployerAsync(company, ct);
        return await ListAsync(employer, PostingAudience.External, search, arrangement, offset, ct);
    }

    public async Task<CareerOpening> PublicJobAsync(string company, Guid posting, CancellationToken ct)
    {
        var (employer, policy) = await PublicEmployerAsync(company, ct);
        return await OverviewAsync(employer, policy, posting, PostingAudience.External, email.Enabled, ct);
    }

    public async Task StartVerificationAsync(string company, Guid postingId, string? address, CancellationToken ct)
    {
        var (employer, _) = await PublicEmployerAsync(company, ct);
        if (!email.Enabled) throw new InvalidOperationException("Online applications are unavailable for this company.");
        var normalized = Candidate.NormalizeEmail(address) ?? throw new ArgumentException("An email address is required.");
        var secret = MakeToken();
        var now = Now;
        var started = await careers.WriteAsync(async () =>
        {
            await FindPosting(employer, postingId, PostingAudience.External, ct);
            if (await careers.RecentVerificationAsync(employer.Id, normalized, now.AddMinutes(-2), ct)) return false;
            careers.Add(new CareerVerification(employer.Id, postingId, address!.Trim(), normalized, Hash(secret), now, now.AddMinutes(30)));
            return true;
        }, ct);
        if (started) await email.SendVerificationAsync(address!.Trim(), employer.Code, postingId, secret, ct);
    }

    public async Task<CareerVerifiedContact> CheckVerificationAsync(string company, Guid posting, CareerVerificationInput input, CancellationToken ct)
    {
        var (employer, _) = await PublicEmployerAsync(company, ct);
        await FindPosting(employer, posting, PostingAudience.External, ct);
        var verification = await VerificationAsync(employer.Id, posting, input.Code, false, ct);
        if (verification.SubmissionKey.HasValue) throw new UnauthorizedAccessException();
        return new(verification.Email);
    }

    public async Task<CareerApplicationConfirmation> PublicApplyAsync(string company, Guid posting, CareerApplicationInput input, CancellationToken ct)
    {
        var (employer, policy) = await PublicEmployerAsync(company, ct);
        if (input.SubmissionKey == Guid.Empty) throw new ArgumentException("A submission key is required.");
        var secret = MakeToken();
        return await careers.WriteAsync(async () =>
        {
            var verification = await VerificationAsync(employer.Id, posting, input.VerificationCode, true, ct);
            var ownsPriorReceipt = verification.SubmissionKey == input.SubmissionKey;
            verification.Consume(input.SubmissionKey, Now);
            if (await careers.ReceiptAsync(employer.Id, input.SubmissionKey, ct) is { } prior)
            {
                if (!ownsPriorReceipt || prior.PostingId != posting) throw new UnauthorizedAccessException();
                prior.Rotate(Hash(secret), Now);
                return Confirm(prior, secret);
            }
            RequireConsent(policy, input.PrivacyVersion, input.Consent);
            var published = await FindPosting(employer, posting, PostingAudience.External, ct);
            var now = Now;
            var earlier = await EarlierCandidateAsync(employer.Id, verification.NormalizedEmail, input.EarlierAccessCode, ct);
            var profile = earlier ?? new Candidate(employer.Id, Guid.NewGuid(), null, now);
            if (earlier is null) profile.Configure(new CandidateProfile(input.FirstName, input.LastName, verification.Email, input.Phone, null, null, null));
            profile.ConfirmEmail(verification.Email, now);
            JobApplication? application = null;
            // A verified inbox is a duplicate signal. It does not authorize access to an earlier application.
            var activeApplication = await careers.ActiveEmailApplicationAsync(employer.Id, published.Vacancy.Id, verification.NormalizedEmail, ct);
            var reapplicationBlocked = !await registration.AllowsReapplicationAsync(employer.Id, published.Vacancy.Id, ct) &&
                await careers.HasEmailApplicationAsync(employer.Id, published.Vacancy.Id, verification.NormalizedEmail, ct);
            if (!activeApplication && !reapplicationBlocked)
            {
                if (earlier is null) candidates.Add(profile);
                profile.SetConsent(true, profile.TalentPoolConsent);
                RecordConsent(profile, Guid.Empty, policy.Version, "Verified external applicant", now);
                application = await registration.CreateAsync(profile, published.Vacancy, published.Posting, input.SubmissionKey, Guid.Empty, Today(employer), now, ct);
                candidates.Add(application);
                candidates.Add(new ApplicantCommunication(employer.Id, profile.Id, application.Id, null,
                    ApplicantCommunicationType.ApplicationReceived, null, null, now));
            }
            var reference = $"REC-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}";
            var grant = new CareerAccessGrant(employer.Id, posting, input.SubmissionKey, application?.Id,
                reference, verification.Email, Hash(secret), now, now.AddDays(30));
            careers.Add(grant);
            return Confirm(grant, secret);
        }, ct);
    }

    public async Task<CareerStatus> TrackAsync(string company, CareerTrackingInput input, CancellationToken ct)
    {
        var (employer, _) = await PublicEmployerAsync(company, ct);
        var grant = await AccessAsync(employer.Id, input.AccessCode, false, ct);
        // The receipt exposes only applicant-safe state. It never reveals stages, reviewers or private outcomes.
        var application = grant.ApplicationId is Guid id ? await careers.ApplicationAsync(employer.Id, id, ct) : null;
        return new(grant.Reference, application is { IsActive: false } ? "Closed" : "Received", DateTime.SpecifyKind(grant.IssuedAtUtc, DateTimeKind.Utc));
    }

    public async Task RevokeAsync(string company, CareerTrackingInput input, CancellationToken ct)
    {
        var (employer, _) = await PublicEmployerAsync(company, ct);
        await careers.WriteAsync(async () =>
        {
            var grant = await AccessAsync(employer.Id, input.AccessCode, true, ct);
            grant.Revoke(Now);
            return true;
        }, ct);
    }

    public async Task UploadResumeAsync(string company, string? code, ManpowerUpload upload, CancellationToken ct)
    {
        var (employer, _) = await PublicEmployerAsync(company, ct);
        var granted = await AccessAsync(employer.Id, code, false, ct);
        var owner = granted.ApplicationId.HasValue ? await ApplicationCandidateAsync(employer.Id, granted, true, ct) : null;
        var saved = await files.SaveAsync(employer.Id, owner?.Id ?? granted.Id, upload, ct);
        var storageUsed = false;
        var fileId = Guid.NewGuid();
        try
        {
            storageUsed = await careers.WriteAsync(async () =>
            {
                var grant = await AccessAsync(employer.Id, code, true, ct);
                if (owner is null) return false;
                var candidate = await ApplicationCandidateAsync(employer.Id, grant, true, ct);
                if (candidate.Id != owner.Id) throw new UnauthorizedAccessException();
                var existing = await candidates.FilesAsync(employer.Id, owner.Id, ct);
                if (existing.Any(x => x.Checksum == saved.Checksum)) return false;
                if (existing.Length >= 30) throw new InvalidOperationException("This profile cannot accept more files.");
                candidates.Add(new CandidateFile(fileId, employer.Id, owner.Id, Guid.Empty, "Resume", saved.Name,
                    saved.ContentType, saved.Size, saved.Key, saved.Checksum, Now));
                candidates.Add(new CandidateEvent(Guid.NewGuid(), employer.Id, owner.Id, Guid.Empty, "Careers resume uploaded",
                    null, null, null, null, null, Now));
                return true;
            }, ct);
        }
        finally
        {
            if (!storageUsed)
            {
                try
                {
                    if (await candidates.FileAsync(employer.Id, fileId, CancellationToken.None) is null)
                        await files.DeleteAsync(saved.Key, CancellationToken.None);
                }
                catch { }
            }
        }
    }

    public async Task UploadPreEmploymentDocumentAsync(string company, string? code, ManpowerUpload upload,
        CancellationToken ct)
    {
        var (employer, _) = await PublicEmployerAsync(company, ct);
        var granted = await AccessAsync(employer.Id, code, false, ct);
        var owner = granted.ApplicationId.HasValue
            ? await ApplicationCandidateAsync(employer.Id, granted, true, ct)
            : throw new UnauthorizedAccessException();
        if (!owner.RecruitmentConsent) throw new UnauthorizedAccessException();
        var application = await careers.ApplicationAsync(employer.Id, granted.ApplicationId!.Value, ct);
        if (application is not { IsActive: true } || application.CurrentStage().Code != "PRE_EMPLOYMENT")
            throw new InvalidOperationException("Pre-employment documents can only be uploaded after an offer is accepted.");
        var saved = await files.SaveAsync(employer.Id, owner.Id, upload, ct);
        var storageUsed = false;
        var fileId = Guid.NewGuid();
        try
        {
            storageUsed = await careers.WriteAsync(async () =>
            {
                var grant = await AccessAsync(employer.Id, code, true, ct);
                var currentCandidate = await ApplicationCandidateAsync(employer.Id, grant, true, ct);
                var currentApplication = await careers.ApplicationAsync(employer.Id, grant.ApplicationId!.Value, ct);
                if (currentCandidate.Id != owner.Id || !currentCandidate.RecruitmentConsent ||
                    currentApplication is not { IsActive: true } ||
                    currentApplication.CurrentStage().Code != "PRE_EMPLOYMENT")
                    throw new UnauthorizedAccessException();
                var existing = await candidates.FilesAsync(employer.Id, owner.Id, ct);
                if (existing.Any(item => item.Checksum == saved.Checksum))
                    throw new InvalidOperationException("This document is already attached to the candidate profile.");
                if (existing.Length >= 30)
                    throw new InvalidOperationException("This candidate profile cannot accept more files.");
                candidates.Add(new CandidateFile(fileId, employer.Id, owner.Id, Guid.Empty, "PreEmployment",
                    saved.Name, saved.ContentType, saved.Size, saved.Key, saved.Checksum, Now));
                candidates.Add(new CandidateEvent(Guid.NewGuid(), employer.Id, owner.Id, Guid.Empty,
                    "Pre-employment document uploaded", null, null, null, null, null, Now));
                return true;
            }, ct);
        }
        finally
        {
            if (!storageUsed)
            {
                try
                {
                    if (await candidates.FileAsync(employer.Id, fileId, CancellationToken.None) is null)
                        await files.DeleteAsync(saved.Key, CancellationToken.None);
                }
                catch { }
            }
        }
    }

    public async Task<CareerJobList> InternalJobsAsync(string? search, WorkArrangement? arrangement, int offset, CancellationToken ct)
    {
        var (_, employer) = await InternalEmployerAsync(false, ct);
        return await ListAsync(employer, PostingAudience.Internal, search, arrangement, offset, ct);
    }

    public async Task<CareerOpening> InternalJobAsync(Guid posting, CancellationToken ct)
    {
        var (_, employer) = await InternalEmployerAsync(false, ct);
        var policy = InternalPolicy(employer);
        return await OverviewAsync(employer, policy, posting, PostingAudience.Internal, true, ct);
    }

    public async Task<InternalOpportunityOptions> InternalOptionsAsync(CancellationToken ct)
    {
        var (actor, _) = await InternalEmployerAsync(false, ct);
        return await directory.EmployeeOptionsAsync(actor, ct);
    }

    public async Task<CandidateApplicationItem[]> MyApplicationsAsync(CancellationToken ct)
    {
        var (actor, _) = await InternalEmployerAsync(false, ct);
        var rows = await careers.EmployeeApplicationsAsync(actor.CompanyId, actor.EmployeeId!.Value, ct);
        return rows.Select(x => Describe(x.Application, x.VacancyTitle)).ToArray();
    }

    public async Task<CandidateApplicationItem> InternalApplyAsync(Guid posting, InternalApplicationInput input, CancellationToken ct)
    {
        var (actor, employer) = await InternalEmployerAsync(true, ct);
        var policy = InternalPolicy(employer);
        if (input.SubmissionKey == Guid.Empty) throw new ArgumentException("A submission key is required.");
        RequireConsent(policy, input.PrivacyVersion, input.Consent);
        var employee = actor.EmployeeId!.Value;
        var options = await directory.EmployeeOptionsAsync(actor, ct);
        var documentIds = (input.EmployeeDocumentIds ?? []).Distinct().ToArray();
        var chosen = options.Documents.Where(x => documentIds.Contains(x.Id)).ToArray();
        if (chosen.Length != documentIds.Length || chosen.Length > 10) throw new ArgumentException("Choose up to ten available employee documents.");
        return await careers.WriteAsync(async () =>
        {
            var candidate = await careers.InternalCandidateAsync(employer.Id, employee, ct);
            if (await candidates.ApplicationReplayAsync(employer.Id, input.SubmissionKey, ct) is { } prior)
            {
                if (prior.CandidateId != candidate?.Id || prior.PostingId != posting) throw new UnauthorizedAccessException();
                var list = await careers.EmployeeApplicationsAsync(employer.Id, employee, ct);
                return Describe(prior, list.First(x => x.Application.Id == prior.Id).VacancyTitle);
            }
            var published = await FindPosting(employer, posting, PostingAudience.Internal, ct);
            var now = Now;
            if (candidate is null)
            {
                candidate = new Candidate(employer.Id, Guid.NewGuid(), employee, now);
                candidate.Configure(new CandidateProfile(null, null, null, null, null, null, null));
                candidates.Add(candidate);
            }
            if (await candidates.HasActiveApplicationAsync(employer.Id, candidate.Id, published.Vacancy.Id, ct))
                throw new InvalidOperationException("You already have an active application to this vacancy.");
            if (!await registration.AllowsReapplicationAsync(employer.Id, published.Vacancy.Id, ct) &&
                await candidates.HasApplicationAsync(employer.Id, candidate.Id, published.Vacancy.Id, ct))
                throw new InvalidOperationException("Reapplication to this vacancy is not enabled.");
            candidate.SetConsent(true, candidate.TalentPoolConsent);
            RecordConsent(candidate, actor.UserId, policy.Version, "Authenticated internal applicant", now);
            var application = await registration.CreateAsync(candidate, published.Vacancy, published.Posting, input.SubmissionKey, actor.UserId, Today(employer), now, ct);
            candidates.Add(application);
            foreach (var document in chosen) careers.Add(new EmployeeApplicationDocument(employer.Id, application.Id, employee, document.Id, document.VersionId, now));
            return Describe(application, published.Vacancy.Title);
        }, ct);
    }

    private async Task<CareerJobList> ListAsync(CareerEmployer employer, PostingAudience audience, string? search,
        WorkArrangement? arrangement, int offset, CancellationToken ct)
    {
        search = search?.Trim();
        if (search?.Length > 120 || offset < 0 || arrangement is { } work && !Enum.IsDefined(work)) throw new ArgumentException("Check the job filters.");
        var rows = await careers.PublishedAsync(employer.Id, audience, Today(employer), search, arrangement, offset, ct);
        return new(employer.Name, rows.Select(row => Describe(employer, row)).ToArray());
    }

    private async Task<CareerOpening> OverviewAsync(CareerEmployer employer, CareerPolicy policy, Guid posting, PostingAudience audience,
        bool mayApply, CancellationToken ct)
    {
        var row = await FindPosting(employer, posting, audience, ct);
        var demand = row.Requisition;
        var job = row.Vacancy;
        var names = await directory.LabelsAsync(employer.Id, demand.DepartmentId, demand.EmploymentTypeId, job.WorkLocationId, ct);
        return new(Describe(employer, row), names, job.Responsibilities, job.Qualifications, job.Skills, job.Experience, job.Education,
            job.ShowCompensation && demand.Currency is not null ? new(demand.CompensationMin, demand.CompensationMax, demand.Currency) : null,
            job.OpensOn, policy.Version, policy.Notice, mayApply);
    }

    private async Task<(CareerEmployer Employer, CareerPolicy Policy)> PublicEmployerAsync(string company, CancellationToken ct)
    {
        var code = RecruitmentSetting.NormalizeCode(company);
        var policy = policies.ForCompany(code);
        if (policy is not { ExternalEnabled: true }) throw new KeyNotFoundException();
        var employer = await directory.EmployerAsync(code, ct) ?? throw new KeyNotFoundException();
        return (employer, policy);
    }

    private async Task<(RecruitmentActor Actor, CareerEmployer Employer)> InternalEmployerAsync(bool write, CancellationToken ct)
    {
        var actor = access.RequireCompany(InternalPermission, write);
        if (!actor.EmployeeId.HasValue) throw new UnauthorizedAccessException();
        var employer = await directory.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        return (actor, employer);
    }

    private CareerPolicy InternalPolicy(CareerEmployer employer) =>
        policies.ForCompany(employer.Code) ??
        throw new InvalidOperationException($"Configure Recruitment:Careers:Companies:{employer.Code}:PrivacyVersion and PrivacyNotice before showing an application form or accepting an internal application.");

    private async Task<CareerListingRow> FindPosting(CareerEmployer employer, Guid posting, PostingAudience audience, CancellationToken ct) =>
        await careers.PublishedAsync(employer.Id, posting, audience, Today(employer), ct) ?? throw new KeyNotFoundException();

    private async Task<CareerVerification> VerificationAsync(Guid company, Guid posting, string? code, bool track, CancellationToken ct)
    {
        if (!ValidCode(code)) throw new UnauthorizedAccessException();
        var verification = await careers.VerificationAsync(company, posting, Hash(code!), track, ct);
        return verification is not null && verification.ExpiresAtUtc > Now ? verification : throw new UnauthorizedAccessException();
    }

    private async Task<CareerAccessGrant> AccessAsync(Guid company, string? code, bool track, CancellationToken ct)
    {
        if (!ValidCode(code)) throw new UnauthorizedAccessException();
        return await careers.AccessAsync(company, Hash(code!), track, ct) is { } grant && grant.IsValid(Now) ? grant : throw new UnauthorizedAccessException();
    }

    private async Task<Candidate> ApplicationCandidateAsync(Guid company, CareerAccessGrant grant, bool requireActiveApplication, CancellationToken ct)
    {
        var job = grant.ApplicationId is Guid id ? await careers.ApplicationAsync(company, id, ct) : null;
        var candidate = job is not null && (!requireActiveApplication || job.IsActive) ? await candidates.FindAsync(company, job.CandidateId, false, ct) : null;
        return candidate is { Disposition: CandidateDisposition.Active, EmployeeId: null } ? candidate : throw new UnauthorizedAccessException();
    }

    private async Task<Candidate?> EarlierCandidateAsync(Guid company, string emailAddress, string? accessCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accessCode)) return null;
        var grant = await AccessAsync(company, accessCode, false, ct);
        var candidate = await ApplicationCandidateAsync(company, grant, false, ct);
        if (candidate.NormalizedEmail != emailAddress) throw new UnauthorizedAccessException();
        return await candidates.FindAsync(company, candidate.Id, true, ct);
    }

    private void RecordConsent(Candidate candidate, Guid user, string version, string reason, DateTime now) => candidates.Add(new CandidateEvent(
        Guid.NewGuid(), candidate.CompanyId, candidate.Id, user, "Application consent recorded", reason, version, true, candidate.TalentPoolConsent, null, now));

    private DateOnly Today(CareerEmployer employer) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(employer.TimeZone)).DateTime);

    private static void RequireConsent(CareerPolicy policy, string? version, bool consent)
    {
        if (!consent || version != policy.Version) throw new ArgumentException("Review the current privacy notice and record your consent before applying.");
    }

    private static CandidateApplicationItem Describe(JobApplication app, string title) => new(app.Id, app.Number, app.VacancyId, title,
        app.IsActive ? "Received" : "Closed", app.IsActive, DateTime.SpecifyKind(app.SubmittedAtUtc, DateTimeKind.Utc));

    private static CareerJob Describe(CareerEmployer employer, CareerListingRow row) => new(row.Posting.Id, employer.Name,
        row.Vacancy.Title, row.Vacancy.Description, row.Vacancy.Arrangement.ToString(), row.Vacancy.ClosesOn);

    private static CareerApplicationConfirmation Confirm(CareerAccessGrant grant, string secret) =>
        new(grant.Reference, secret, DateTime.SpecifyKind(grant.ExpiresAtUtc, DateTimeKind.Utc));

    private static string MakeToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static bool ValidCode(string? code) => code is { Length: 64 } && code.All(char.IsAsciiHexDigit);
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token.ToUpperInvariant())));
}

using System.Net.Mail;
using System.Text.Json;

namespace Recruitment.Domain;

public enum CandidateAvailability { Unknown = 1, Available, OpenToContact, Unavailable }
public enum CandidateDisposition { Active = 1, Archived, Merged, Disposed }

public record CandidateEducation(string? Institution, string? Qualification, string? Field, int? CompletionYear);
public record CandidateEmployment(string? Employer, string? Role, DateOnly? StartedOn, DateOnly? EndedOn);
public record CandidateCertification(string? Name, string? Issuer, DateOnly? IssuedOn, DateOnly? ExpiresOn);
public record CandidateBackground(CandidateEducation[]? Education, CandidateEmployment[]? Employment, string[]? Skills,
    CandidateCertification[]? Certifications);
public record CandidateProfile(string? FirstName, string? LastName, string? Email, string? Phone, string? Address,
    Guid? SourceId, CandidateBackground? Background);

public sealed class Candidate
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private Candidate() { }

    public Candidate(Guid companyId, Guid creationKey, Guid? employeeId, DateTime now)
    {
        if (companyId == Guid.Empty || creationKey == Guid.Empty || employeeId == Guid.Empty)
            throw new ArgumentException("A company, creation key and valid employment reference are required.");
        CompanyId = companyId;
        CreationKey = creationKey;
        EmployeeId = employeeId;
        Number = $"CAN-{now:yyyyMMdd}-{Id.ToString("N")[..12].ToUpperInvariant()}";
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid CreationKey { get; private set; }
    public string Number { get; private set; } = "";
    public Guid? EmployeeId { get; private set; }
    public Guid? SourceId { get; private set; }
    public string? FirstName { get; private set; }
    public string? LastName { get; private set; }
    public string? Email { get; private set; }
    public string? NormalizedEmail { get; private set; }
    public DateTime? EmailVerifiedAtUtc { get; private set; }
    public string? Phone { get; private set; }
    public string? NormalizedPhone { get; private set; }
    public string? Address { get; private set; }
    public string BackgroundJson { get; private set; } = "{}";
    public Guid? TalentCategoryId { get; private set; }
    public string TagsJson { get; private set; } = "[]";
    public CandidateAvailability Availability { get; private set; } = CandidateAvailability.Unknown;
    public CandidateDisposition Disposition { get; private set; } = CandidateDisposition.Active;
    public Guid? MergedIntoId { get; private set; }
    public DateOnly? RetainUntil { get; private set; }
    public bool LegalHold { get; private set; }
    public bool RecruitmentConsent { get; private set; }
    public bool TalentPoolConsent { get; private set; }
    public bool DataDisposed { get; private set; }
    public int Revision { get; private set; } = 1;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public CandidateBackground Background() => JsonSerializer.Deserialize<CandidateBackground>(BackgroundJson, Json)!;
    public string[] Tags() => JsonSerializer.Deserialize<string[]>(TagsJson, Json)!;

    public void Configure(CandidateProfile input)
    {
        RequireActive();
        if (EmployeeId is null)
        {
            var previousEmail = NormalizedEmail;
            FirstName = Vacancy.Text(input.FirstName, 100, "First name", true);
            LastName = Vacancy.Text(input.LastName, 100, "Last name", true);
            Email = Vacancy.Text(input.Email, 254, "Email address");
            Phone = Vacancy.Text(input.Phone, 40, "Phone number");
            if (Email is null && Phone is null) throw new ArgumentException("Provide an email address or phone number.");
            NormalizedEmail = NormalizeEmail(Email);
            if (!StringComparer.Ordinal.Equals(previousEmail, NormalizedEmail)) EmailVerifiedAtUtc = null;
            NormalizedPhone = NormalizePhone(Phone);
            Address = Vacancy.Text(input.Address, 600, "Address");
        }
        SourceId = input.SourceId;
        BackgroundJson = JsonSerializer.Serialize(CleanBackground(input.Background), Json);
        Revision++;
    }

    public void ConfirmEmail(string email, DateTime verifiedAtUtc)
    {
        RequireActive();
        if (verifiedAtUtc.Kind != DateTimeKind.Utc ||
            !StringComparer.Ordinal.Equals(NormalizedEmail, NormalizeEmail(email)))
            throw new InvalidOperationException("Only the candidate's currently recorded email can be verified.");
        EmailVerifiedAtUtc = verifiedAtUtc;
        Revision++;
    }

    public static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var text = email.Trim();
        if (text.Length > 254 || !MailAddress.TryCreate(text, out var address) || address.Address != text)
            throw new ArgumentException("Provide a valid email address.");
        return text.ToUpperInvariant();
    }

    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var text = phone.Trim();
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length is < 7 or > 15 || text.Length > 40 || text.TrimStart('+').Any(c => !(char.IsAsciiDigit(c) || c is ' ' or '(' or ')' or '-' or '.')))
            throw new ArgumentException("Use a phone number with 7 to 15 digits, including the country code when applicable.");
        return digits;
    }

    private static CandidateBackground CleanBackground(CandidateBackground? background)
    {
        var education = background?.Education ?? [];
        var jobs = background?.Employment ?? [];
        var certifications = background?.Certifications ?? [];
        var skills = background?.Skills ?? [];
        if (education.Length > 30 || jobs.Length > 30 || certifications.Length > 30 || skills.Length > 50 ||
            education.Any(x => x is null || x.CompletionYear is < 1900 or > 2200) ||
            jobs.Any(x => x is null || x.EndedOn < x.StartedOn) || certifications.Any(x => x is null || x.ExpiresOn < x.IssuedOn))
            throw new ArgumentException("Check professional background entry limits and dates.");
        return new(education.Select(x => new CandidateEducation(Vacancy.Text(x.Institution, 160, "Institution", true),
                Vacancy.Text(x.Qualification, 160, "Qualification", true), Vacancy.Text(x.Field, 160, "Field of study"), x.CompletionYear)).ToArray(),
            jobs.Select(x => new CandidateEmployment(Vacancy.Text(x.Employer, 160, "Employer", true), Vacancy.Text(x.Role, 160, "Role", true),
                x.StartedOn, x.EndedOn)).ToArray(),
            skills.Select(x => Vacancy.Text(x, 80, "Skill", true)!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            certifications.Select(x => new CandidateCertification(Vacancy.Text(x.Name, 160, "Certificate name", true),
                Vacancy.Text(x.Issuer, 160, "Issuer"), x.IssuedOn, x.ExpiresOn)).ToArray());
    }

    public void SetTalentPool(Guid? categoryId, CandidateAvailability availability, string[] tags)
    {
        RequireActive();
        if (!Enum.IsDefined(availability) || tags.Length > 20) throw new ArgumentException("Choose a valid availability and up to 20 tags.");
        if (categoryId.HasValue && !TalentPoolConsent) throw new InvalidOperationException("Record the candidate's talent pool consent first.");
        TalentCategoryId = categoryId;
        Availability = availability;
        TagsJson = JsonSerializer.Serialize(tags.Select(x => Vacancy.Text(x, 50, "Tag", true)!).Distinct(StringComparer.OrdinalIgnoreCase), Json);
        Revision++;
    }

    public void SetConsent(bool recruitment, bool talentPool)
    {
        RequireActive();
        RecruitmentConsent = recruitment;
        TalentPoolConsent = talentPool;
        if (!talentPool) TalentCategoryId = null;
        Revision++;
    }

    public void SetRetention(DateOnly? retainUntil, bool legalHold)
    {
        if (Disposition == CandidateDisposition.Disposed || DataDisposed)
            throw new InvalidOperationException("Disposed candidate data cannot receive new privacy changes.");
        RetainUntil = retainUntil;
        LegalHold = legalHold;
        Revision++;
    }

    public void SetArchive(bool archived)
    {
        if (Disposition is CandidateDisposition.Merged or CandidateDisposition.Disposed)
            throw new InvalidOperationException("Merged or disposed candidates cannot be restored as separate profiles.");
        Disposition = archived ? CandidateDisposition.Archived : CandidateDisposition.Active;
        Revision++;
    }

    public void DisposePersonalData()
    {
        if (LegalHold || EmployeeId.HasValue || Disposition == CandidateDisposition.Disposed)
            throw new InvalidOperationException("This candidate is on legal hold, linked to an HRIS employment, or already disposed.");
        FirstName = null;
        LastName = null;
        Email = null;
        NormalizedEmail = null;
        EmailVerifiedAtUtc = null;
        Phone = null;
        NormalizedPhone = null;
        Address = null;
        SourceId = null;
        BackgroundJson = "{}";
        TalentCategoryId = null;
        TagsJson = "[]";
        Availability = CandidateAvailability.Unknown;
        RecruitmentConsent = false;
        TalentPoolConsent = false;
        DataDisposed = true;
        if (Disposition != CandidateDisposition.Merged)
        {
            Disposition = CandidateDisposition.Disposed;
            MergedIntoId = null;
        }
        Revision++;
    }

    public void MergeInto(Candidate target)
    {
        RequireActive();
        if (target.Disposition != CandidateDisposition.Active || target.CompanyId != CompanyId || target.Id == Id ||
            LegalHold || target.LegalHold || EmployeeId.HasValue && EmployeeId != target.EmployeeId)
            throw new InvalidOperationException("These candidate profiles cannot be merged. Keep the internal employment on the canonical profile and resolve any legal hold first.");
        Disposition = CandidateDisposition.Merged;
        MergedIntoId = target.Id;
        TalentCategoryId = null;
        Revision++;
    }

    public void RepointAlias(Candidate previous, Candidate target)
    {
        if (Disposition != CandidateDisposition.Merged || MergedIntoId != previous.Id || target.CompanyId != CompanyId || LegalHold)
            throw new InvalidOperationException("A linked candidate cannot be reassigned while under legal hold.");
        MergedIntoId = target.Id;
        Revision++;
    }

    public void Touch() => Revision++;

    public void LinkEmployment(Guid employeeId)
    {
        RequireActive();
        if (employeeId == Guid.Empty) throw new ArgumentException("Select an employment in the current company.");
        if (EmployeeId is Guid existing && existing != employeeId)
            throw new InvalidOperationException("A candidate cannot be linked to a different HRIS employment.");
        if (EmployeeId == employeeId) return;
        EmployeeId = employeeId;
        FirstName = null;
        LastName = null;
        Email = null;
        NormalizedEmail = null;
        Phone = null;
        NormalizedPhone = null;
        Address = null;
        Revision++;
    }

    public void ClearEmailVerification() => EmailVerifiedAtUtc = null;

    public void RequireActive()
    {
        if (Disposition != CandidateDisposition.Active || DataDisposed)
            throw new InvalidOperationException("Only active candidates with retained profile data can be changed.");
    }
}

public sealed record CandidateNote(Guid Id, Guid CompanyId, Guid CandidateId, Guid UserId, string Text,
    bool Confidential, DateTime OccurredAtUtc);

public sealed record CandidateEvent(Guid Id, Guid CompanyId, Guid CandidateId, Guid UserId, string EventType,
    string? Reason, string? NoticeVersion, bool? RecruitmentConsent, bool? TalentPoolConsent, Guid? RelatedCandidateId, DateTime OccurredAtUtc);

public sealed record CandidateFile(Guid Id, Guid CompanyId, Guid CandidateId, Guid UserId, string Purpose, string Name,
    string ContentType, long Size, string StorageKey, string Checksum, DateTime UploadedAtUtc);

namespace Recruitment.Domain;

public enum VacancyStatus { Draft = 1, Open, OnHold, Filled, Closed, Cancelled }
public enum WorkArrangement { OnSite = 1, Hybrid, Remote }
public enum PostingAudience { Internal = 1, External }
public enum PostingStatus { Draft = 1, Published, Unpublished, Closed }

public record VacancyContent(string? Title, string? Description, string? Responsibilities, string? Qualifications, string? Skills,
    string? Experience, string? Education, WorkArrangement Arrangement, Guid? WorkLocationId, Guid? RecruiterId, Guid? HiringManagerId,
    DateOnly OpensOn, DateOnly ClosesOn, Guid PipelineId, int Headcount, bool ShowCompensation);

public sealed class Vacancy
{
    private Vacancy() { }

    public Vacancy(ManpowerRequest request, Guid creationKey, DateTime now)
    {
        if (request.Status != ManpowerStatus.Approved || request.ApprovedHeadcount is not > 0)
            throw new InvalidOperationException("A vacancy requires an approved manpower request.");
        if (creationKey == Guid.Empty) throw new ArgumentException("A creation key is required.");
        CompanyId = request.CompanyId;
        ManpowerRequestId = request.Id;
        CreationKey = creationKey;
        Number = $"VAC-{now:yyyyMMdd}-{Id.ToString("N")[..12].ToUpperInvariant()}";
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid ManpowerRequestId { get; private set; }
    public Guid CreationKey { get; private set; }
    public string Number { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Description { get; private set; } = "";
    public string Responsibilities { get; private set; } = "";
    public string Qualifications { get; private set; } = "";
    public string? Skills { get; private set; }
    public string? Experience { get; private set; }
    public string? Education { get; private set; }
    public WorkArrangement Arrangement { get; private set; }
    public Guid? WorkLocationId { get; private set; }
    public Guid? RecruiterId { get; private set; }
    public Guid? HiringManagerId { get; private set; }
    public DateOnly OpensOn { get; private set; }
    public DateOnly ClosesOn { get; private set; }
    public Guid PipelineId { get; private set; }
    public int Headcount { get; private set; }
    public int ReservedHeadcount { get; private set; }
    public int HiredHeadcount { get; private set; }
    public bool ShowCompensation { get; private set; }
    public VacancyStatus Status { get; private set; } = VacancyStatus.Draft;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public int Remaining => Headcount - ReservedHeadcount - HiredHeadcount;

    public void ReserveHeadcount()
    {
        if (Remaining <= 0) throw new InvalidOperationException("No approved vacancy headcount remains for this selection.");
        ReservedHeadcount++;
    }

    public void ReleaseHeadcountReservation()
    {
        if (ReservedHeadcount <= 0) throw new InvalidOperationException("No vacancy reservation is available to release.");
        ReservedHeadcount--;
    }

    public void CompleteReservedHire()
    {
        if (ReservedHeadcount <= 0 || HiredHeadcount >= Headcount || Status is VacancyStatus.Cancelled or VacancyStatus.Filled)
            throw new InvalidOperationException("A valid vacancy reservation is required to complete a hire.");
        ReservedHeadcount--;
        HiredHeadcount++;
        if (HiredHeadcount == Headcount) Status = VacancyStatus.Filled;
    }

    public void Configure(VacancyContent content)
    {
        if (Status is VacancyStatus.Cancelled or VacancyStatus.Filled)
            throw new InvalidOperationException("Cancelled or filled vacancies cannot be edited.");
        if (!Enum.IsDefined(content.Arrangement) || content.PipelineId == Guid.Empty)
            throw new ArgumentException("A work arrangement and a recruitment pipeline are required.");
        if (content.Arrangement is not WorkArrangement.Remote && content.WorkLocationId is null)
            throw new ArgumentException("Select a location for onsite or hybrid work.");
        if (content.OpensOn == default || content.ClosesOn < content.OpensOn)
            throw new ArgumentException("Select valid application opening and closing dates.");
        if (content.Headcount is < 1 or > 1000 || content.Headcount < HiredHeadcount + ReservedHeadcount)
            throw new ArgumentException("Headcount must cover existing hires and reservations and be between 1 and 1000.");
        Title = Text(content.Title, 160, "Job title", true)!;
        Description = Text(content.Description, 6000, "Job description", true)!;
        Responsibilities = Text(content.Responsibilities, 4000, "Responsibilities", true)!;
        Qualifications = Text(content.Qualifications, 4000, "Qualifications", true)!;
        Skills = Text(content.Skills, 2000, "Skills");
        Experience = Text(content.Experience, 1000, "Experience");
        Education = Text(content.Education, 1000, "Education");
        Arrangement = content.Arrangement;
        WorkLocationId = content.WorkLocationId;
        RecruiterId = content.RecruiterId;
        HiringManagerId = content.HiringManagerId;
        OpensOn = content.OpensOn;
        ClosesOn = content.ClosesOn;
        PipelineId = content.PipelineId;
        Headcount = content.Headcount;
        ShowCompensation = content.ShowCompensation;
    }

    public void ChangeStatus(VacancyStatus destination, DateOnly today)
    {
        var allowed = (Status, destination) switch
        {
            (VacancyStatus.Draft or VacancyStatus.OnHold or VacancyStatus.Closed, VacancyStatus.Open) =>
                Remaining > 0 && ClosesOn >= today && RecruiterId.HasValue && HiringManagerId.HasValue,
            (VacancyStatus.Open, VacancyStatus.OnHold) => true,
            (VacancyStatus.Open or VacancyStatus.OnHold, VacancyStatus.Closed) => ReservedHeadcount == 0,
            (VacancyStatus.Draft or VacancyStatus.Open or VacancyStatus.OnHold or VacancyStatus.Closed, VacancyStatus.Cancelled) =>
                HiredHeadcount == 0 && ReservedHeadcount == 0,
            _ => false
        };
        if (!allowed) throw new InvalidOperationException("Vacancy status change is unavailable. Opening requires open headcount, a current application window, a recruiter and a hiring manager.");
        Status = destination;
    }

    public bool AcceptingApplications(DateOnly today) => Status == VacancyStatus.Open && Remaining > 0 && OpensOn <= today && today <= ClosesOn;

    internal static string? Text(string? value, int max, string label, bool required = false)
    {
        var text = value?.Trim();
        if (text?.Length > max || required && string.IsNullOrEmpty(text))
            throw new ArgumentException($"Provide {label.ToLowerInvariant()} within {max} characters.");
        return string.IsNullOrEmpty(text) ? null : text;
    }
}

public sealed class JobPosting
{
    private JobPosting() { }

    public JobPosting(Vacancy vacancy, PostingAudience audience, string channel, Guid creationKey, DateTime now)
    {
        if (vacancy.Status is VacancyStatus.Cancelled or VacancyStatus.Filled || !Enum.IsDefined(audience) || creationKey == Guid.Empty)
            throw new ArgumentException("Choose a valid vacancy, posting audience and creation key.");
        CompanyId = vacancy.CompanyId;
        VacancyId = vacancy.Id;
        Audience = audience;
        Channel = RecruitmentSetting.NormalizeCode(channel);
        CreationKey = creationKey;
        Number = $"POST-{now:yyyyMMdd}-{Id.ToString("N")[..12].ToUpperInvariant()}";
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid VacancyId { get; private set; }
    public Guid CreationKey { get; private set; }
    public string Number { get; private set; } = "";
    public string Channel { get; private set; } = "";
    public PostingAudience Audience { get; private set; }
    public PostingStatus Status { get; private set; } = PostingStatus.Draft;
    public DateTime? PublishedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void ChangeStatus(Vacancy vacancy, PostingStatus destination, DateOnly today, DateTime now)
    {
        if (vacancy.Id != VacancyId || vacancy.CompanyId != CompanyId) throw new InvalidOperationException("Posting vacancy does not match.");
        var allowed = (Status, destination) switch
        {
            (PostingStatus.Draft or PostingStatus.Unpublished or PostingStatus.Closed, PostingStatus.Published) =>
                vacancy.Status == VacancyStatus.Open && vacancy.Remaining > 0 && vacancy.ClosesOn >= today,
            (PostingStatus.Published, PostingStatus.Unpublished) => true,
            (PostingStatus.Published or PostingStatus.Unpublished or PostingStatus.Draft, PostingStatus.Closed) => true,
            _ => false
        };
        if (!allowed) throw new InvalidOperationException("Posting status change is unavailable. Publication requires an open vacancy with an active or upcoming application window.");
        Status = destination;
        if (destination == PostingStatus.Published) PublishedAtUtc = now;
    }
}

public sealed record VacancyHistory(Guid Id, Guid CompanyId, Guid VacancyId, Guid? PostingId, string Action,
    string Status, DateTime OccurredAtUtc, Guid ActorUserId);

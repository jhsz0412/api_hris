namespace Offboarding.Domain;

public enum ExitInterviewStatus { Draft = 1, Submitted, Reviewed, Closed }

public sealed record ExitInterviewFields(DateOnly? InterviewDate, string? Interviewer, string? Reason,
    string? WhatWentWell, string? WhatCouldImprove, string? Suggestions, int? OverallRating,
    int? ManagementRating, int? WorkEnvironmentRating, string? Comments);

public sealed class ExitInterview
{
    private ExitInterview() { }
    internal ExitInterview(Guid companyId, Guid caseId)
    {
        if (companyId == Guid.Empty || caseId == Guid.Empty) throw new ArgumentException("An exit interview requires a company and offboarding case.");
        CompanyId = companyId;
        CaseId = caseId;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid CaseId { get; private set; }
    public DateOnly? InterviewDate { get; private set; }
    public string? Interviewer { get; private set; }
    public string? Reason { get; private set; }
    public string? WhatWentWell { get; private set; }
    public string? WhatCouldImprove { get; private set; }
    public string? Suggestions { get; private set; }
    public int? OverallRating { get; private set; }
    public int? ManagementRating { get; private set; }
    public int? WorkEnvironmentRating { get; private set; }
    public string? Comments { get; private set; }
    public string? HrNotes { get; private set; }
    public ExitInterviewStatus Status { get; private set; } = ExitInterviewStatus.Draft;
    public Guid? SubmittedBy { get; private set; }
    public DateTime? SubmittedAtUtc { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public Guid? ClosedBy { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void CheckVersion(byte[]? version, bool existing)
    {
        if (existing)
        {
            if (version is null || !RowVersion.SequenceEqual(version))
                throw new InvalidOperationException("Exit interview changed. Reload and retry.");
        }
        else if (version is { Length: > 0 })
        {
            throw new InvalidOperationException("Exit interview changed. Reload and retry.");
        }
    }

    public void SaveByEmployee(ExitInterviewFields fields, string action, Guid user, DateTime now)
    {
        if (Status is ExitInterviewStatus.Reviewed or ExitInterviewStatus.Closed)
            throw new InvalidOperationException("This exit interview has been reviewed and can no longer be changed.");
        if (action == "draft" && Status != ExitInterviewStatus.Draft)
            throw new InvalidOperationException("Submit the updated feedback to change a submitted exit interview.");
        if (action == "submit") RequireFeedback(fields);
        Apply(fields, null, false);
        if (action == "submit") Submit(user, now);
    }

    public void SaveByHr(ExitInterviewFields? fields, string action, Guid user, DateTime now,
        string? hrNotes, bool confidential)
    {
        if (action is "review" or "close")
        {
            if (action == "review")
            {
                if (Status != ExitInterviewStatus.Submitted)
                    throw new InvalidOperationException("Only submitted exit interviews can be reviewed.");
                Status = ExitInterviewStatus.Reviewed;
                ReviewedBy = user;
                ReviewedAtUtc = now;
            }
            else
            {
                if (Status != ExitInterviewStatus.Reviewed)
                    throw new InvalidOperationException("Only reviewed exit interviews can be closed.");
                Status = ExitInterviewStatus.Closed;
                ClosedBy = user;
                ClosedAtUtc = now;
            }
            return;
        }
        if (Status is ExitInterviewStatus.Reviewed or ExitInterviewStatus.Closed)
            throw new InvalidOperationException("Reviewed or closed exit interviews are locked.");
        if (action == "draft" && Status != ExitInterviewStatus.Draft)
            throw new InvalidOperationException("Use record to update a submitted exit interview.");
        var input = fields ?? new ExitInterviewFields(null, null, null, null, null, null, null, null, null, null);
        if (action == "record") RequireFeedback(input);
        Apply(input, confidential ? hrNotes : null, confidential);
        if (action == "record" && Status == ExitInterviewStatus.Draft)
        {
            Status = ExitInterviewStatus.Submitted;
            SubmittedBy = user;
            SubmittedAtUtc = now;
        }
    }

    private void Submit(Guid user, DateTime now)
    {
        Status = ExitInterviewStatus.Submitted;
        SubmittedBy = user;
        SubmittedAtUtc = now;
    }

    private static void RequireFeedback(ExitInterviewFields fields)
    {
        var wentWell = OffboardingTemplate.Optional(fields.WhatWentWell, 2000);
        var improve = OffboardingTemplate.Optional(fields.WhatCouldImprove, 2000);
        var suggestions = OffboardingTemplate.Optional(fields.Suggestions, 2000);
        if (wentWell is null && improve is null && suggestions is null)
            throw new ArgumentException("Provide structured exit feedback before submitting.");
    }

    private void Apply(ExitInterviewFields fields, string? hrNotes, bool setNotes)
    {
        if (fields.InterviewDate is { } date && date.Year < 1900)
            throw new ArgumentException("Select a valid interview date.");
        if (fields.OverallRating is < 1 or > 5 || fields.ManagementRating is < 1 or > 5 ||
            fields.WorkEnvironmentRating is < 1 or > 5)
            throw new ArgumentException("Exit interview ratings must be between 1 and 5.");
        InterviewDate = fields.InterviewDate;
        Interviewer = OffboardingTemplate.Optional(fields.Interviewer, 150);
        Reason = OffboardingTemplate.Optional(fields.Reason, 500);
        WhatWentWell = OffboardingTemplate.Optional(fields.WhatWentWell, 2000);
        WhatCouldImprove = OffboardingTemplate.Optional(fields.WhatCouldImprove, 2000);
        Suggestions = OffboardingTemplate.Optional(fields.Suggestions, 2000);
        OverallRating = fields.OverallRating;
        ManagementRating = fields.ManagementRating;
        WorkEnvironmentRating = fields.WorkEnvironmentRating;
        Comments = OffboardingTemplate.Optional(fields.Comments, 2000);
        if (setNotes) HrNotes = OffboardingTemplate.Optional(hrNotes, 2000);
    }
}

namespace Recruitment.Domain;

public enum ReferenceKind
{
    Source = 1, RequestReason, Priority, Stage, RejectionReason, WithdrawalReason,
    InterviewType, AssessmentType, OfferDeclineReason, TalentPoolCategory, VerificationType
}

public abstract class RecruitmentSetting(Guid companyId, string code)
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; } = companyId != Guid.Empty
        ? companyId : throw new ArgumentException("A company is required.");
    public string Code { get; private set; } = NormalizeCode(code);
    public string Name { get; private set; } = "";
    public string? Description { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static string NormalizeCode(string? code)
    {
        var normalized = code?.Trim() ?? "";
        if (normalized.Length is < 1 or > 30 || !char.IsAsciiLetterOrDigit(normalized[0]) ||
            normalized.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')))
            throw new ArgumentException("Enter a code of 1 to 30 letters, digits, periods, underscores or hyphens that starts with a letter or digit.");
        return normalized.ToUpperInvariant();
    }

    protected void SetDetails(string? name, string? description, bool active)
    {
        name = name?.Trim();
        description = description?.Trim();
        if (name is null || name.Length is < 1 or > 100) throw new ArgumentException("Enter a name of 1 to 100 characters.");
        if (description?.Length > 500) throw new ArgumentException("Description must be 500 characters or fewer.");
        Name = name;
        Description = string.IsNullOrEmpty(description) ? null : description;
        IsActive = active;
    }
}

public sealed class RecruitmentReference(Guid companyId, string code, ReferenceKind kind) : RecruitmentSetting(companyId, code)
{
    public ReferenceKind Kind { get; private set; } = Enum.IsDefined(kind) ? kind : throw new ArgumentOutOfRangeException(nameof(kind));
    public int SortOrder { get; private set; }

    public void Configure(string? name, string? description, bool active, int sortOrder)
    {
        if (sortOrder is < 0 or > 9999) throw new ArgumentException("Sort order must be between 0 and 9999.");
        SetDetails(name, description, active);
        SortOrder = sortOrder;
    }
}

public sealed class RecruitmentPipeline(Guid companyId, string code) : RecruitmentSetting(companyId, code)
{
    public const string DefaultCode = "STANDARD";
    public int Revision { get; private set; }
    public bool RequiresFinalSelectionApproval { get; private set; }
    public bool RequiresOfferApproval { get; private set; }
    public List<RecruitmentPipelineStage> Stages { get; } = [];

    public void Configure(string? name, string? description, bool active, IReadOnlyList<RecruitmentReference> stages,
        bool requiresFinalSelectionApproval = false, bool requiresOfferApproval = false)
    {
        if (stages.Count is < 1 or > 40 || stages.Select(stage => stage.Id).Distinct().Count() != stages.Count)
            throw new ArgumentException("Choose 1 to 40 different stages.");
        if (stages.Any(stage => stage.CompanyId != CompanyId || stage.Kind != ReferenceKind.Stage || active && !stage.IsActive))
            throw new ArgumentException("Choose stages from this company. An active pipeline requires active stages.");
        SetDetails(name, description, active);
        var selected = stages.Select(stage => stage.Id).ToHashSet();
        Stages.RemoveAll(stage => !selected.Contains(stage.StageId));
        var existing = Stages.ToDictionary(stage => stage.StageId);
        for (var index = 0; index < stages.Count; index++)
        {
            var id = stages[index].Id;
            if (existing.TryGetValue(id, out var link)) link.Position = index + 1;
            else Stages.Add(new RecruitmentPipelineStage(CompanyId, Id, id, index + 1));
        }
        RequiresFinalSelectionApproval = requiresFinalSelectionApproval;
        RequiresOfferApproval = requiresOfferApproval;
        Revision++;
    }
}

public sealed class RecruitmentPipelineStage(Guid companyId, Guid pipelineId, Guid stageId, int position)
{
    public Guid CompanyId { get; private set; } = companyId;
    public Guid PipelineId { get; private set; } = pipelineId;
    public Guid StageId { get; private set; } = stageId;
    public int Position { get; internal set; } = position;
}

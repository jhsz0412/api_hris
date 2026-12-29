using System.Text.Json;

namespace Performance.Domain;

public enum EvaluationTemplateStatus { Draft = 1, Published, Inactive }
public enum EvaluationCriterionKind { Kpi = 1, Competency }

public sealed record RatingLevel(decimal Value, string Label, string? Description);
public sealed record RatingThreshold(decimal Minimum, string Label);
public sealed record RatingDefinition(RatingLevel[] Levels, RatingThreshold[] Thresholds)
{
    public void Validate()
    {
        if (Levels is null || Levels.Length is < 2 or > 20 ||
            Levels.Any(x => x is null || x.Value is < 0 or > 100 || decimal.Round(x.Value, 2) != x.Value ||
                !EvaluationValidation.Required(x.Label, 100) || x.Description?.Length > 1000) ||
            Levels.Select(x => x.Value).Distinct().Count() != Levels.Length)
            throw new ArgumentException("Provide 2 to 20 distinct rating values from 0 to 100 with labels and up to two decimal places.");
        var min = Levels.Min(x => x.Value);
        var max = Levels.Max(x => x.Value);
        if (Thresholds is null || Thresholds.Length is < 1 or > 20 ||
            Thresholds.Any(x => x is null || x.Minimum < min || x.Minimum > max ||
                decimal.Round(x.Minimum, 2) != x.Minimum || !EvaluationValidation.Required(x.Label, 100)) ||
            Thresholds.Select(x => x.Minimum).Distinct().Count() != Thresholds.Length ||
            Thresholds.Min(x => x.Minimum) != min)
            throw new ArgumentException("Classification thresholds must be distinct, within the rating range, and start at its minimum.");
    }
}

public sealed record EvaluationCriterion(string Name, EvaluationCriterionKind Kind, string? Instructions,
    string Expectations, decimal Weight, bool RequiresRemarks);
public sealed record EvaluationCategory(string Name, decimal Weight, EvaluationCriterion[] Criteria);
public sealed record EvaluationTemplateDefinition(string Name, string? Description, Guid EvaluationTypeId,
    Guid RatingScaleId, Guid? DepartmentId, Guid? PositionId, Guid? EmploymentTypeId, bool RequiresSelfAssessment,
    bool RequiresFinalReview, EvaluationCategory[] Categories, bool RequiresCentralApproval = false)
{
    public void Validate(bool publishing)
    {
        if (!EvaluationValidation.Required(Name, 150) || Description?.Length > 2000 ||
            EvaluationTypeId == Guid.Empty || RatingScaleId == Guid.Empty)
            throw new ArgumentException("Provide a template name, evaluation type, and rating scale.");
        if (Categories is null || Categories.Length is < 1 or > 20 ||
            Categories.Any(x => x is null || !EvaluationValidation.Required(x.Name, 150) ||
                !EvaluationValidation.Weight(x.Weight) || x.Criteria is null || x.Criteria.Length is < 1 or > 50 ||
                x.Criteria.Any(c => c is null || !EvaluationValidation.Required(c.Name, 150) ||
                    !EvaluationValidation.Required(c.Expectations, 2000) || c.Instructions?.Length > 2000 ||
                    !EvaluationValidation.Weight(c.Weight) || !Enum.IsDefined(c.Kind))))
            throw new ArgumentException("Provide ordered categories with valid criteria, expectations, and weights.");
        if (publishing && (Categories.Sum(x => x.Weight) != 100 || Categories.Any(x => x.Criteria.Sum(c => c.Weight) != 100)))
            throw new ArgumentException("Category weights must total 100%, and criterion weights must total 100% within every category.");
    }
}

internal static class EvaluationValidation
{
    internal static bool Required(string? value, int length) => !string.IsNullOrWhiteSpace(value) && value.Length <= length;
    internal static bool Weight(decimal value) => value is > 0 and <= 100 && decimal.Round(value, 2) == value;

    internal static string Code(string? value)
    {
        if (!Required(value, 40) || value!.Trim().Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("Provide a code of up to 40 letters, digits, or hyphens.");
        return value.Trim().ToUpperInvariant();
    }
}

public sealed class EvaluationType
{
    private EvaluationType() { }
    public EvaluationType(Guid companyId, string code, string name)
    {
        CompanyId = companyId;
        Code = EvaluationValidation.Code(code);
        Rename(name);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public byte[] RowVersion { get; private set; } = [];

    public void Rename(string name)
    {
        if (!EvaluationValidation.Required(name, 100)) throw new ArgumentException("Provide an evaluation type name.");
        Name = name.Trim();
    }
}

public sealed class EvaluationRatingScale
{
    private EvaluationRatingScale() { }
    public EvaluationRatingScale(Guid companyId, string code, string name, RatingDefinition ratings)
    {
        CompanyId = companyId;
        Code = EvaluationValidation.Code(code);
        Revise(name, ratings);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string DefinitionJson { get; private set; } = "";
    public byte[] RowVersion { get; private set; } = [];
    public RatingDefinition Definition() => JsonSerializer.Deserialize<RatingDefinition>(DefinitionJson)!;

    public void Revise(string name, RatingDefinition ratings)
    {
        if (!EvaluationValidation.Required(name, 100)) throw new ArgumentException("Provide a rating scale name.");
        ArgumentNullException.ThrowIfNull(ratings);
        ratings.Validate();
        Name = name.Trim();
        DefinitionJson = JsonSerializer.Serialize(ratings);
    }
}

public sealed class EvaluationTemplate
{
    private EvaluationTemplate() { }
    public EvaluationTemplate(Guid companyId, string code, EvaluationTemplateDefinition definition)
    {
        CompanyId = companyId;
        Code = EvaluationValidation.Code(code);
        SaveDraft(definition);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public EvaluationTemplateStatus Status { get; private set; }
    public int PublishedRevision { get; private set; }
    public string DefinitionJson { get; private set; } = "";
    public byte[] RowVersion { get; private set; } = [];
    public EvaluationTemplateDefinition Definition() => JsonSerializer.Deserialize<EvaluationTemplateDefinition>(DefinitionJson)!;

    public void SaveDraft(EvaluationTemplateDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        definition.Validate(false);
        DefinitionJson = JsonSerializer.Serialize(definition);
        Status = EvaluationTemplateStatus.Draft;
    }

    public EvaluationTemplateRevision Publish(EvaluationType type, EvaluationRatingScale scale, DateTimeOffset now)
    {
        if (Status != EvaluationTemplateStatus.Draft) throw new InvalidOperationException("Only a draft can be published.");
        var definition = Definition();
        definition.Validate(true);
        if (type.CompanyId != CompanyId || scale.CompanyId != CompanyId ||
            type.Id != definition.EvaluationTypeId || scale.Id != definition.RatingScaleId)
            throw new ArgumentException("Use the selected evaluation type and scale from this company.");
        Status = EvaluationTemplateStatus.Published;
        PublishedRevision++;
        return new(this, type.Name, scale, now);
    }

    public void Deactivate()
    {
        if (Status == EvaluationTemplateStatus.Inactive) throw new InvalidOperationException("The template is already inactive.");
        Status = EvaluationTemplateStatus.Inactive;
    }
}

public sealed class EvaluationTemplateRevision
{
    private EvaluationTemplateRevision() { }
    internal EvaluationTemplateRevision(EvaluationTemplate template, string typeName, EvaluationRatingScale scale, DateTimeOffset now)
    {
        CompanyId = template.CompanyId;
        TemplateId = template.Id;
        Number = template.PublishedRevision;
        DefinitionJson = template.DefinitionJson;
        RatingJson = scale.DefinitionJson;
        RatingScaleName = scale.Name;
        EvaluationTypeName = typeName;
        PublishedAtUtc = now.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid TemplateId { get; private set; }
    public int Number { get; private set; }
    public string DefinitionJson { get; private set; } = "";
    public string RatingJson { get; private set; } = "";
    public string RatingScaleName { get; private set; } = "";
    public string EvaluationTypeName { get; private set; } = "";
    public DateTime PublishedAtUtc { get; private set; }
    public EvaluationTemplateDefinition Definition() => JsonSerializer.Deserialize<EvaluationTemplateDefinition>(DefinitionJson)!;
    public RatingDefinition Ratings() => JsonSerializer.Deserialize<RatingDefinition>(RatingJson)!;
}

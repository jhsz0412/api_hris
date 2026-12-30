using System.Text.Json;

namespace Benefits.Domain;

public enum BenefitHandoffKind { RecurringAllowance = 1, PremiumArrangement, EmployeeDeduction, Reimbursement }

public sealed record BenefitHandoffTerms(Guid EmployeeId, Guid PlanRevisionId, Guid? EnrollmentId, DateOnly EffectiveFrom,
    DateOnly? EffectiveTo, string Currency, decimal? Amount, decimal EmployeePremium, decimal EmployerPremium,
    BenefitContributionRule? EmployeeContribution = null, BenefitContributionRule? EmployerContribution = null);

public sealed class BenefitHandoff
{
    private BenefitHandoff() { }

    public BenefitHandoff(Guid company, BenefitHandoffKind kind, Guid sourceId, int version, BenefitHandoffTerms terms,
        Guid preparedBy, DateTimeOffset now)
    {
        if (!Enum.IsDefined(kind) || sourceId == Guid.Empty || version < 1 || preparedBy == Guid.Empty)
            throw new ArgumentException("A handoff requires an authorized source and version.");
        CompanyId = BenefitValidation.Company(company);
        Kind = kind;
        SourceId = sourceId;
        Version = version;
        TermsJson = JsonSerializer.Serialize(terms);
        CreatedByUserId = preparedBy;
        CreatedAtUtc = now.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public BenefitHandoffKind Kind { get; private set; }
    public Guid SourceId { get; private set; }
    public int Version { get; private set; }
    public int SchemaVersion { get; private set; } = 1;
    public string TermsJson { get; private set; } = "";
    public Guid CreatedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public BenefitHandoffTerms Terms() => JsonSerializer.Deserialize<BenefitHandoffTerms>(TermsJson)!;
}

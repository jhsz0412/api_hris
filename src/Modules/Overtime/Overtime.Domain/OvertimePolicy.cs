using System.Text.Json;

namespace Overtime.Domain;

public enum OvertimeRounding { None, Down, Nearest, Up }

public sealed record OvertimeCtoRules(Guid LeaveTypeId, int CreditMinutes, int OvertimeMinutes,
    int MinutesPerLeaveDay, int MaximumCreditMinutes, int ExpiresAfterDays, string AuthorizationReference);

public sealed record OvertimeRules
{
    public Guid[] EmploymentTypeIds { get; init; } = [];
    public Guid[] EmploymentStatusIds { get; init; } = [];
    public bool AllowBeforeShift { get; init; }
    public bool AllowAfterShift { get; init; }
    public bool AllowRestDays { get; init; }
    public bool AllowHolidays { get; init; }
    public int? AdvanceFilingDays { get; init; }
    public int? RetroactiveFilingDays { get; init; }
    public int? MinimumMinutes { get; init; }
    public int? MaximumDailyMinutes { get; init; }
    public int? MaximumWeeklyMinutes { get; init; }
    public int? MaximumMonthlyMinutes { get; init; }
    public int MinimumUnpaidBreakMinutes { get; init; }
    public OvertimeRounding Rounding { get; init; }
    public int RoundingIncrementMinutes { get; init; } = 1;
    public bool RequiresReason { get; init; } = true;
    public bool RequiresAttachment { get; init; }
    public bool RequiresApproval { get; init; } = true;
    public bool RequiresVerificationEvidence { get; init; }
    public bool AllowPartialApproval { get; init; }
    public bool AllowPolicyExceptions { get; init; }
    public bool AllowPaidOvertime { get; init; }
    public OvertimeCtoRules? Cto { get; init; }

    public OvertimeRules Validate()
    {
        if (EmploymentTypeIds is null || EmploymentStatusIds is null || EmploymentTypeIds.Contains(Guid.Empty) ||
            EmploymentStatusIds.Contains(Guid.Empty))
            throw new ArgumentException("Select valid employment classifications.");
        if (AdvanceFilingDays is < 0 or > 366 || RetroactiveFilingDays is < 0 or > 366)
            throw new ArgumentException("Filing windows must be from 0 to 366 days.");
        if (MinimumMinutes is < 1 or > 1440 || MaximumDailyMinutes is < 1 or > 1440 ||
            MaximumWeeklyMinutes is < 1 or > 10080 || MaximumMonthlyMinutes is < 1 or > 44640 ||
            MinimumMinutes > MaximumDailyMinutes || MinimumMinutes > MaximumWeeklyMinutes ||
            MinimumMinutes > MaximumMonthlyMinutes || MaximumDailyMinutes > MaximumWeeklyMinutes ||
            MaximumWeeklyMinutes > MaximumMonthlyMinutes || MaximumDailyMinutes > MaximumMonthlyMinutes)
            throw new ArgumentException("Duration limits must be positive and consistent across periods.");
        if (MinimumUnpaidBreakMinutes is < 0 or >= 1440 || !Enum.IsDefined(Rounding) ||
            RoundingIncrementMinutes is < 1 or > 60 || (Rounding == OvertimeRounding.None && RoundingIncrementMinutes != 1))
            throw new ArgumentException("Enter valid break and rounding settings.");
        if (Cto is not null && (Cto.LeaveTypeId == Guid.Empty || Cto.CreditMinutes is < 1 or > 1440 ||
            Cto.OvertimeMinutes is < 1 or > 1440 || Cto.MinutesPerLeaveDay is < 1 or > 1440 ||
            Cto.MaximumCreditMinutes is < 1 or > 44640 || Cto.ExpiresAfterDays is < 1 or > 3660 ||
            string.IsNullOrWhiteSpace(Cto.AuthorizationReference) || Cto.AuthorizationReference.Trim().Length > 500))
            throw new ArgumentException("CTO requires a Leave entitlement, conversion rules, and a verified authorization reference.");

        return this with
        {
            EmploymentTypeIds = EmploymentTypeIds.Distinct().Order().ToArray(),
            EmploymentStatusIds = EmploymentStatusIds.Distinct().Order().ToArray(),
            Cto = Cto is null ? null : Cto with { AuthorizationReference = Cto.AuthorizationReference.Trim() }
        };
    }
}

public sealed class OvertimePolicyRevision
{
    private OvertimePolicyRevision() { }

    public Guid Id { get; private init; }
    public Guid CompanyId { get; private init; }
    public string Name { get; private init; } = "";
    public DateOnly? EffectiveFrom { get; private init; }
    public string RulesJson { get; private init; } = "";
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    public OvertimeRules Rules() => JsonSerializer.Deserialize<OvertimeRules>(RulesJson)
        ?? throw new InvalidOperationException("Overtime policy rules are unavailable.");

    public static OvertimePolicyRevision Starter(Guid company) => Create(company, Guid.NewGuid(),
        "Starter policy", null, new OvertimeRules());

    public static OvertimePolicyRevision Publish(Guid company, Guid operation, string name, DateOnly effectiveFrom,
        OvertimeRules rules)
    {
        if (operation == Guid.Empty || effectiveFrom == default || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
            throw new ArgumentException("A policy name, effective date, and operation ID are required.");
        return Create(company, operation, name.Trim(), effectiveFrom, rules.Validate());
    }

    private static OvertimePolicyRevision Create(Guid company, Guid id, string name, DateOnly? date, OvertimeRules rules) => new()
    {
        Id = id, CompanyId = company, Name = name, EffectiveFrom = date, RulesJson = JsonSerializer.Serialize(rules)
    };
}

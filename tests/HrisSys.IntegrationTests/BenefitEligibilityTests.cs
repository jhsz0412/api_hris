using Benefits.Application;
using Benefits.Domain;

namespace HrisSys.IntegrationTests;

public sealed class BenefitEligibilityTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();
    private static readonly Guid Department = Guid.NewGuid();
    private static readonly Guid OtherDepartment = Guid.NewGuid();
    private static readonly Guid Position = Guid.NewGuid();
    private static readonly Guid EmploymentType = Guid.NewGuid();
    private static readonly Guid Status = Guid.NewGuid();

    private static BenefitPlanDefinition Definition(BenefitEligibilityRules? rules = null) => new(
        "Health Plan", null, Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 1), null,
        100_000m, 80m, new(BenefitContributionType.None, 0), new(BenefitContributionType.None, 0),
        true, 2, true, null, null, rules);

    private static BenefitEmployment Employment(
        DateOnly? start = null, DateOnly? regularized = null, Guid? department = null,
        Guid? employmentType = null, bool allowsAccess = true, bool archived = false,
        DateOnly? separated = null) => new(
        Employee, Company, "E-001", "Test Employee", department ?? Department, "Department",
        Position, "Position", employmentType ?? EmploymentType, "PERMANENT", "Permanent",
        Status, "Active", allowsAccess, start ?? new DateOnly(2025, 1, 1),
        start ?? new DateOnly(2025, 1, 1), regularized, archived, separated);

    [Fact]
    public void EvaluateAppliesTenureRegularizationWaitingPeriodAndCriteriaDeterministically()
    {
        var rules = new BenefitEligibilityRules(
            DepartmentIds: [Department], PositionIds: [Position], EmploymentTypeIds: [EmploymentType],
            EmploymentStatusIds: [Status], MinimumTenureDays: 180, RequiresRegularization: true,
            WaitingPeriodDays: 30);
        var definition = Definition(rules) with { EffectiveFrom = new DateOnly(2025, 1, 1) };
        var employment = Employment(new DateOnly(2025, 1, 1), new DateOnly(2025, 10, 1));

        var early = BenefitEligibilityService.Evaluate(definition, employment, new DateOnly(2025, 6, 1), []);
        Assert.False(early.Eligible);
        Assert.Equal(new DateOnly(2025, 10, 1), early.EligibleDate);
        Assert.Equal(new DateOnly(2025, 10, 31), early.EarliestCoverageDate);
        Assert.Equal(30, early.WaitingPeriodDays);
        Assert.Contains(early.Reasons, reason => reason.Contains("tenure", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(early.Reasons, reason => reason.Contains("Regularization", StringComparison.OrdinalIgnoreCase));

        var beforeRegularization = BenefitEligibilityService.Evaluate(definition, employment, new DateOnly(2025, 9, 1), []);
        Assert.False(beforeRegularization.Eligible);
        Assert.Equal(new DateOnly(2025, 10, 1), beforeRegularization.EligibleDate);

        var eligible = BenefitEligibilityService.Evaluate(definition, employment, new DateOnly(2025, 10, 1), []);
        Assert.True(eligible.Eligible);
        Assert.Empty(eligible.Reasons);
        Assert.Equal(new DateOnly(2025, 10, 1), eligible.EligibleDate);
        Assert.Equal(new DateOnly(2025, 10, 31), eligible.EarliestCoverageDate);
        Assert.Null(eligible.ExceptionApplied);

        var wrongDepartment = employment with { DepartmentId = OtherDepartment };
        Assert.False(BenefitEligibilityService.Evaluate(definition, wrongDepartment, new DateOnly(2026, 1, 1), []).Eligible);
        Assert.False(BenefitEligibilityService.Evaluate(definition, Employment(regularized: new DateOnly(2025, 10, 1), allowsAccess: false),
            new DateOnly(2026, 1, 1), []).Eligible);
        Assert.False(BenefitEligibilityService.Evaluate(definition, Employment(regularized: new DateOnly(2025, 10, 1), archived: true),
            new DateOnly(2026, 1, 1), []).Eligible);
        Assert.False(BenefitEligibilityService.Evaluate(definition, Employment(regularized: new DateOnly(2025, 10, 1),
            separated: new DateOnly(2025, 12, 1)), new DateOnly(2026, 1, 1), []).Eligible);

        // Same inputs always yield the same decision.
        Assert.Equal(eligible, BenefitEligibilityService.Evaluate(definition, employment, new DateOnly(2025, 10, 1), []));
    }

    [Fact]
    public void EvaluateHonorsAuditedIndividualExceptionsAndPlanDates()
    {
        var rules = new BenefitEligibilityRules(MinimumTenureDays: 3650);
        var definition = Definition(rules) with { EffectiveFrom = new DateOnly(2026, 2, 1) };
        var employment = Employment(new DateOnly(2025, 1, 1));
        var asOf = new DateOnly(2026, 3, 1);

        Assert.False(BenefitEligibilityService.Evaluate(definition, employment, asOf, []).Eligible);

        var allow = new BenefitEligibilityException(Company, Guid.NewGuid(), Employee, BenefitExceptionType.Allow,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "Approved by committee", true);
        var allowed = BenefitEligibilityService.Evaluate(definition, employment, asOf, [allow]);
        Assert.True(allowed.Eligible);
        var expectedAllowFrom = new DateOnly(2026, 2, 1);
        Assert.Equal(expectedAllowFrom, allowed.EligibleDate);
        Assert.Equal(expectedAllowFrom.AddDays(rules.WaitingPeriodDays), allowed.EarliestCoverageDate);
        Assert.StartsWith("Allow:", allowed.ExceptionApplied);

        var allowExpired = new BenefitEligibilityException(Company, Guid.NewGuid(), Employee, BenefitExceptionType.Allow,
            new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), "Expired", true);
        Assert.False(BenefitEligibilityService.Evaluate(definition, employment, asOf, [allowExpired]).Eligible);

        var deny = new BenefitEligibilityException(Company, Guid.NewGuid(), Employee, BenefitExceptionType.Deny,
            new DateOnly(2026, 1, 1), null, "Policy exclusion", true);
        var denied = BenefitEligibilityService.Evaluate(definition, employment, asOf, [allow, deny]);
        Assert.False(denied.Eligible);
        Assert.StartsWith("Deny:", denied.ExceptionApplied);

        var inactiveDeny = new BenefitEligibilityException(Company, Guid.NewGuid(), Employee, BenefitExceptionType.Deny,
            new DateOnly(2026, 1, 1), null, "Disabled", false);
        Assert.True(BenefitEligibilityService.Evaluate(definition, employment, asOf, [allow, inactiveDeny]).Eligible);

        Assert.False(BenefitEligibilityService.Evaluate(definition with { EffectiveTo = new DateOnly(2026, 2, 15) },
            employment, asOf, []).Eligible);
        var futureAllow = new BenefitEligibilityException(Company, Guid.NewGuid(), Employee, BenefitExceptionType.Allow,
            new DateOnly(2026, 2, 1), null, "Future approval", true);
        Assert.False(BenefitEligibilityService.Evaluate(definition, employment,
            new DateOnly(2026, 1, 15), [futureAllow]).Eligible);
        Assert.Throws<ArgumentException>(() => new BenefitEligibilityException(Company, Guid.NewGuid(), Employee,
            BenefitExceptionType.Allow, new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1), "Bad range", true));
        Assert.Throws<ArgumentException>(() => new BenefitEligibilityRules(MinimumTenureDays: -1).Validate());
        Assert.Throws<ArgumentException>(() => new BenefitEligibilityRules(WaitingPeriodDays: 400).Validate());
    }

    [Fact]
    public void MembershipMetadataValidatesVerificationAndFields()
    {
        var userId = Guid.NewGuid();
        var membership = new BenefitStatutoryMembership(Company, Employee, BenefitStatutoryProgram.Sss, Guid.NewGuid());
        Assert.Equal(BenefitVerificationStatus.Unverified, membership.VerificationStatus);
        membership.UpdateMetadata(BenefitVerificationStatus.Verified, "REG-1", new DateOnly(2025, 1, 2),
            "Employer coverage", "DOC-1", "Notes", userId, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal("REG-1", membership.RegistrationReference);
        Assert.NotNull(membership.VerifiedAtUtc);
        Assert.Equal(userId, membership.VerifiedByUserId);
        membership.UpdateMetadata(BenefitVerificationStatus.NeedsCorrection, null, null, null, null, null, userId,
            new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Null(membership.VerifiedAtUtc);
        Assert.Null(membership.RegistrationReference);
        Assert.Throws<ArgumentException>(() => new BenefitStatutoryMembership(Company, Guid.Empty,
            BenefitStatutoryProgram.Sss));
        Assert.Throws<ArgumentException>(() => new BenefitStatutoryMembership(Company, Employee,
            (BenefitStatutoryProgram)99));
        var ecc = new BenefitStatutoryMembership(Company, Employee, BenefitStatutoryProgram.Ecc);
        Assert.Null(ecc.GovernmentIdentificationId);
    }
}

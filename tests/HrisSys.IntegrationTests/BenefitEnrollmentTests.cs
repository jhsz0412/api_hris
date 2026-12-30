using System.Text.Json;
using Benefits.Domain;

namespace HrisSys.IntegrationTests;

public sealed class BenefitEnrollmentTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();
    private static readonly Guid Plan = Guid.NewGuid();
    private static readonly Guid Revision = Guid.NewGuid();

    private static string DefinitionJson(DateOnly? effectiveTo = null, bool allowsDependents = true,
        int? maxDependents = 2, string[]? allowedRelationships = null) => JsonSerializer.Serialize(new BenefitPlanDefinition(
        "Health Plan", null, Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 1), effectiveTo,
        100_000m, null, new(BenefitContributionType.None, 0), new(BenefitContributionType.None, 0),
        allowsDependents, maxDependents, false, null, null, AllowedDependentRelationships: allowedRelationships));

    private static BenefitEnrollment Enrollment(DateOnly? start = null, DateOnly? end = null,
        BenefitPremiumArrangement arrangement = BenefitPremiumArrangement.EmployerPaid,
        decimal employeePremium = 0m, decimal employerPremium = 1000m,
        DateOnly? effectiveTo = null, bool allowsDependents = true, int? maxDependents = 2,
        string[]? allowedRelationships = null) =>
        new(Company, Employee, Plan, Revision, 1, "HMO-1",
            DefinitionJson(effectiveTo, allowsDependents, maxDependents, allowedRelationships),
            "Health & Medical", "HMO", BenefitAdministrationMethod.ProviderAdministered, "Provider",
            start ?? new DateOnly(2026, 6, 1), end, "PROV-1", arrangement, employeePremium, employerPremium);

    [Fact]
    public void EnrollmentValidatesCoverageDatesPremiumArrangementsAndStatusLifecycle()
    {
        var enrollment = Enrollment();
        Assert.Equal(BenefitEnrollmentStatus.Pending, enrollment.Status);
        Assert.Equal("Health Plan", enrollment.Definition().Name);

        Assert.Throws<ArgumentException>(() => Enrollment(start: new DateOnly(2025, 12, 31)));
        Assert.Throws<ArgumentException>(() => Enrollment(start: new DateOnly(2026, 6, 1), end: new DateOnly(2026, 5, 1)));
        Assert.Throws<ArgumentException>(() => Enrollment(effectiveTo: new DateOnly(2026, 3, 1)));
        Assert.Throws<ArgumentException>(() => Enrollment(end: new DateOnly(2026, 7, 1),
            effectiveTo: new DateOnly(2026, 6, 30)));
        Assert.Throws<ArgumentException>(() => Enrollment(arrangement: BenefitPremiumArrangement.EmployerPaid,
            employeePremium: 10m));
        Assert.Throws<ArgumentException>(() => Enrollment(arrangement: BenefitPremiumArrangement.EmployeePaid,
            employerPremium: 10m));
        Assert.Throws<ArgumentException>(() => Enrollment(arrangement: BenefitPremiumArrangement.Shared,
            employeePremium: 0m, employerPremium: 0m));
        Assert.Throws<ArgumentException>(() => Enrollment(employeePremium: -1m));

        enrollment.Activate();
        Assert.Equal(BenefitEnrollmentStatus.Active, enrollment.Status);
        Assert.Throws<InvalidOperationException>(() => enrollment.Activate());
        Assert.Throws<ArgumentException>(() => enrollment.Suspend(""));
        enrollment.Suspend("Review");
        Assert.Equal(BenefitEnrollmentStatus.Suspended, enrollment.Status);
        Assert.Throws<InvalidOperationException>(() => enrollment.Cancel("Not pending"));
        enrollment.Reactivate();
        Assert.Equal(BenefitEnrollmentStatus.Active, enrollment.Status);
        Assert.Throws<ArgumentException>(() => enrollment.Terminate("", new DateOnly(2026, 7, 1)));
        Assert.Throws<ArgumentException>(() => enrollment.Terminate("Separated", new DateOnly(2026, 5, 1)));
        enrollment.Terminate("Separated", new DateOnly(2026, 7, 1));
        Assert.Equal(BenefitEnrollmentStatus.Terminated, enrollment.Status);
        Assert.Equal(new DateOnly(2026, 7, 1), enrollment.CoverageEndDate);
        Assert.Throws<InvalidOperationException>(() => enrollment.UpdateDetails(new DateOnly(2026, 6, 1), null, null,
            BenefitPremiumArrangement.EmployerPaid, 0m, 1000m));

        var expiring = Enrollment();
        expiring.Activate();
        expiring.Expire(new DateOnly(2026, 8, 1));
        Assert.Equal(BenefitEnrollmentStatus.Expired, expiring.Status);
        Assert.Equal(new DateOnly(2026, 8, 1), expiring.CoverageEndDate);

        var cancelling = Enrollment();
        Assert.Throws<ArgumentException>(() => cancelling.Cancel(" "));
        cancelling.Cancel("Withdrawn");
        Assert.Equal(BenefitEnrollmentStatus.Cancelled, cancelling.Status);
    }

    [Fact]
    public void DependentCoverageSnapshotsAndVerificationRequireDocumentation()
    {
        var enrollment = Enrollment();
        var dependent = new BenefitEnrollmentDependent(Company, enrollment.Id, Guid.NewGuid(), "Jane Doe",
            "Spouse", new DateOnly(1990, 1, 1), "F", 250m, "EMP-DOC-1");
        Assert.Equal("Jane Doe", dependent.FullName);
        Assert.Equal("Spouse", dependent.Relationship);
        Assert.Equal(250m, dependent.AdditionalPremiumAmount);
        Assert.Equal(BenefitVerificationStatus.Unverified, dependent.VerificationStatus);
        Assert.Throws<ArgumentException>(() => new BenefitEnrollmentDependent(Company, enrollment.Id,
            Guid.NewGuid(), "", "Spouse", null, null, 0m, null));
        Assert.Throws<ArgumentException>(() => new BenefitEnrollmentDependent(Company, enrollment.Id,
            Guid.NewGuid(), "Jane Doe", "Spouse", null, null, -1m, null));

        var bounded = Enrollment(end: new DateOnly(2026, 12, 31));
        var boundedDependent = new BenefitEnrollmentDependent(Company, bounded.Id, Guid.NewGuid(), "Jane Doe",
            "Spouse", new DateOnly(1990, 1, 1), "F", 0m, null);
        boundedDependent.SetCoverage(bounded, new DateOnly(2026, 7, 1), new DateOnly(2026, 10, 31), 5000m);
        Assert.Equal(new DateOnly(2026, 7, 1), boundedDependent.CoverageStartDate);
        Assert.Equal(new DateOnly(2026, 10, 31), boundedDependent.CoverageEndDate);
        Assert.Equal(5000m, boundedDependent.CoverageLimit);
        Assert.Throws<ArgumentException>(() => boundedDependent.SetCoverage(bounded,
            new DateOnly(2026, 5, 31), null, null));
        Assert.Throws<ArgumentException>(() => boundedDependent.SetCoverage(bounded,
            new DateOnly(2026, 7, 1), new DateOnly(2027, 1, 1), null));
        Assert.Throws<ArgumentException>(() => boundedDependent.SetCoverage(bounded, null, null, 100_001m));
        Assert.Throws<ArgumentException>(() => boundedDependent.SetCoverage(bounded, null, null, -1m));
        var restricted = Enrollment(allowedRelationships: ["Child"]);
        var ineligibleRelationship = new BenefitEnrollmentDependent(Company, restricted.Id, Guid.NewGuid(),
            "Jane Doe", "Spouse", null, null, 0m, null);
        Assert.Throws<ArgumentException>(() => ineligibleRelationship.SetCoverage(restricted, null, null, null));

        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
        Assert.Throws<ArgumentException>(() => dependent.UpdateVerification(300m, null,
            BenefitVerificationStatus.Verified, null, actor, now));
        dependent.UpdateVerification(300m, "EMP-DOC-1", BenefitVerificationStatus.Verified, "Checked", actor, now);
        Assert.Equal(300m, dependent.AdditionalPremiumAmount);
        Assert.Equal(BenefitVerificationStatus.Verified, dependent.VerificationStatus);
        Assert.Equal(now.UtcDateTime, dependent.VerifiedAtUtc);
        Assert.Equal(actor, dependent.VerifiedByUserId);
        dependent.UpdateVerification(300m, "EMP-DOC-1", BenefitVerificationStatus.NeedsCorrection, null, actor,
            now.AddDays(1));
        Assert.Null(dependent.VerifiedAtUtc);
        Assert.Null(dependent.VerifiedByUserId);
        Assert.Throws<ArgumentException>(() => dependent.UpdateVerification(-1m, "DOC",
            BenefitVerificationStatus.Pending, null, actor, now));

        var history = new BenefitEnrollmentHistory(Company, enrollment.Id, "Activated", null,
            BenefitEnrollmentStatus.Pending, "Approved", "Enrollment activated.", actor, now);
        Assert.Equal("Activated", history.Action);
        Assert.Equal(now.UtcDateTime, history.OccurredAtUtc);
        Assert.Throws<ArgumentException>(() => new BenefitEnrollmentHistory(Company, enrollment.Id, "",
            null, null, null, null, actor, now));
    }
}

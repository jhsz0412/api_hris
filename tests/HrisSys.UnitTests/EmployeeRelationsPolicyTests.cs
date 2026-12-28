using EmployeeRelations.Domain;

namespace HrisSys.UnitTests;

public sealed class EmployeeRelationsPolicyTests
{
    [Fact]
    public void DraftPolicyCreatesImmutableMetadataForItsVersion()
    {
        var policy = new ConductPolicy
        {
            CompanyId = Guid.NewGuid(),
            Code = "CODE-2026",
            Name = "Code of Conduct",
            EffectiveFrom = new DateOnly(2026, 1, 1)
        };
        policy.Validate();

        var version = policy.CreateDraftVersion("Version 1", "Policy text");

        Assert.Equal(1, policy.CurrentVersion);
        Assert.Equal(ConductPolicyStatus.Draft, policy.Status);
        Assert.Equal(ConductPolicyVersionStatus.Draft, version.Status);
        Assert.Contains(version, policy.Versions);
    }

    [Fact]
    public void PolicyRejectsInvalidEffectivityAndVersionText()
    {
        var policy = new ConductPolicy
        {
            CompanyId = Guid.NewGuid(),
            Code = "POLICY",
            Name = "Policy",
            EffectiveFrom = new DateOnly(2026, 2, 1),
            EffectiveTo = new DateOnly(2026, 1, 1)
        };
        Assert.Throws<ArgumentException>(() => policy.Validate());

        var longText = new ConductPolicyVersion
        {
            EffectiveFrom = new DateOnly(2026, 1, 1),
            Title = "Version",
            PolicyText = new string('X', 20001)
        };
        Assert.Throws<ArgumentException>(() => longText.Validate());
    }

    [Fact]
    public void OffenseAndCategoryDatesAreValidated()
    {
        var offense = new PolicyOffense
        {
            ViolationCategoryId = Guid.NewGuid(),
            Code = "TARDINESS",
            Name = "Tardiness",
            EffectiveFrom = new DateOnly(2026, 2, 1),
            EffectiveTo = new DateOnly(2026, 1, 1)
        };
        Assert.Throws<ArgumentException>(() => offense.Validate());
    }
}

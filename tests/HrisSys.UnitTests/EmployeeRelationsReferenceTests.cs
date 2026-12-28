using EmployeeRelations.Domain;

namespace HrisSys.UnitTests;

public sealed class EmployeeRelationsReferenceTests
{
    [Fact]
    public void ReferenceValidationNormalizesCodeAndTrimsText()
    {
        var item = new IncidentType
        {
            CompanyId = Guid.NewGuid(),
            Code = " safety-incident ",
            Name = " Safety Incident ",
            Description = "  Workplace safety  "
        };

        item.Validate();

        Assert.Equal("SAFETY-INCIDENT", item.NormalizedCode);
        Assert.Equal("safety-incident", item.Code);
        Assert.Equal("Safety Incident", item.Name);
        Assert.Equal("Workplace safety", item.Description);
    }

    [Fact]
    public void ReferenceValidationRejectsInvalidCodeAndLongNames()
    {
        var invalidCode = new SeverityLevel { Code = "_LOW", Name = "Low" };
        Assert.Throws<ArgumentException>(() => invalidCode.Validate());

        var longName = new IncidentType { Code = "TEST", Name = new string('X', 101) };
        Assert.Throws<ArgumentException>(() => longName.Validate());
    }

    [Fact]
    public void PhaseOneDefaultsCoverAllRequiredReferenceCategories()
    {
        Assert.NotEmpty(EmployeeRelationsReferenceDefaults.IncidentTypes);
        Assert.NotEmpty(EmployeeRelationsReferenceDefaults.ViolationClassifications);
        Assert.NotEmpty(EmployeeRelationsReferenceDefaults.SeverityLevels);
        Assert.NotEmpty(EmployeeRelationsReferenceDefaults.DisciplinaryActionTypes);
        Assert.NotEmpty(EmployeeRelationsReferenceDefaults.CaseClosureReasons);
    }
}

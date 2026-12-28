using EmployeeRelations.Domain;

namespace HrisSys.UnitTests;

public sealed class EmployeeRelationsIncidentTests
{
    [Fact]
    public void IncidentValidationNormalizesReportNumber()
    {
        var report = new IncidentReport
        {
            CompanyId = Guid.NewGuid(),
            ReportNumber = " inc-2026-001 ",
            ReporterEmployeeId = Guid.NewGuid(),
            IncidentAtUtc = DateTime.UtcNow,
            Location = "Main Office",
            Description = "Employee conduct incident."
        };

        report.Validate();

        Assert.Equal("INC-2026-001", report.NormalizedReportNumber);
        Assert.Equal("inc-2026-001", report.ReportNumber);
    }

    [Fact]
    public void IncidentRequiresLocationDescriptionAndReporter()
    {
        var report = new IncidentReport
        {
            ReportNumber = "INC-1",
            IncidentAtUtc = DateTime.UtcNow
        };

        Assert.Throws<ArgumentException>(() => report.Validate());
    }

    [Fact]
    public void DraftIncidentTransitionsCanBeTracked()
    {
        var report = new IncidentReport
        {
            CompanyId = Guid.NewGuid(),
            ReportNumber = "INC-2",
            ReporterEmployeeId = Guid.NewGuid(),
            IncidentAtUtc = DateTime.UtcNow,
            Location = "Plant",
            Description = "Safety report.",
            Status = IncidentReportStatus.Draft
        };
        report.Validate();
        report.Status = IncidentReportStatus.Submitted;
        report.SubmittedAtUtc = DateTime.UtcNow;

        Assert.Equal(IncidentReportStatus.Submitted, report.Status);
        Assert.NotNull(report.SubmittedAtUtc);
    }
}

using EmployeeRelations.Domain;

namespace HrisSys.UnitTests;

public sealed class EmployeeRelationsPhase10Tests
{
    [Fact]
    public void NteCannotValidateServiceBeforeIssuanceDates()
    {
        var notice = new NoticeToExplain
        {
            CompanyId = Guid.NewGuid(),
            NoticeNumber = "NTE-1",
            CaseId = Guid.NewGuid(),
            RespondentEmployeeId = Guid.NewGuid(),
            Allegations = "Alleged misconduct",
            Instructions = "Submit a written explanation",
            IssuanceDate = new DateOnly(2026, 1, 10),
            ResponseDeadline = new DateOnly(2026, 1, 9)
        };
        Assert.Throws<ArgumentException>(() => notice.Validate());
    }

    [Fact]
    public void NoticeOfDecisionRequiresNumberAndText()
    {
        var decision = new NoticeOfDecision
        {
            CompanyId = Guid.NewGuid(),
            CaseId = Guid.NewGuid(),
            RespondentEmployeeId = Guid.NewGuid(),
            DecisionNumber = "",
            DecisionText = ""
        };
        Assert.Throws<ArgumentException>(() => decision.Validate());
    }

    [Fact]
    public void UnsupportedDisciplinaryActionEndDateIsValidated()
    {
        var action = new DisciplinaryAction
        {
            CompanyId = Guid.NewGuid(),
            ActionNumber = "ACT-1",
            CaseId = Guid.NewGuid(),
            DecisionId = Guid.NewGuid(),
            EmployeeId = Guid.NewGuid(),
            ActionTypeId = Guid.NewGuid(),
            Reason = "Approved sanction",
            EffectiveDate = new DateOnly(2026, 2, 10),
            EndDate = new DateOnly(2026, 2, 1)
        };
        Assert.Throws<ArgumentException>(() => action.Validate());
    }
}

using EmployeeRelations.Application;
using EmployeeRelations.Domain;

namespace HrisSys.Api.Integrations;

internal sealed class DisciplinaryActionPersonnelExecutor : IDisciplinaryActionPersonnelExecutor
{
    public Task<DisciplinaryPersonnelExecutionResult> ExecuteAsync(Guid companyId, DisciplinaryAction action,
        string actionTypeCode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (actionTypeCode.Equals("VERBAL-WARNING", StringComparison.OrdinalIgnoreCase) ||
            actionTypeCode.Equals("WRITTEN-WARNING", StringComparison.OrdinalIgnoreCase) ||
            actionTypeCode.Equals("REPRIMAND", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new DisciplinaryPersonnelExecutionResult(true, false,
                $"ER-ACTION:{action.Id:D}", "Warning/reprimand record finalized; no Personnel or Organization mutation required."));
        }
        if (actionTypeCode.Equals("SUSPENSION", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new DisciplinaryPersonnelExecutionResult(false, true,
                $"ER-ACTION:{action.Id:D}", "Suspension requires authorized manual Personnel processing; no automatic attendance or payroll mutation was applied."));
        }
        if (actionTypeCode.Equals("DISMISSAL-RECOMMENDATION", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new DisciplinaryPersonnelExecutionResult(false, true,
                $"ER-ACTION:{action.Id:D}", "Dismissal recommendation requires authorized manual Offboarding/Personnel processing; no automatic termination was applied."));
        }
        return Task.FromResult(new DisciplinaryPersonnelExecutionResult(false, true,
            $"ER-ACTION:{action.Id:D}", $"Unsupported sanction code '{actionTypeCode}' requires authorized manual processing."));
    }
}

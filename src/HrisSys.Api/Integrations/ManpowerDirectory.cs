using Organization.Application.Interfaces;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class ManpowerDirectory(IOrganizationRepository organization, ICompanyContext company,
    IApprovalOrganizationDirectory localDates, TimeProvider clock) : IManpowerDirectory
{
    public async Task<ManpowerOrgOptions> OptionsAsync(RecruitmentActor actor, bool mine, CancellationToken ct)
    {
        if (company.CompanyId != actor.CompanyId || company.ReadCompanyIds.Count != 1) throw new UnauthorizedAccessException();
        Guid? departmentId = null;
        if (mine)
        {
            var requester = actor.EmployeeId is Guid employeeId
                ? await organization.GetEmployeeReadAsync(employeeId, false, EmployeeReadScope.Global, ct) : null;
            if (requester is null || requester.CompanyId != actor.CompanyId || requester.IsArchived) throw new UnauthorizedAccessException();
            departmentId = requester.DepartmentId;
        }
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await localDates.TimeZoneAsync(actor.CompanyId, ct));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var departments = (await organization.DepartmentsAsync(ct)).Where(x => x.IsActive && (!departmentId.HasValue || x.Id == departmentId))
            .Select(x => new ManpowerOption(x.Id, x.Name)).ToArray();
        var activePositions = (await organization.PositionsListAsync(ct)).Where(x => x.IsActive).Select(x => x.Id).ToHashSet();
        var positions = (await organization.DepartmentPositionsAsync(departmentId, null, ct))
            .Where(x => x.IsActive && activePositions.Contains(x.PositionId) && departments.Any(department => department.Id == x.DepartmentId))
            .Select(x => new DepartmentPositionOption(x.DepartmentId, x.PositionId, x.PositionTitle, x.AuthorizedHeadcount, x.ActiveEmployeeCount)).ToArray();
        var types = (await organization.EmploymentTypesListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new ManpowerOption(x.Id, x.Name)).ToArray();
        var activeStatuses = (await organization.EmploymentStatusesListAsync(ct)).Where(x => x.AllowsAccess).Select(x => x.Id).ToHashSet();
        var employeeScope = departmentId is Guid department ? new EmployeeReadScope(false, null, false, false, [department]) : EmployeeReadScope.Global;
        var employees = (await organization.EmployeesReadAsync(false, false, employeeScope, EmployeeReadScope.None, ct))
            .Where(x => x.CompanyId == actor.CompanyId && !x.IsArchived).Select(x => new ReplacementOption(x.Id,
                $"{x.EmployeeNumber} · {x.FirstName} {x.LastName}", x.DepartmentId, x.PositionId,
                activeStatuses.Contains(x.EmploymentStatusId), x.SeparationDate)).ToArray();
        return new(departments, positions, types, employees, today);
    }
}

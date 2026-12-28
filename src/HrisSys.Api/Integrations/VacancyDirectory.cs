using Organization.Application.Interfaces;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class VacancyDirectory(IManpowerDirectory manpower, IOrganizationRepository organization,
    IApprovalOrganizationDirectory approvalsDirectory, TimeProvider clock) : IVacancyDirectory
{
    public async Task<VacancyDirectoryOptions> OptionsAsync(RecruitmentActor actor, CancellationToken ct)
    {
        var references = await manpower.OptionsAsync(actor, false, ct);
        var employees = await approvalsDirectory.EmploymentsAsync(actor.CompanyId, references.Today, null, ct);
        var locations = await organization.WorkLocationsAsync(ct);
        return new(references.Departments,
            references.Positions.Select(x => new ManpowerPositionChoice(x.DepartmentId, x.PositionId, x.Name)).ToArray(),
            references.EmploymentTypes, employees.Select(x => new ManpowerOption(x.EmployeeId, $"{x.EmployeeNumber} · {x.Name}")).ToArray(),
            locations.Select(x => new ManpowerOption(x.Id, x.Name)).ToArray(), references.Today);
    }

    public async Task<DateOnly> BusinessDateAsync(Guid companyId, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await approvalsDirectory.TimeZoneAsync(companyId, ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }
}

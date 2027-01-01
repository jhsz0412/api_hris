using Approvals.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;

namespace HrisSys.DatabaseSetup;

internal static class ApprovalWorkflowSetup
{
    internal static async Task SeedAsync(OrganizationDbContext organization, ApprovalsDbContext approvals,
        CancellationToken ct = default)
    {
        var companies = await organization.Companies.AsNoTracking().Where(company => company.IsActive)
            .Select(company => new { company.Id, company.TimeZone }).ToArrayAsync(ct);
        var now = DateTime.UtcNow;
        var seeder = new ApprovalWorkflowSeeder(approvals);

        foreach (var company in companies)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
            var employees = await (
                from employee in organization.Employees.AsNoTracking()
                join status in organization.EmploymentStatuses on new { employee.CompanyId, Id = employee.EmploymentStatusId }
                    equals new { status.CompanyId, status.Id }
                where employee.CompanyId == company.Id && !employee.IsArchived && status.AllowsAccess &&
                    employee.CurrentEmploymentStartDate <= date &&
                    (employee.SeparationDate == null || date <= employee.SeparationDate)
                let assignment = organization.EmployeeAssignments
                    .Where(item => item.CompanyId == company.Id && item.EmployeeId == employee.Id && item.IsPrimary &&
                        item.EffectiveFrom <= date && (item.EffectiveTo == null || date <= item.EffectiveTo))
                    .OrderByDescending(item => item.EffectiveFrom)
                    .Select(item => new { item.SupervisorEmployeeId }).FirstOrDefault()
                select new
                {
                    employee.Id,
                    employee.PersonId,
                    employee.EmployeeNumber,
                    SupervisorId = assignment == null ? employee.ReportsToEmployeeId : assignment.SupervisorEmployeeId
                }).ToArrayAsync(ct);

            var eligibleEmployees = employees.ToDictionary(employee => employee.Id);
            var routes = employees.Where(employee => employee.SupervisorId is Guid supervisorId &&
                    eligibleEmployees.TryGetValue(supervisorId, out var supervisor) && employee.PersonId != supervisor.PersonId)
                .GroupBy(employee => employee.SupervisorId!.Value)
                .Select(group => new ApprovalSupervisorRoute(group.Key, eligibleEmployees[group.Key].EmployeeNumber,
                    group.Select(employee => employee.Id).ToArray())).ToArray();

            await seeder.SeedAsync(company.Id, date, now, routes, ct);
        }
    }
}

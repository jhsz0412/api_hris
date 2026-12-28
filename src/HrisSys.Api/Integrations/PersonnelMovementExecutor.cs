using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;

namespace HrisSys.Api.Integrations;

internal sealed class PersonnelMovementExecutor(
    OrganizationDbContext org,
    IdentityDbContext identity,
    EmployeeService employees,
    ICompanyEmploymentService companyEmployments,
    CurrentAccess current,
    IHttpContextAccessor http) : IPersonnelMovementExecutor
{
    public async Task<MovementExecutionResult> ExecuteAsync(EmployeeMovement movement, string movementTypeCode, Guid? actorUserId, CancellationToken ct)
    {
        using var _ = EnterExecutionScope(movement.CompanyId);

        var emp = await org.Employees.IgnoreQueryFilters()
            .SingleOrDefaultAsync(e => e.CompanyId == movement.CompanyId && e.Id == movement.EmployeeId, ct)
            ?? throw new InvalidOperationException("Source employee not found.");
        if (emp.IsArchived || emp.SeparationDate.HasValue)
            throw new InvalidOperationException("Source employee is archived or separated.");

        ValidateExpectedPreviousValues(movement, emp);

        var deptChange = movement.Changes.FirstOrDefault(c => c.AttributeCode == "Department");
        var posChange = movement.Changes.FirstOrDefault(c => c.AttributeCode == "Position");
        var typeChange = movement.Changes.FirstOrDefault(c => c.AttributeCode == "EmploymentType");
        var statusChange = movement.Changes.FirstOrDefault(c => c.AttributeCode == "EmploymentStatus");
        var mgrChange = movement.Changes.FirstOrDefault(c => c.AttributeCode == "ReportsToEmployee");
        var locChange = movement.Changes.FirstOrDefault(c => c.AttributeCode == "WorkLocation");
        var regChange = movement.Changes.FirstOrDefault(c => c.AttributeCode == "RegularizationDate");
        var reason = movement.Reason ?? $"{movementTypeCode} ({movement.MovementNumber})";

        if (movementTypeCode.Equals("CONCURRENT-ASSIGNMENT", StringComparison.OrdinalIgnoreCase))
        {
            await companyEmployments.AddAssignmentAsync(emp.Id, new AdditionalAssignmentRequest
            {
                DepartmentId = deptChange?.NewValueId ?? emp.DepartmentId,
                PositionId = posChange?.NewValueId ?? emp.PositionId,
                EmploymentTypeId = typeChange?.NewValueId ?? emp.EmploymentTypeId,
                SupervisorEmployeeId = mgrChange is not null ? mgrChange.NewValueId : emp.ReportsToEmployeeId,
                EffectiveFrom = movement.EffectiveDate,
                EffectiveTo = movement.EndDate,
                Reason = reason,
                RowVersion = emp.RowVersion
            }, ct);
            return new(null, false, null);
        }

        if (movement.IsCrossCompany)
        {
            var isTransfer = movementTypeCode.Equals("COMPANY-TRANSFER", StringComparison.OrdinalIgnoreCase);
            Guid? sourceEndStatusId = null;
            if (isTransfer)
            {
                sourceEndStatusId = await (
                    from t in org.EmploymentStatusTransitions.IgnoreQueryFilters().AsNoTracking()
                    join s in org.EmploymentStatuses.IgnoreQueryFilters().AsNoTracking() on t.ToStatusId equals s.Id
                    where t.CompanyId == movement.CompanyId && t.FromStatusId == emp.EmploymentStatusId &&
                          s.CompanyId == movement.CompanyId && s.IsActive && !s.AllowsAccess
                    select (Guid?)s.Id).FirstOrDefaultAsync(ct)
                    ?? await org.EmploymentStatuses.IgnoreQueryFilters().AsNoTracking()
                        .Where(s => s.CompanyId == movement.CompanyId && s.IsActive && !s.AllowsAccess)
                        .Select(s => (Guid?)s.Id)
                        .FirstOrDefaultAsync(ct)
                    ?? throw new InvalidOperationException("No ending employment status denying access is configured in the source company.");
            }

            var targetNumber = await BuildTargetEmployeeNumberAsync(movement.TargetCompanyId, emp.EmployeeNumber, movement.MovementNumber, ct);
            var req = new CrossCompanyEmploymentRequest
            {
                TargetCompanyId = movement.TargetCompanyId,
                EmployeeNumber = targetNumber,
                DepartmentId = deptChange?.NewValueId ?? throw new InvalidOperationException("Target department is required."),
                PositionId = posChange?.NewValueId ?? throw new InvalidOperationException("Target position is required."),
                EmploymentTypeId = typeChange?.NewValueId ?? throw new InvalidOperationException("Target employment type is required."),
                EmploymentStatusId = statusChange?.NewValueId ?? throw new InvalidOperationException("Target employment status is required."),
                EffectiveFrom = movement.EffectiveDate,
                SourceEndStatusId = sourceEndStatusId,
                Reason = reason,
                RowVersion = emp.RowVersion
            };

            var created = isTransfer
                ? await companyEmployments.TransferAsync(emp.Id, req, ct)
                : await companyEmployments.AddConcurrentAsync(emp.Id, req, ct);

            if (isTransfer)
            {
                var memberships = await identity.CompanyMemberships
                    .Where(m => m.CompanyId == movement.CompanyId && m.EmployeeId == emp.Id && m.IsActive)
                    .ToListAsync(ct);
                if (memberships.Count > 0)
                {
                    foreach (var m in memberships) m.IsActive = false;
                    await identity.SaveChangesAsync(ct);
                }
            }

            var notes = isTransfer
                ? "Cross-company transfer completed. Review destination company permissions, schedules, leave balances, and employment contracts."
                : "Cross-company secondment established. Review destination company permissions and schedule setup.";
            return new(created.EmployeeId, true, notes);
        }

        // Same-company movement: apply assignment, status, work location, and regularization updates.
        if (deptChange is not null || posChange is not null || typeChange is not null || mgrChange is not null)
        {
            await employees.ChangeAssignmentAsync(emp.Id, new EmployeeAssignmentRequest
            {
                DepartmentId = deptChange?.NewValueId ?? emp.DepartmentId,
                PositionId = posChange?.NewValueId ?? emp.PositionId,
                EmploymentTypeId = typeChange?.NewValueId ?? emp.EmploymentTypeId,
                SupervisorEmployeeId = mgrChange is not null ? mgrChange.NewValueId : emp.ReportsToEmployeeId,
                EffectiveFrom = movement.EffectiveDate,
                Reason = reason,
                PersonnelActionId = movement.Id,
                RowVersion = emp.RowVersion
            }, actorUserId, ct);

            emp = await org.Employees.IgnoreQueryFilters().SingleAsync(e => e.CompanyId == movement.CompanyId && e.Id == movement.EmployeeId, ct);
        }

        if (statusChange?.NewValueId is Guid newStatusId)
        {
            await employees.ChangeEmploymentStatusAsync(emp.Id, new EmploymentStatusChangeRequest
            {
                EmploymentStatusId = newStatusId,
                EffectiveDate = movement.EffectiveDate,
                Reason = reason,
                PersonnelActionId = movement.Id,
                RowVersion = emp.RowVersion
            }, actorUserId, ct);

            emp = await org.Employees.IgnoreQueryFilters().SingleAsync(e => e.CompanyId == movement.CompanyId && e.Id == movement.EmployeeId, ct);
        }

        if (locChange is not null || regChange is not null)
        {
            if (locChange?.NewValueId is Guid newLocId)
            {
                var exists = await org.WorkLocations.IgnoreQueryFilters().AsNoTracking()
                    .AnyAsync(w => w.CompanyId == movement.CompanyId && w.Id == newLocId, ct);
                if (!exists) throw new InvalidOperationException("Target work location no longer exists.");
                emp.WorkLocationId = newLocId;
            }
            if (regChange?.NewValueText is string regText && DateOnly.TryParse(regText, out var regDate))
                emp.RegularizationDate = regDate;
            emp.Validate();
            emp.InvalidateAccess();
            await org.SaveChangesAsync(ct);
        }

        return new(null, false, null);
    }

    private IDisposable EnterExecutionScope(Guid companyId)
    {
        var prevCompany = current.CompanyId;
        var prevSelected = current.SelectedCompanyIds;
        var prevGroupRead = current.GroupRead;
        var prevGroupWrite = current.GroupWrite;
        var prevGrants = current.Grants;

        if (http.HttpContext is null)
        {
            current.CompanyId = companyId;
            current.SelectedCompanyIds = [companyId];
            current.GroupRead = true;
            current.GroupWrite = true;
        }
        if (!current.Grants.Any(g => g.CompanyId == companyId && g.Permission == "employees.private"))
        {
            current.Grants = [.. current.Grants, new Grant("employees.private", ScopeType.Organization, null) { CompanyId = companyId }];
        }
        return new ScopeReset(current, prevCompany, prevSelected, prevGroupRead, prevGroupWrite, prevGrants);
    }

    private sealed class ScopeReset(
        CurrentAccess current,
        Guid? prevCompany,
        Guid[] prevSelected,
        bool prevGroupRead,
        bool prevGroupWrite,
        IReadOnlyList<Grant> prevGrants) : IDisposable
    {
        public void Dispose()
        {
            current.CompanyId = prevCompany;
            current.SelectedCompanyIds = prevSelected;
            current.GroupRead = prevGroupRead;
            current.GroupWrite = prevGroupWrite;
            current.Grants = prevGrants;
        }
    }

    private static void ValidateExpectedPreviousValues(EmployeeMovement movement, Organization.Domain.Entities.Employee emp)
    {
        foreach (var change in movement.Changes)
        {
            switch (change.AttributeCode)
            {
                case "Department" when change.PreviousValueId != emp.DepartmentId:
                    throw new InvalidOperationException("Employee department changed since movement submission.");
                case "Position" when change.PreviousValueId != emp.PositionId:
                    throw new InvalidOperationException("Employee position changed since movement submission.");
                case "EmploymentType" when change.PreviousValueId != emp.EmploymentTypeId:
                    throw new InvalidOperationException("Employee employment type changed since movement submission.");
                case "EmploymentStatus" when change.PreviousValueId != emp.EmploymentStatusId:
                    throw new InvalidOperationException("Employee employment status changed since movement submission.");
                case "ReportsToEmployee" when change.PreviousValueId != emp.ReportsToEmployeeId:
                    throw new InvalidOperationException("Employee supervisor changed since movement submission.");
                case "WorkLocation" when change.PreviousValueId != emp.WorkLocationId:
                    throw new InvalidOperationException("Employee work location changed since movement submission.");
                case "RegularizationDate" when change.PreviousValueText != emp.RegularizationDate?.ToString("yyyy-MM-dd"):
                    throw new InvalidOperationException("Employee regularization date changed since movement submission.");
            }
        }
    }

    private async Task<string> BuildTargetEmployeeNumberAsync(Guid targetCompanyId, string sourceNumber, string movementNumber, CancellationToken ct)
    {
        var candidate = $"{sourceNumber}-{movementNumber}";
        if (candidate.Length > 50) candidate = candidate[..50];
        var normalized = candidate.ToUpperInvariant();
        if (!await org.Employees.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(e => e.CompanyId == targetCompanyId && e.NormalizedEmployeeNumber == normalized, ct))
            return candidate;
        return $"{sourceNumber[..Math.Min(sourceNumber.Length, 15)]}-{Guid.NewGuid().ToString("N")[..8]}";
    }
}

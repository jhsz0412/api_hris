using System.Data;
using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence;

public sealed class CompanyEmploymentService(OrganizationDbContext db, ICompanyContext context, TimeProvider clock) : ICompanyEmploymentService
{
    public async Task<CompanySeparationResponse> SeparateAsync(Guid employeeId, CompanySeparationRequest request, CancellationToken ct)
    {
        var companyId = context.CompanyId ?? throw new UnauthorizedAccessException("Select a company.");
        if (!context.CanManageEmployment(companyId)) throw new UnauthorizedAccessException("Company write access denied.");
        ArgumentNullException.ThrowIfNull(request);
        var reference = request.ExecutionReference?.Trim();
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 100)
            throw new ArgumentException("A valid execution reference is required.");
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 450)
            throw new ArgumentException("A separation reason is required.");
        var zoneId = await db.Companies.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.Id == companyId).Select(c => c.TimeZone).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Company not found.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        if (request.EffectiveDate == default || request.EffectiveDate > today)
            throw new ArgumentException("The separation effective date cannot be in the future.");
        var separationReason = await db.SeparationReasons.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.Id == request.SeparationReasonId)
            .Select(r => r.Name).SingleOrDefaultAsync(ct)
            ?? throw new ArgumentException("Select a separation reason from the current company.");
        var endingCode = separationReason.Trim().ToLowerInvariant() switch
        {
            "resignation" => "RESIGNED",
            "retirement" => "RETIRED",
            "termination or dismissal" => "TERMINATED",
            _ => "SEPARATED"
        };
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        try
        {
            var employee = await db.Employees.IgnoreQueryFilters()
                .SingleOrDefaultAsync(e => e.CompanyId == companyId && e.Id == employeeId, ct)
                ?? throw new KeyNotFoundException("Employment not found.");
            if (employee.IsArchived) throw new InvalidOperationException("Employment is archived.");
            if (request.EffectiveDate < employee.CurrentEmploymentStartDate)
                throw new ArgumentException("The separation effective date must be on or after the employment start date.");
            if (employee.SeparationDate.HasValue)
            {
                if (employee.SeparationDate == request.EffectiveDate &&
                    employee.SeparationReasonId == request.SeparationReasonId)
                    return new(employee.Id, employee.CompanyId, request.EffectiveDate,
                        request.SeparationReasonId, employee.EmploymentStatusId, true, employee.RowVersion);
                throw new InvalidOperationException("Employment already has a conflicting separation.");
            }
            var ending = await (from transition in db.EmploymentStatusTransitions.IgnoreQueryFilters()
                join status in db.EmploymentStatuses.IgnoreQueryFilters() on transition.ToStatusId equals status.Id
                where transition.CompanyId == companyId && transition.FromStatusId == employee.EmploymentStatusId &&
                      status.CompanyId == companyId && status.IsActive && !status.AllowsAccess && status.Code == endingCode
                select status).FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException($"The configured {endingCode} employment status is unavailable or not an allowed transition.");
            if (ending.Id == employee.EmploymentStatusId)
                throw new InvalidOperationException("The employment is already in an ending status.");
            var assignments = await db.EmployeeAssignments.IgnoreQueryFilters()
                .Where(a => a.CompanyId == companyId && a.EmployeeId == employeeId).ToListAsync(ct);
            foreach (var assignment in assignments)
            {
                if (assignment.EffectiveTo is not null || assignment.EffectiveFrom > request.EffectiveDate) continue;
                assignment.Close(request.EffectiveDate);
            }
            var previousStatusId = employee.EmploymentStatusId;
            employee.Separate(request.EffectiveDate, ending.Id, request.SeparationReasonId, reference);
            var historyReason = $"{reason} ({reference})";
            if (historyReason.Length > 500) historyReason = historyReason[..500];
            db.EmployeeEmploymentHistories.Add(History(companyId, employee.Id, previousStatusId, ending.Id,
                request.EffectiveDate, historyReason));
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return new(employee.Id, employee.CompanyId, request.EffectiveDate, request.SeparationReasonId,
                ending.Id, false, employee.RowVersion);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear(); throw;
        }
    }

    public Task<CompanyEmploymentResponse> TransferAsync(Guid employeeId, CrossCompanyEmploymentRequest request, CancellationToken ct) =>
        CreateEmployment(employeeId, request, true, ct);
    public Task<CompanyEmploymentResponse> AddConcurrentAsync(Guid employeeId, CrossCompanyEmploymentRequest request, CancellationToken ct) =>
        CreateEmployment(employeeId, request, false, ct);

    private async Task<CompanyEmploymentResponse> CreateEmployment(Guid employeeId, CrossCompanyEmploymentRequest request, bool transfer, CancellationToken ct)
    {
        var sourceCompany = context.CompanyId ?? throw new UnauthorizedAccessException("Select the source company.");
        if (sourceCompany == request.TargetCompanyId) throw new ArgumentException("Select a different target company.");
        using var authority = db.AuthorizeTransfer(sourceCompany, request.TargetCompanyId);
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        try
        {
            var source = await db.Employees.SingleOrDefaultAsync(e => e.Id == employeeId, ct) ?? throw new KeyNotFoundException("Source employment not found.");
            if (!source.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
            if (source.IsArchived || source.SeparationDate.HasValue) throw new InvalidOperationException("Source employment has ended or is archived.");
            if (request.EffectiveFrom < source.CurrentEmploymentStartDate || transfer && request.EffectiveFrom == source.CurrentEmploymentStartDate || request.EffectiveFrom > DateOnly.FromDateTime(DateTime.UtcNow))
                throw new ArgumentException("Effective date must be within the source employment and cannot be in the future.");
            if (!await db.Companies.IgnoreQueryFilters().AnyAsync(c => c.Id == request.TargetCompanyId && c.IsActive, ct))
                throw new ArgumentException("Target company must be active.");
            await ValidateReferences(request.TargetCompanyId, request.DepartmentId, request.PositionId, request.EmploymentTypeId, ct);
            if (!await db.EmploymentStatuses.IgnoreQueryFilters().AnyAsync(s => s.CompanyId == request.TargetCompanyId && s.Id == request.EmploymentStatusId && s.IsActive && s.AllowsAccess, ct))
                throw new ArgumentException("Target status must be active and allow employment access.");
            var target = new Employee
            {
                CompanyId = request.TargetCompanyId, PersonId = source.PersonId, EmployeeNumber = request.EmployeeNumber,
                FirstName = source.FirstName, MiddleName = source.MiddleName, LastName = source.LastName,
                NameSuffix = source.NameSuffix, PreferredName = source.PreferredName,
                DepartmentId = request.DepartmentId, PositionId = request.PositionId, EmploymentTypeId = request.EmploymentTypeId,
                EmploymentStatusId = request.EmploymentStatusId, OriginalHireDate = source.OriginalHireDate,
                CurrentEmploymentStartDate = request.EffectiveFrom
            };
            target.Validate();
            if (await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.CompanyId == target.CompanyId &&
                (e.NormalizedEmployeeNumber == target.NormalizedEmployeeNumber || e.PersonId == target.PersonId &&
                    (e.SeparationDate == null || e.SeparationDate >= target.CurrentEmploymentStartDate)), ct))
                throw new InvalidOperationException("Target employee number or employment period already exists.");
            if (transfer)
            {
                var ending = await db.EmploymentStatuses.SingleOrDefaultAsync(s => s.Id == request.SourceEndStatusId && s.IsActive && !s.AllowsAccess, ct)
                    ?? throw new ArgumentException("Select a source-company ending status that denies access.");
                if (!await db.EmploymentStatusTransitions.AnyAsync(t => t.FromStatusId == source.EmploymentStatusId && t.ToStatusId == ending.Id, ct))
                    throw new ArgumentException("The source employment status transition is not allowed.");
                var endDate = request.EffectiveFrom.AddDays(-1);
                var assignments = await db.EmployeeAssignments.Where(a => a.EmployeeId == source.Id && (a.EffectiveTo == null || a.EffectiveTo > endDate)).ToListAsync(ct);
                foreach (var assignment in assignments)
                {
                    if (assignment.EffectiveFrom > endDate || assignment.EffectiveTo is not null)
                        throw new InvalidOperationException("Resolve assignments extending beyond the transfer date first.");
                    assignment.Close(endDate);
                }
                db.EmployeeEmploymentHistories.Add(History(source.CompanyId, source.Id, source.EmploymentStatusId, ending.Id, request.EffectiveFrom, request.Reason));
                source.EmploymentStatusId = ending.Id; source.SeparationDate = endDate; source.InvalidateAccess();
            }
            db.Employees.Add(target);
            db.EmployeeAssignments.Add(new EmployeeAssignment
            {
                CompanyId = target.CompanyId, EmployeeId = target.Id, DepartmentId = target.DepartmentId, PositionId = target.PositionId,
                EmploymentTypeId = target.EmploymentTypeId, EffectiveFrom = target.CurrentEmploymentStartDate, Reason = request.Reason,
                ChangedByUserId = db.Actor
            });
            db.EmployeeEmploymentHistories.Add(History(target.CompanyId, target.Id, null, target.EmploymentStatusId, request.EffectiveFrom, request.Reason));
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return new(target.Id, target.CompanyId, target.PersonId, target.EmployeeNumber, target.CurrentEmploymentStartDate, target.SeparationDate, target.RowVersion);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear(); throw;
        }
    }

    public async Task<Guid> AddAssignmentAsync(Guid employeeId, AdditionalAssignmentRequest request, CancellationToken ct)
    {
        var companyId = context.CompanyId ?? throw new UnauthorizedAccessException("Select a company.");
        if (!context.CanManageEmployment(companyId)) throw new UnauthorizedAccessException("Company write access denied.");
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        try
        {
            var employee = await db.Employees.SingleOrDefaultAsync(e => e.Id == employeeId, ct) ?? throw new KeyNotFoundException("Employment not found.");
            if (!employee.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
            if (employee.IsArchived) throw new InvalidOperationException("Employment is archived.");
            await ValidateReferences(companyId, request.DepartmentId, request.PositionId, request.EmploymentTypeId, ct);
            if (request.SupervisorEmployeeId is Guid supervisor && !await db.Employees.AnyAsync(e => e.Id == supervisor && !e.IsArchived && e.SeparationDate == null, ct))
                throw new ArgumentException("Supervisor must be an active company employee.");
            var assignment = new EmployeeAssignment
            {
                CompanyId = companyId, EmployeeId = employeeId, DepartmentId = request.DepartmentId, PositionId = request.PositionId,
                EmploymentTypeId = request.EmploymentTypeId, SupervisorEmployeeId = request.SupervisorEmployeeId,
                EffectiveFrom = request.EffectiveFrom, IsPrimary = false, Reason = request.Reason, ChangedByUserId = db.Actor
            };
            if (request.EffectiveTo.HasValue) assignment.Close(request.EffectiveTo.Value);
            assignment.Validate(); db.EmployeeAssignments.Add(assignment); employee.InvalidateAccess();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return assignment.Id;
        }
        catch { if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); throw; }
    }

    private async Task ValidateReferences(Guid company, Guid department, Guid position, Guid type, CancellationToken ct)
    {
        if (!await db.Departments.IgnoreQueryFilters().AnyAsync(d => d.CompanyId == company && d.Id == department && d.IsActive, ct) ||
            !await db.Positions.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == company && p.Id == position && p.IsActive, ct) ||
            !await db.EmploymentTypes.IgnoreQueryFilters().AnyAsync(t => t.CompanyId == company && t.Id == type && t.IsActive, ct) ||
            !await db.DepartmentPositions.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == company && p.DepartmentId == department && p.PositionId == position && p.IsActive, ct))
            throw new ArgumentException("Select active references and a department-position mapping from the target company.");
    }
    private EmployeeEmploymentHistory History(Guid companyId, Guid employee, Guid? previous, Guid next, DateOnly date, string reason)
    {
        var history = new EmployeeEmploymentHistory { CompanyId = companyId, EmployeeId = employee, PreviousStatusId = previous,
            NewStatusId = next, EffectiveDate = date, Reason = reason, ChangedByUserId = db.Actor };
        history.Validate(); return history;
    }
}

using System.Data;
using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Repositories;

public sealed class OrganizationRepository(OrganizationDbContext db) : IOrganizationRepository
{
    public Task<List<Employee>> EmployeesAsync(bool includeArchived, CancellationToken ct) =>
        db.Employees.AsNoTracking().Where(e => includeArchived || !e.IsArchived).OrderBy(e => e.EmployeeNumber).ToListAsync(ct);

    public Task<Dictionary<Guid, string>> EmploymentTypeNamesAsync(CancellationToken ct) =>
        db.EmploymentTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);

    public Task<Dictionary<Guid, string>> EmploymentStatusNamesAsync(CancellationToken ct) =>
        db.EmploymentStatuses.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);

    public async Task<List<EmployeeResponse>> EmployeesReadAsync(bool includeArchived, bool privateAccess,
        EmployeeReadScope scope, EmployeeReadScope privateScope, CancellationToken ct)
    {
        var query = ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope);
        if (!includeArchived) query = query.Where(e => !e.IsArchived);
        var employees = await query.OrderBy(e => e.EmployeeNumber).ThenBy(e => e.Id).ToListAsync(ct);
        return await DescribeEmployeesAsync(employees, privateAccess, privateScope, ct);
    }

    public async Task<EmployeePageResponse> EmployeeDirectoryAsync(EmployeeDirectoryQuery query, bool privateAccess,
        EmployeeReadScope scope, EmployeeReadScope privateScope, CancellationToken ct)
    {
        var employees = ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope);
        if (query.ArchivedOnly) employees = employees.Where(e => e.IsArchived);
        else if (!query.IncludeArchived) employees = employees.Where(e => !e.IsArchived);
        if (query.DepartmentId is Guid departmentId)
            employees = employees.Where(e => e.DepartmentId == departmentId);
        if (query.PositionId is Guid positionId)
            employees = employees.Where(e => e.PositionId == positionId);
        if (query.EmploymentTypeId is Guid employmentTypeId)
            employees = employees.Where(e => e.EmploymentTypeId == employmentTypeId);
        if (query.EmploymentStatusId is Guid employmentStatusId)
            employees = employees.Where(e => e.EmploymentStatusId == employmentStatusId);
        var terms = query.Search?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        foreach (var term in terms)
        {
            var lower = term.ToLowerInvariant();
            var upper = term.ToUpperInvariant();
            employees = employees.Where(e =>
                e.NormalizedEmployeeNumber.Contains(upper) ||
                e.FirstName.ToLower().Contains(lower) ||
                (e.MiddleName != null && e.MiddleName.ToLower().Contains(lower)) ||
                e.LastName.ToLower().Contains(lower) ||
                (e.NameSuffix != null && e.NameSuffix.ToLower().Contains(lower)) ||
                (e.PreferredName != null && e.PreferredName.ToLower().Contains(lower)) ||
                (e.BiometricsId != null && e.BiometricsId.ToLower().Contains(lower)));
        }

        var total = await employees.CountAsync(ct);
        var page = await employees.OrderBy(e => e.EmployeeNumber).ThenBy(e => e.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        return new EmployeePageResponse((await DescribeEmployeesAsync(page, privateAccess, privateScope, ct)).ToArray(), total);
    }

    public async Task<EmployeeResponse?> GetEmployeeReadAsync(Guid id, bool privateAccess,
        EmployeeReadScope scope, CancellationToken ct)
    {
        var employee = await ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope)
            .SingleOrDefaultAsync(e => e.Id == id, ct);
        return employee is null ? null : (await DescribeEmployeesAsync([employee], privateAccess, ct))[0];
    }

    public async Task<List<EmployeeAssignmentResponse>?> EmployeeAssignmentsReadAsync(Guid employeeId,
        EmployeeReadScope scope, CancellationToken ct)
    {
        var visibleEmployee = ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope)
            .Where(e => e.Id == employeeId);
        if (!await visibleEmployee.AnyAsync(ct)) return null;
        var assignments = await db.EmployeeAssignments.AsNoTracking()
            .Where(a => visibleEmployee.Any(e => e.Id == a.EmployeeId))
            .OrderByDescending(a => a.EffectiveFrom).ThenByDescending(a => a.CreatedAtUtc).ThenBy(a => a.Id)
            .ToListAsync(ct);
        if (assignments.Count == 0) return [];

        var departmentIds = assignments.Select(a => a.DepartmentId).Distinct().ToArray();
        var positionIds = assignments.Select(a => a.PositionId).Distinct().ToArray();
        var typeIds = assignments.Select(a => a.EmploymentTypeId).Distinct().ToArray();
        var supervisorIds = assignments.Where(a => a.SupervisorEmployeeId.HasValue)
            .Select(a => a.SupervisorEmployeeId!.Value).Distinct().ToArray();

        var departmentNames = await db.Departments.AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var positionNames = await db.Positions.AsNoTracking()
            .Where(p => positionIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Title, ct);
        var typeNames = await db.EmploymentTypes.AsNoTracking()
            .Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var supervisorNames = supervisorIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await db.Employees.AsNoTracking().Where(e => supervisorIds.Contains(e.Id))
                .Select(e => new { e.Id, e.FirstName, e.MiddleName, e.LastName, e.NameSuffix }).ToListAsync(ct))
            .ToDictionary(e => e.Id, e => BuildFullName(e.FirstName, e.MiddleName, e.LastName, e.NameSuffix));

        return assignments.Select(a => new EmployeeAssignmentResponse(
            a.Id, a.EmployeeId, a.DepartmentId, departmentNames.GetValueOrDefault(a.DepartmentId),
            a.PositionId, positionNames.GetValueOrDefault(a.PositionId),
            a.SupervisorEmployeeId,
            a.SupervisorEmployeeId is Guid supervisorId ? supervisorNames.GetValueOrDefault(supervisorId) : null,
            a.EmploymentTypeId, typeNames.GetValueOrDefault(a.EmploymentTypeId),
            a.EffectiveFrom, a.EffectiveTo, a.IsCurrent, a.Reason, a.ChangedByUserId,
            a.PersonnelActionId, a.CreatedAtUtc, a.RowVersion, a.IsPrimary)).ToList();
    }

    public async Task<List<EmployeeEmploymentHistoryResponse>?> EmployeeEmploymentHistoryReadAsync(
        Guid employeeId, EmployeeReadScope scope, CancellationToken ct)
    {
        var visibleEmployee = ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope)
            .Where(e => e.Id == employeeId);
        if (!await visibleEmployee.AnyAsync(ct)) return null;
        var history = await db.EmployeeEmploymentHistories.AsNoTracking()
            .Where(h => visibleEmployee.Any(e => e.Id == h.EmployeeId))
            .OrderByDescending(h => h.EffectiveDate).ThenByDescending(h => h.CreatedAtUtc).ThenBy(h => h.Id)
            .ToListAsync(ct);
        if (history.Count == 0) return [];

        var statusIds = history.SelectMany(h => new[] { h.PreviousStatusId, h.NewStatusId })
            .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToArray();
        var statusNames = statusIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.EmploymentStatuses.AsNoTracking().Where(s => statusIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        return history.Select(h => new EmployeeEmploymentHistoryResponse(
            h.Id, h.EmployeeId,
            h.PreviousStatusId,
            h.PreviousStatusId is Guid previousId ? statusNames.GetValueOrDefault(previousId) : null,
            h.NewStatusId, statusNames.GetValueOrDefault(h.NewStatusId),
            h.EffectiveDate, h.Reason, h.ChangedByUserId, h.PersonnelActionId,
            h.CreatedAtUtc, h.RowVersion)).ToList();
    }

    public Task<EmployeeAssignment?> CurrentAssignmentAsync(Guid employeeId, CancellationToken ct) =>
        db.EmployeeAssignments.SingleOrDefaultAsync(a => a.EmployeeId == employeeId && a.IsPrimary && a.EffectiveTo == null, ct);

    public async Task<DateOnly?> LatestEmploymentStatusEffectiveDateAsync(Guid employeeId, CancellationToken ct)
    {
        var dates = await db.EmployeeEmploymentHistories.AsNoTracking()
            .Where(h => h.EmployeeId == employeeId).Select(h => h.EffectiveDate).ToListAsync(ct);
        return dates.Count == 0 ? null : dates.Max();
    }

    public void AddEmployeeAssignment(EmployeeAssignment assignment) => db.EmployeeAssignments.Add(assignment);

    public void AddEmployeeEmploymentHistory(EmployeeEmploymentHistory history) => db.EmployeeEmploymentHistories.Add(history);

    public Guid ResolveWriteCompanyId() => db.ResolveWriteCompanyId();

    public Task<bool> EmployeeNumberExistsAsync(string normalizedEmployeeNumber, Guid? exceptId, CancellationToken ct) =>
        db.Employees.AnyAsync(e => e.NormalizedEmployeeNumber == normalizedEmployeeNumber &&
            (exceptId == null || e.Id != exceptId), ct);

    public Task<bool> EmployeeBiometricsIdExistsAsync(Guid companyId, string biometricsId, Guid? exceptEmployeeId,
        CancellationToken ct) =>
        db.Employees.IgnoreQueryFilters().AnyAsync(e => e.CompanyId == companyId &&
            e.BiometricsId == biometricsId && (exceptEmployeeId == null || e.Id != exceptEmployeeId), ct);

    public Task<bool> BiometricIdAssignedToOtherEmployeeAsync(Guid companyId, string biometricsId, Guid employeeId,
        CancellationToken ct) =>
        db.EmployeeBiometricIdAssignments.IgnoreQueryFilters().AnyAsync(a => a.CompanyId == companyId &&
            a.BiometricsId == biometricsId && a.EmployeeId != employeeId, ct);

    public Task<bool> BiometricIdAssignedToEmployeeAsync(Guid companyId, string biometricsId, Guid employeeId,
        CancellationToken ct) =>
        db.EmployeeBiometricIdAssignments.IgnoreQueryFilters().AnyAsync(a => a.CompanyId == companyId &&
            a.BiometricsId == biometricsId && a.EmployeeId == employeeId, ct);

    public void AddEmployeeBiometricIdAssignment(EmployeeBiometricIdAssignment assignment) =>
        db.EmployeeBiometricIdAssignments.Add(assignment);

    public async Task<Employee> GetAsync(Guid id, CancellationToken ct) =>
        await db.Employees.SingleOrDefaultAsync(e => e.Id == id, ct) ?? throw new KeyNotFoundException();

    public async Task<Employee> GetScopedAsync(Guid id, EmployeeReadScope scope, CancellationToken ct) =>
        await ApplyEmployeeReadScope(db.Employees, scope).SingleOrDefaultAsync(e => e.Id == id, ct)
        ?? throw new KeyNotFoundException();

    public async Task<Guid?> SupervisorAsync(Guid id, CancellationToken ct)
    {
        var supervisor = await db.Employees.Where(e => e.Id == id && !e.IsArchived)
            .Select(e => new { e.ReportsToEmployeeId }).SingleOrDefaultAsync(ct);
        return (supervisor ?? throw new ArgumentException("Unknown or archived supervisor.")).ReportsToEmployeeId;
    }

    public async Task ValidateReferencesAsync(Employee employee, Guid? originalDepartmentId, Guid? originalPositionId,
        Guid? originalEmploymentTypeId, Guid? originalEmploymentStatusId, CancellationToken ct)
    {
        var department = await db.Departments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == employee.DepartmentId, ct)
            ?? throw new ArgumentException("Invalid DepartmentId.");
        var position = await db.Positions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == employee.PositionId, ct)
            ?? throw new ArgumentException("Invalid PositionId.");
        var employmentType = await db.EmploymentTypes.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == employee.EmploymentTypeId, ct)
            ?? throw new ArgumentException("Invalid EmploymentTypeId.");
        var employmentStatus = await db.EmploymentStatuses.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == employee.EmploymentStatusId, ct)
            ?? throw new ArgumentException("Invalid EmploymentStatusId.");
        if (employee.WorkLocationId.HasValue && !await db.WorkLocations.AnyAsync(x => x.Id == employee.WorkLocationId, ct))
            throw new ArgumentException("Invalid WorkLocationId.");
        if (employee.SeparationReasonId.HasValue && !await db.SeparationReasons.AnyAsync(x => x.Id == employee.SeparationReasonId, ct))
            throw new ArgumentException("Invalid SeparationReasonId.");

        // Inactive classifications stay valid on existing records but cannot be selected for
        // new employee records or a changed employment type/status.
        if (originalEmploymentTypeId != employee.EmploymentTypeId && !employmentType.IsActive)
            throw new ArgumentException("Employment type must be active when assigning an employee.");
        if (originalEmploymentStatusId != employee.EmploymentStatusId)
        {
            if (!employmentStatus.IsActive)
                throw new ArgumentException("Employment status must be active when assigning an employee.");
            if (originalEmploymentStatusId is Guid previousStatusId &&
                !await db.EmploymentStatusTransitions.AsNoTracking().AnyAsync(t =>
                    t.FromStatusId == previousStatusId && t.ToStatusId == employee.EmploymentStatusId, ct))
                throw new ArgumentException("The selected employment status is not an allowed transition from the current employment status.");
        }

        // Existing employees keep their historical department/position pair; only new or moved
        // assignments must reference an active department, active position and active assignment.
        var assignmentChanged = originalDepartmentId != employee.DepartmentId || originalPositionId != employee.PositionId;
        if (!assignmentChanged) return;
        if (!department.IsActive)
            throw new ArgumentException("Department must be active when assigning an employee.");
        if (!position.IsActive)
            throw new ArgumentException("Position must be active when assigning an employee.");
        var assignment = await db.DepartmentPositions.AsNoTracking().SingleOrDefaultAsync(x =>
            x.DepartmentId == employee.DepartmentId && x.PositionId == employee.PositionId && x.IsActive, ct)
            ?? throw new ArgumentException("The selected position is not available in the selected department.");
        if (assignment.AuthorizedHeadcount is int limit)
        {
            var currentHeadcount = await (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where e.Id != employee.Id && e.DepartmentId == employee.DepartmentId &&
                    e.PositionId == employee.PositionId && !e.IsArchived && status.AllowsAccess
                select e.Id).CountAsync(ct);
            if (currentHeadcount >= limit)
                throw new ArgumentException("The authorized headcount for this department-position assignment has been reached.");
        }
    }

    public void Add(Employee employee) => db.Employees.Add(employee);

    public async Task<EmployeeResponse> WriteAsync(Func<Task<Employee>> change, CancellationToken ct)
    {
        // Serialize the supervisor walk and write to prevent concurrent assignments creating a cycle.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        Employee employee;
        try
        {
            employee = await change();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve the original failure; disposing the transaction also rolls back.
                }
            }
            db.ChangeTracker.Clear();
            throw;
        }
        return (await DescribeEmployeesAsync([employee], true, ct))[0];
    }

    public async Task<EmployeeProfileResponse?> EmployeeProfileReadAsync(Guid employeeId, bool includeIdentifiers,
        EmployeeReadScope scope, CancellationToken ct)
    {
        var visible = await ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope)
            .Where(e => e.Id == employeeId)
            .Select(e => new { e.Id, e.IsArchived })
            .SingleOrDefaultAsync(ct);
        if (visible is null) return null;

        var personal = await db.EmployeePersonalInformations.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EmployeeId == employeeId, ct);
        var contact = await db.EmployeeContactInformations.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EmployeeId == employeeId, ct);
        var addresses = await db.EmployeeAddresses.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderBy(x => x.AddressType).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var emergencyContacts = await db.EmployeeEmergencyContacts.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderBy(x => x.FullName).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var familyMembers = await db.EmployeeFamilyMembers.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderBy(x => x.Relationship).ThenBy(x => x.FullName).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var identifications = await db.EmployeeGovernmentIdentifications.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderBy(x => x.IdType).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var education = await db.EmployeeEducations.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var workExperiences = await db.EmployeeWorkExperiences.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var eligibilities = await db.EmployeeEligibilities.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderByDescending(x => x.ExaminationDate).ThenBy(x => x.EligibilityType).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var licenses = await db.EmployeeLicenses.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderBy(x => x.ExpirationDate == null).ThenBy(x => x.ExpirationDate)
            .ThenBy(x => x.LicenseName).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var trainings = await db.EmployeeTrainings.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var skills = await db.EmployeeSkills.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderBy(x => x.Category).ThenBy(x => x.SkillName).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var references = await db.EmployeeReferences.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId)
            .OrderBy(x => x.ReferenceName).ThenBy(x => x.Id)
            .ToListAsync(ct);

        return new EmployeeProfileResponse(
            employeeId, visible.IsArchived, !includeIdentifiers,
            personal is null ? null : EmployeePersonalInformationResponse.From(personal),
            contact is null ? null : EmployeeContactInformationResponse.From(contact),
            addresses.Select(EmployeeAddressResponse.From).ToArray(),
            emergencyContacts.Select(EmployeeEmergencyContactResponse.From).ToArray(),
            familyMembers.Select(EmployeeFamilyMemberResponse.From).ToArray(),
            identifications.Select(x => EmployeeGovernmentIdentificationResponse.From(x, includeIdentifiers)).ToArray(),
            education.Select(EmployeeEducationResponse.From).ToArray(),
            workExperiences.Select(EmployeeWorkExperienceResponse.From).ToArray(),
            eligibilities.Select(EmployeeEligibilityResponse.From).ToArray(),
            licenses.Select(EmployeeLicenseResponse.From).ToArray(),
            trainings.Select(EmployeeTrainingResponse.From).ToArray(),
            skills.Select(EmployeeSkillResponse.From).ToArray(),
            references.Select(EmployeeReferenceResponse.From).ToArray());
    }

    public Task<bool> IsInScopeAsync(Guid employeeId, EmployeeReadScope scope, CancellationToken ct) =>
        ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope)
            .AnyAsync(e => e.Id == employeeId, ct);

    public async Task<DateOnly> BusinessDateAsync(Guid employeeId, EmployeeReadScope scope, CancellationToken ct)
    {
        var timeZone = await ApplyEmployeeReadScope(db.Employees.AsNoTracking(), scope)
            .Where(e => e.Id == employeeId)
            .Join(db.Companies.AsNoTracking(), e => e.CompanyId, c => c.Id, (_, company) => company.TimeZone)
            .SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
        var companyTimeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, companyTimeZone));
    }

    public async Task RecordAccessAuditAsync(string entity, string recordKey, string action, string? fields,
        CancellationToken ct)
    {
        db.AuditLogs.Add(new BuildingBlocks.Infrastructure.AuditEntry
        {
            ActorUserId = db.Actor,
            Entity = entity,
            RecordKey = recordKey,
            Action = action,
            Fields = fields
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<EmployeeCompletenessResponse?> EmployeeCompletenessReadAsync(Guid employeeId,
        EmployeeReadScope readScope, EmployeeReadScope privateScope, EmployeeReadScope documentsScope,
        EmployeeReadScope historyScope, CancellationToken ct)
    {
        var employee = await ApplyEmployeeReadScope(db.Employees.AsNoTracking(), readScope)
            .Where(e => e.Id == employeeId)
            .Select(e => new
            {
                e.Id,
                e.EmployeeNumber,
                e.FirstName,
                e.LastName,
                e.DepartmentId,
                e.PositionId,
                e.EmploymentTypeId,
                e.EmploymentStatusId,
                e.OriginalHireDate,
                e.CurrentEmploymentStartDate,
            })
            .SingleOrDefaultAsync(ct);
        if (employee is null) return null;

        var privateAccess = await IsInScopeAsync(employeeId, privateScope, ct);
        var documentsAccess = await IsInScopeAsync(employeeId, documentsScope, ct);
        var historyAccess = await IsInScopeAsync(employeeId, historyScope, ct);

        var sections = new List<EmployeeCompletenessSectionResponse>();
        EmployeeDocumentRequirementComplianceResponse[]? documentRequirements = null;

        // 1. Personal information (requires employees.private within scope)
        if (privateAccess)
        {
            var personalMissing = new List<string>();
            var hasPersonal = await db.EmployeePersonalInformations.AsNoTracking()
                .AnyAsync(x => x.EmployeeId == employeeId && !string.IsNullOrEmpty(x.SexCode), ct);
            if (!hasPersonal) personalMissing.Add("Personal information (birth date and sex)");

            var hasContact = await db.EmployeeContactInformations.AsNoTracking()
                .AnyAsync(x => x.EmployeeId == employeeId &&
                    (!string.IsNullOrEmpty(x.PersonalEmail) ||
                     !string.IsNullOrEmpty(x.MobileNumber) ||
                     !string.IsNullOrEmpty(x.TelephoneNumber)), ct);
            if (!hasContact) personalMissing.Add("Contact information (email or phone)");

            var hasAddress = await db.EmployeeAddresses.AsNoTracking()
                .AnyAsync(x => x.EmployeeId == employeeId, ct);
            if (!hasAddress) personalMissing.Add("At least one address");

            var hasEmergency = await db.EmployeeEmergencyContacts.AsNoTracking()
                .AnyAsync(x => x.EmployeeId == employeeId, ct);
            if (!hasEmergency) personalMissing.Add("Emergency contact");

            var hasGovId = await db.EmployeeGovernmentIdentifications.AsNoTracking()
                .AnyAsync(x => x.EmployeeId == employeeId, ct);
            if (!hasGovId) personalMissing.Add("Government identification");

            const int personalRequired = 5;
            var personalCompleted = personalRequired - personalMissing.Count;
            sections.Add(new EmployeeCompletenessSectionResponse(
                "personal",
                "Personal information",
                personalMissing.Count == 0,
                personalCompleted,
                personalRequired,
                personalMissing.ToArray()));
        }

        // 2. Employment information (always visible with employees.read)
        var employmentMissing = new List<string>();
        var hasMaster = !string.IsNullOrWhiteSpace(employee.EmployeeNumber)
            && !string.IsNullOrWhiteSpace(employee.FirstName)
            && !string.IsNullOrWhiteSpace(employee.LastName)
            && employee.DepartmentId != Guid.Empty
            && employee.PositionId != Guid.Empty
            && employee.EmploymentTypeId != Guid.Empty
            && employee.EmploymentStatusId != Guid.Empty
            && employee.OriginalHireDate != default
            && employee.CurrentEmploymentStartDate != default;
        if (!hasMaster) employmentMissing.Add("Master employment details");

        var hasAssignment = await db.EmployeeAssignments.AsNoTracking()
            .AnyAsync(a => a.EmployeeId == employeeId && a.IsPrimary && a.EffectiveTo == null, ct);
        if (!hasAssignment) employmentMissing.Add("Active assignment record");

        const int employmentRequired = 2;
        var employmentCompleted = employmentRequired - employmentMissing.Count;
        sections.Add(new EmployeeCompletenessSectionResponse(
            "employment",
            "Employment information",
            employmentMissing.Count == 0,
            employmentCompleted,
            employmentRequired,
            employmentMissing.ToArray()));

        // 3. Supporting documents (requires employees.documents.read within scope)
        if (documentsAccess)
        {
            var today = await BusinessDateAsync(employeeId, documentsScope, ct);
            var requiredDocTypes = await db.EmployeeDocumentTypes.AsNoTracking()
                .Where(t => t.IsActive && t.IsRequired &&
                    (!t.RequiredDepartmentId.HasValue || t.RequiredDepartmentId == employee.DepartmentId) &&
                    (!t.RequiredPositionId.HasValue || t.RequiredPositionId == employee.PositionId) &&
                    (!t.RequiredEmploymentTypeId.HasValue || t.RequiredEmploymentTypeId == employee.EmploymentTypeId) &&
                    (!t.RequiredEmploymentStatusId.HasValue || t.RequiredEmploymentStatusId == employee.EmploymentStatusId))
                .OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
                .Select(t => new
                {
                    t.Id,
                    t.Name,
                    t.RequiresExpiration,
                    t.DueWithinDays,
                    t.GracePeriodDays,
                    t.AllowsExemption,
                    t.ExpirationReminderDays
                })
                .ToListAsync(ct);

            var requiredTypeIds = requiredDocTypes.Select(t => t.Id).ToArray();
            var employeeDocuments = await db.EmployeeDocuments.AsNoTracking()
                .Where(d => d.EmployeeId == employeeId && requiredTypeIds.Contains(d.DocumentTypeId))
                .Select(d => new
                {
                    d.DocumentTypeId,
                    d.Status,
                    d.VerificationStatus,
                    d.ExpirationDate,
                    d.UploadedAtUtc
                })
                .ToListAsync(ct);
            var exemptions = await db.EmployeeDocumentRequirementExemptions.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId && x.IsActive &&
                    (!x.ExpiresOn.HasValue || x.ExpiresOn.Value >= today))
                .OrderByDescending(x => x.CreatedAtUtc)
                .ToListAsync(ct);

            var complianceItems = requiredDocTypes.Select(type =>
            {
                var typeDocuments = employeeDocuments.Where(d => d.DocumentTypeId == type.Id &&
                    d.Status == EmployeeDocumentStatus.Active).OrderByDescending(d => d.UploadedAtUtc).ToArray();
                var exemption = type.AllowsExemption
                    ? exemptions.FirstOrDefault(x => x.DocumentTypeId == type.Id)
                    : null;
                var validVerified = typeDocuments.Where(d =>
                        d.VerificationStatus == EmployeeDocumentVerificationStatus.Verified &&
                        (!type.RequiresExpiration || d.ExpirationDate.HasValue) &&
                        (!d.ExpirationDate.HasValue || d.ExpirationDate.Value >= today))
                    .OrderByDescending(d => d.ExpirationDate ?? DateOnly.MaxValue)
                    .FirstOrDefault();
                var pending = typeDocuments.Any(d =>
                    d.VerificationStatus == EmployeeDocumentVerificationStatus.Pending);
                var expired = typeDocuments.Any(d =>
                    d.VerificationStatus == EmployeeDocumentVerificationStatus.Verified &&
                    d.ExpirationDate.HasValue && d.ExpirationDate.Value < today);
                var rejected = typeDocuments.FirstOrDefault(d =>
                    d.VerificationStatus is EmployeeDocumentVerificationStatus.Rejected or
                        EmployeeDocumentVerificationStatus.NeedsCorrection);
                var dueDate = type.DueWithinDays.HasValue
                    ? employee.CurrentEmploymentStartDate.AddDays(type.DueWithinDays.Value)
                    : (DateOnly?)null;
                var graceEndsOn = dueDate?.AddDays(type.GracePeriodDays);
                var status = exemption is not null ? "Exempt" :
                    validVerified is not null
                        ? validVerified.ExpirationDate.HasValue &&
                          validVerified.ExpirationDate.Value <= today.AddDays(type.ExpirationReminderDays)
                            ? "Expiring" : "Compliant"
                    : pending ? "PendingVerification"
                    : expired ? "Expired"
                    : rejected?.VerificationStatus == EmployeeDocumentVerificationStatus.NeedsCorrection
                        ? "NeedsCorrection"
                    : rejected is not null ? "Rejected"
                    : dueDate.HasValue && today < dueDate.Value ? "Upcoming"
                    : graceEndsOn.HasValue && today <= graceEndsOn.Value ? "GracePeriod"
                    : dueDate.HasValue ? "Overdue" : "Missing";
                var currentExemption = exemption;
                return new EmployeeDocumentRequirementComplianceResponse(
                    type.Id,
                    type.Name,
                    status,
                    type.AllowsExemption,
                    dueDate,
                    graceEndsOn,
                    validVerified?.ExpirationDate ?? typeDocuments
                        .Where(d => d.VerificationStatus == EmployeeDocumentVerificationStatus.Verified)
                        .Select(d => d.ExpirationDate)
                        .OrderBy(d => d)
                        .FirstOrDefault(),
                    currentExemption?.Id,
                    currentExemption?.RowVersion);
            }).ToArray();
            var compliant = complianceItems.Count(item =>
                item.Status is "Compliant" or "Expiring" or "Exempt");
            var missing = complianceItems
                .Where(item => item.Status is not ("Compliant" or "Expiring" or "Exempt"))
                .Select(item => $"{item.DocumentTypeName} ({item.Status})")
                .ToArray();
            sections.Add(new EmployeeCompletenessSectionResponse(
                "documents",
                "Supporting documents",
                missing.Length == 0,
                compliant,
                complianceItems.Length,
                missing));
            documentRequirements = complianceItems;
        }

        var totalRequired = sections.Sum(s => s.RequiredCount);
        var totalCompleted = sections.Sum(s => s.CompletedCount);
        var percentage = totalRequired == 0
            ? 100
            : (int)Math.Round(totalCompleted * 100.0 / totalRequired, MidpointRounding.AwayFromZero);

        return new EmployeeCompletenessResponse(
            employeeId, percentage, privateAccess, historyAccess, documentsAccess, sections.ToArray(),
            documentRequirements);
    }

    public Task<EmployeePersonalInformation?> GetPersonalInformationAsync(Guid employeeId, CancellationToken ct) =>
        db.EmployeePersonalInformations.SingleOrDefaultAsync(x => x.EmployeeId == employeeId, ct);

    public Task<EmployeeContactInformation?> GetContactInformationAsync(Guid employeeId, CancellationToken ct) =>
        db.EmployeeContactInformations.SingleOrDefaultAsync(x => x.EmployeeId == employeeId, ct);

    public Task<EmployeeAddress?> GetEmployeeAddressAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeAddresses.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeEmergencyContact?> GetEmployeeEmergencyContactAsync(Guid employeeId, Guid id,
        CancellationToken ct) =>
        db.EmployeeEmergencyContacts.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeFamilyMember?> GetEmployeeFamilyMemberAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeFamilyMembers.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeGovernmentIdentification?> GetEmployeeGovernmentIdentificationAsync(Guid employeeId, Guid id,
        CancellationToken ct) =>
        db.EmployeeGovernmentIdentifications.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<bool> EmployeeAddressTypeExistsAsync(Guid employeeId, string addressType, Guid? exceptId,
        CancellationToken ct) =>
        db.EmployeeAddresses.AnyAsync(x => x.EmployeeId == employeeId && x.AddressType == addressType &&
            (exceptId == null || x.Id != exceptId), ct);

    public Task<bool> EmployeeSpouseExistsAsync(Guid employeeId, Guid? exceptId, CancellationToken ct) =>
        db.EmployeeFamilyMembers.AnyAsync(x => x.EmployeeId == employeeId && x.Relationship == "Spouse" &&
            (exceptId == null || x.Id != exceptId), ct);

    public Task<bool> EmployeeGovernmentIdentificationExistsAsync(Guid employeeId, string idType, string number,
        Guid? exceptId, CancellationToken ct) =>
        db.EmployeeGovernmentIdentifications.AnyAsync(x => x.EmployeeId == employeeId && x.IdType == idType &&
            (idType == "Other" ? x.Number == number : true) &&
            (exceptId == null || x.Id != exceptId), ct);

    public Task<EmployeeEducation?> GetEmployeeEducationAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeEducations.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeWorkExperience?> GetEmployeeWorkExperienceAsync(Guid employeeId, Guid id,
        CancellationToken ct) =>
        db.EmployeeWorkExperiences.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeEligibility?> GetEmployeeEligibilityAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeEligibilities.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeLicense?> GetEmployeeLicenseAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeLicenses.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeTraining?> GetEmployeeTrainingAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeTrainings.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeSkill?> GetEmployeeSkillAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeSkills.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<EmployeeReference?> GetEmployeeReferenceAsync(Guid employeeId, Guid id, CancellationToken ct) =>
        db.EmployeeReferences.SingleOrDefaultAsync(x => x.EmployeeId == employeeId && x.Id == id, ct);

    public Task<bool> EmployeeLicenseNumberExistsAsync(Guid employeeId, string licenseNumber, Guid? exceptId,
        CancellationToken ct) =>
        db.EmployeeLicenses.AnyAsync(x => x.EmployeeId == employeeId && x.LicenseNumber == licenseNumber &&
            (exceptId == null || x.Id != exceptId), ct);

    public Task<bool> EmployeeSkillNameExistsAsync(Guid employeeId, string skillName, Guid? exceptId,
        CancellationToken ct) =>
        db.EmployeeSkills.AnyAsync(x => x.EmployeeId == employeeId && x.SkillName == skillName &&
            (exceptId == null || x.Id != exceptId), ct);

    public void AddPersonalInformation(EmployeePersonalInformation information) =>
        db.EmployeePersonalInformations.Add(information);

    public void AddContactInformation(EmployeeContactInformation information) =>
        db.EmployeeContactInformations.Add(information);

    public void AddEmployeeAddress(EmployeeAddress address) => db.EmployeeAddresses.Add(address);

    public void AddEmployeeEmergencyContact(EmployeeEmergencyContact contact) =>
        db.EmployeeEmergencyContacts.Add(contact);

    public void AddEmployeeFamilyMember(EmployeeFamilyMember member) => db.EmployeeFamilyMembers.Add(member);

    public void AddEmployeeGovernmentIdentification(EmployeeGovernmentIdentification identification) =>
        db.EmployeeGovernmentIdentifications.Add(identification);

    public void AddEmployeeEducation(EmployeeEducation education) => db.EmployeeEducations.Add(education);

    public void AddEmployeeWorkExperience(EmployeeWorkExperience experience) =>
        db.EmployeeWorkExperiences.Add(experience);

    public void AddEmployeeEligibility(EmployeeEligibility eligibility) => db.EmployeeEligibilities.Add(eligibility);

    public void AddEmployeeLicense(EmployeeLicense license) => db.EmployeeLicenses.Add(license);

    public void AddEmployeeTraining(EmployeeTraining training) => db.EmployeeTrainings.Add(training);

    public void AddEmployeeSkill(EmployeeSkill skill) => db.EmployeeSkills.Add(skill);

    public void AddEmployeeReference(EmployeeReference reference) => db.EmployeeReferences.Add(reference);

    public void RemoveEmployeeAddress(EmployeeAddress address) => db.EmployeeAddresses.Remove(address);

    public void RemoveEmployeeEmergencyContact(EmployeeEmergencyContact contact) =>
        db.EmployeeEmergencyContacts.Remove(contact);

    public void RemoveEmployeeFamilyMember(EmployeeFamilyMember member) => db.EmployeeFamilyMembers.Remove(member);

    public void RemoveEmployeeGovernmentIdentification(EmployeeGovernmentIdentification identification) =>
        db.EmployeeGovernmentIdentifications.Remove(identification);

    public void RemoveEmployeeEducation(EmployeeEducation education) => db.EmployeeEducations.Remove(education);

    public void RemoveEmployeeWorkExperience(EmployeeWorkExperience experience) =>
        db.EmployeeWorkExperiences.Remove(experience);

    public void RemoveEmployeeEligibility(EmployeeEligibility eligibility) => db.EmployeeEligibilities.Remove(eligibility);

    public void RemoveEmployeeLicense(EmployeeLicense license) => db.EmployeeLicenses.Remove(license);

    public void RemoveEmployeeTraining(EmployeeTraining training) => db.EmployeeTrainings.Remove(training);

    public void RemoveEmployeeSkill(EmployeeSkill skill) => db.EmployeeSkills.Remove(skill);

    public void RemoveEmployeeReference(EmployeeReference reference) => db.EmployeeReferences.Remove(reference);

    public async Task<EmployeeProfileResponse> WriteProfileAsync(Func<Task<Employee>> change, bool includeIdentifiers,
        CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        Employee employee;
        try
        {
            employee = await change();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve the original failure; disposing the transaction also rolls back.
                }
            }
            db.ChangeTracker.Clear();
            throw;
        }
        return await EmployeeProfileReadAsync(employee.Id, includeIdentifiers, EmployeeReadScope.Global, ct)
            ?? throw new KeyNotFoundException();
    }

    internal static IQueryable<Employee> ApplyEmployeeReadScope(IQueryable<Employee> query, EmployeeReadScope scope)
    {
        if (scope.HasGlobalAccess) return query;
        var ownEmployeeIds = scope.OwnEmployeeIds.ToArray();
        var teamEmployeeIds = scope.TeamEmployeeIds.ToArray();
        var departmentIds = scope.DepartmentIds.Distinct().ToArray();
        if (ownEmployeeIds.Length == 0 && teamEmployeeIds.Length == 0)
            return departmentIds.Length == 0
                ? query.Where(_ => false)
                : query.Where(e => departmentIds.Contains(e.DepartmentId));
        if (departmentIds.Length == 0 && ownEmployeeIds.Length == 0 && teamEmployeeIds.Length == 0) return query.Where(_ => false);
        return query.Where(e =>
            ownEmployeeIds.Contains(e.Id) ||
            teamEmployeeIds.Contains(e.Id) ||
            (e.ReportsToEmployeeId != null && teamEmployeeIds.Contains(e.ReportsToEmployeeId.Value)) ||
            (departmentIds.Length > 0 && departmentIds.Contains(e.DepartmentId)));
    }

    private async Task<List<EmployeeResponse>> DescribeEmployeesAsync(
        IReadOnlyCollection<Employee> employees, bool privateAccess, CancellationToken ct) =>
        await DescribeEmployeesAsync(employees, privateAccess, EmployeeReadScope.Global, ct);

    private async Task<List<EmployeeResponse>> DescribeEmployeesAsync(
        IReadOnlyCollection<Employee> employees, bool privateAccess, EmployeeReadScope privateScope, CancellationToken ct)
    {
        if (employees.Count == 0) return [];
        var privateIds = await PrivateEmployeeIdsAsync(employees, privateAccess, privateScope, ct);
        var departmentIds = employees.Select(e => e.DepartmentId).Distinct().ToArray();
        var positionIds = employees.Select(e => e.PositionId).Distinct().ToArray();
        var typeIds = employees.Select(e => e.EmploymentTypeId).Distinct().ToArray();
        var statusIds = employees.Select(e => e.EmploymentStatusId).Distinct().ToArray();
        var supervisorIds = employees.Where(e => e.ReportsToEmployeeId.HasValue)
            .Select(e => e.ReportsToEmployeeId!.Value).Distinct().ToArray();
        var locationIds = employees.Where(e => e.WorkLocationId.HasValue)
            .Select(e => e.WorkLocationId!.Value).Distinct().ToArray();
        var reasonIds = employees.Where(e => e.SeparationReasonId.HasValue)
            .Select(e => e.SeparationReasonId!.Value).Distinct().ToArray();

        var departmentNames = await db.Departments.AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var positionNames = await db.Positions.AsNoTracking()
            .Where(p => positionIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Title, ct);
        var typeNames = await db.EmploymentTypes.AsNoTracking()
            .Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var statusNames = await db.EmploymentStatuses.AsNoTracking()
            .Where(s => statusIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var supervisorNames = supervisorIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await db.Employees.AsNoTracking().Where(e => supervisorIds.Contains(e.Id))
                .Select(e => new { e.Id, e.FirstName, e.MiddleName, e.LastName, e.NameSuffix }).ToListAsync(ct))
            .ToDictionary(e => e.Id, e => BuildFullName(e.FirstName, e.MiddleName, e.LastName, e.NameSuffix));
        var locationNames = locationIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.WorkLocations.AsNoTracking().Where(x => locationIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var reasonNames = reasonIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.SeparationReasons.AsNoTracking().Where(x => reasonIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.Name, ct);

        return employees.Select(e => EmployeeResponse.From(e, privateIds.Contains(e.Id),
            typeNames.GetValueOrDefault(e.EmploymentTypeId),
            statusNames.GetValueOrDefault(e.EmploymentStatusId),
            departmentNames.GetValueOrDefault(e.DepartmentId),
            positionNames.GetValueOrDefault(e.PositionId),
            e.ReportsToEmployeeId is Guid supervisorId ? supervisorNames.GetValueOrDefault(supervisorId) : null,
            e.WorkLocationId is Guid locationId ? locationNames.GetValueOrDefault(locationId) : null,
            e.SeparationReasonId is Guid reasonId ? reasonNames.GetValueOrDefault(reasonId) : null)).ToList();
    }

    private async Task<HashSet<Guid>> PrivateEmployeeIdsAsync(IReadOnlyCollection<Employee> employees,
        bool privateAccess, EmployeeReadScope privateScope, CancellationToken ct)
    {
        var ids = employees.Select(e => e.Id).ToArray();
        if (!privateAccess) return [];
        if (privateScope.HasGlobalAccess) return ids.ToHashSet();
        var scopedIds = await ApplyEmployeeReadScope(
                db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)), privateScope)
            .Select(e => e.Id).ToListAsync(ct);
        return scopedIds.ToHashSet();
    }

    private static string BuildFullName(string first, string? middle, string last, string? suffix) =>
        string.Join(" ", new[] { first, middle, last, suffix }.Where(part => !string.IsNullOrWhiteSpace(part)));

    public async Task<List<DepartmentResponse>> DepartmentsAsync(CancellationToken ct)
    {
        var departments = await db.Departments.AsNoTracking()
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Name).ToListAsync(ct);
        return await DescribeDepartmentsAsync(departments, ct);
    }

    public async Task<DepartmentResponse> GetDepartmentAsync(Guid id, CancellationToken ct)
    {
        var department = await db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribeDepartmentsAsync([department], ct))[0];
    }

    public async Task<Department> GetDepartmentEntityAsync(Guid id, CancellationToken ct) =>
        await db.Departments.SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<Department?> FindDepartmentAsync(Guid id, CancellationToken ct) =>
        db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct);

    public Task<List<Department>> DepartmentHierarchyAsync(CancellationToken ct) =>
        db.Departments.AsNoTracking().ToListAsync(ct);

    public Task<bool> DepartmentCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.Departments.AnyAsync(d => d.NormalizedCode == normalizedCode && (exceptId == null || d.Id != exceptId), ct);

    public Task<bool> DepartmentNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct) =>
        db.Departments.AnyAsync(d => d.Name.ToUpper() == normalizedName && (exceptId == null || d.Id != exceptId), ct);

    public Task<bool> IsEligibleDepartmentHeadAsync(Guid employeeId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where e.Id == employeeId && !e.IsArchived && status.AllowsAccess &&
                    e.CurrentEmploymentStartDate <= today && (e.SeparationDate == null || e.SeparationDate > today)
                select e.Id).AnyAsync(ct);
    }

    public async Task<DepartmentUsage> DepartmentUsageAsync(Guid departmentId, CancellationToken ct)
    {
        var hasChildren = await db.Departments.AnyAsync(d => d.ParentDepartmentId == departmentId, ct);
        var hasActiveChildren = hasChildren &&
            await db.Departments.AnyAsync(d => d.ParentDepartmentId == departmentId && d.IsActive, ct);
        var hasAssignments = await db.DepartmentPositions.AnyAsync(a => a.DepartmentId == departmentId, ct);
        var hasActiveAssignments = hasAssignments &&
            await db.DepartmentPositions.AnyAsync(a => a.DepartmentId == departmentId && a.IsActive, ct);
        var hasAnyEmployees = await db.Employees.AnyAsync(e => e.DepartmentId == departmentId, ct);
        var hasActiveEmployees = await (from e in db.Employees.AsNoTracking()
            join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
            where e.DepartmentId == departmentId && !e.IsArchived && status.AllowsAccess
            select e.Id).AnyAsync(ct);
        return new DepartmentUsage(hasChildren, hasActiveChildren, hasAnyEmployees, hasActiveEmployees,
            hasAssignments, hasActiveAssignments);
    }

    public async Task<DepartmentResponse> WriteDepartmentAsync(Func<Task<Department>> change, CancellationToken ct)
    {
        // Serialize hierarchy validation and write to prevent concurrent moves creating a cycle.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var department = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribeDepartmentsAsync([department], ct))[0];
    }

    public void AddDepartment(Department department) => db.Departments.Add(department);

    public async Task DeleteDepartmentAsync(Department department, CancellationToken ct)
    {
        db.Departments.Remove(department);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Department still has dependent records.");
        }
    }

    private async Task<List<DepartmentResponse>> DescribeDepartmentsAsync(
        IReadOnlyCollection<Department> departments, CancellationToken ct)
    {
        var ids = departments.Select(d => d.Id).ToArray();
        var parentIds = departments.Where(d => d.ParentDepartmentId.HasValue)
            .Select(d => d.ParentDepartmentId!.Value).Distinct().ToArray();
        var parentNames = parentIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.Departments.AsNoTracking().Where(d => parentIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var headIds = departments.Where(d => d.DepartmentHeadEmployeeId.HasValue)
            .Select(d => d.DepartmentHeadEmployeeId!.Value).Distinct().ToArray();
        var headNames = headIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.Employees.AsNoTracking().Where(e => headIds.Contains(e.Id))
                .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName })
                .ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var employeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Employees.AsNoTracking().Where(e => !e.IsArchived && ids.Contains(e.DepartmentId))
                .GroupBy(e => e.DepartmentId).Select(g => new { DepartmentId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.DepartmentId, x => x.Count, ct);
        var childCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Departments.AsNoTracking()
                .Where(d => d.ParentDepartmentId.HasValue && ids.Contains(d.ParentDepartmentId.Value))
                .GroupBy(d => d.ParentDepartmentId!.Value).Select(g => new { DepartmentId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.DepartmentId, x => x.Count, ct);

        return departments.Select(d => new DepartmentResponse(
            d.Id, d.Code, d.Name, d.Description,
            d.ParentDepartmentId,
            d.ParentDepartmentId.HasValue ? parentNames.GetValueOrDefault(d.ParentDepartmentId.Value) : null,
            d.DepartmentHeadEmployeeId,
            d.DepartmentHeadEmployeeId.HasValue ? headNames.GetValueOrDefault(d.DepartmentHeadEmployeeId.Value) : null,
            d.IsActive, d.SortOrder,
            employeeCounts.GetValueOrDefault(d.Id), childCounts.GetValueOrDefault(d.Id),
            d.CreatedAtUtc, d.UpdatedAtUtc, d.RowVersion)).ToList();
    }

    public async Task<List<PositionResponse>> PositionsListAsync(CancellationToken ct)
    {
        var positions = await db.Positions.AsNoTracking()
            .OrderBy(p => p.Title).ThenBy(p => p.Code).ToListAsync(ct);
        return await DescribePositionsAsync(positions, ct);
    }

    public async Task<PositionResponse> GetPositionAsync(Guid id, CancellationToken ct)
    {
        var position = await db.Positions.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribePositionsAsync([position], ct))[0];
    }

    public async Task<Position> GetPositionEntityAsync(Guid id, CancellationToken ct) =>
        await db.Positions.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<Position?> FindPositionAsync(Guid id, CancellationToken ct) =>
        db.Positions.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> PositionCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.Positions.AnyAsync(p => p.NormalizedCode == normalizedCode && (exceptId == null || p.Id != exceptId), ct);

    public Task<bool> PositionTitleExistsAsync(string normalizedTitle, Guid? exceptId, CancellationToken ct) =>
        db.Positions.AnyAsync(p => p.Title.ToUpper() == normalizedTitle && (exceptId == null || p.Id != exceptId), ct);

    public async Task<PositionUsage> PositionUsageAsync(Guid positionId, CancellationToken ct)
    {
        var hasAssignments = await db.DepartmentPositions.AnyAsync(a => a.PositionId == positionId, ct);
        var hasActiveAssignments = hasAssignments &&
            await db.DepartmentPositions.AnyAsync(a => a.PositionId == positionId && a.IsActive, ct);
        var hasAnyEmployees = await db.Employees.AnyAsync(e => e.PositionId == positionId, ct);
        var hasActiveEmployees = await (from e in db.Employees.AsNoTracking()
            join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
            where e.PositionId == positionId && !e.IsArchived && status.AllowsAccess
            select e.Id).AnyAsync(ct);
        return new PositionUsage(hasAssignments, hasActiveAssignments, hasAnyEmployees, hasActiveEmployees);
    }

    public async Task<PositionResponse> WritePositionAsync(Func<Task<Position>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var position = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribePositionsAsync([position], ct))[0];
    }

    public void AddPosition(Position position) => db.Positions.Add(position);

    public async Task DeletePositionAsync(Position position, CancellationToken ct)
    {
        db.Positions.Remove(position);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Position still has dependent records.");
        }
    }

    private async Task<List<PositionResponse>> DescribePositionsAsync(
        IReadOnlyCollection<Position> positions, CancellationToken ct)
    {
        var ids = positions.Select(p => p.Id).ToArray();
        var assignmentCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.DepartmentPositions.AsNoTracking().Where(a => ids.Contains(a.PositionId))
                .GroupBy(a => a.PositionId).Select(g => new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);
        var activeAssignmentCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.DepartmentPositions.AsNoTracking().Where(a => a.IsActive && ids.Contains(a.PositionId))
                .GroupBy(a => a.PositionId).Select(g => new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);
        var employeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Employees.AsNoTracking().Where(e => !e.IsArchived && ids.Contains(e.PositionId))
                .GroupBy(e => e.PositionId).Select(g => new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);
        var activeEmployeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await (from e in db.Employees.AsNoTracking()
                   join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                   where !e.IsArchived && status.AllowsAccess && ids.Contains(e.PositionId)
                   group e by e.PositionId into g
                   select new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);

        return positions.Select(p => new PositionResponse(
            p.Id, p.Code, p.Title, p.Description, p.JobLevel, p.JobClassification, p.IsActive,
            activeAssignmentCounts.GetValueOrDefault(p.Id),
            assignmentCounts.GetValueOrDefault(p.Id),
            activeEmployeeCounts.GetValueOrDefault(p.Id),
            employeeCounts.GetValueOrDefault(p.Id),
            p.CreatedAtUtc, p.UpdatedAtUtc, p.RowVersion)).ToList();
    }

    public async Task<List<DepartmentPositionResponse>> DepartmentPositionsAsync(
        Guid? departmentId, Guid? positionId, CancellationToken ct)
    {
        var query = db.DepartmentPositions.AsNoTracking();
        if (departmentId.HasValue) query = query.Where(a => a.DepartmentId == departmentId.Value);
        if (positionId.HasValue) query = query.Where(a => a.PositionId == positionId.Value);
        var assignments = await query.ToListAsync(ct);
        var described = await DescribeDepartmentPositionsAsync(assignments, ct);
        return described.OrderBy(a => a.DepartmentName).ThenBy(a => a.PositionTitle).ToList();
    }

    public async Task<DepartmentPositionResponse> GetDepartmentPositionAsync(Guid id, CancellationToken ct)
    {
        var assignment = await db.DepartmentPositions.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribeDepartmentPositionsAsync([assignment], ct))[0];
    }

    public async Task<DepartmentPosition> GetDepartmentPositionEntityAsync(Guid id, CancellationToken ct) =>
        await db.DepartmentPositions.SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<bool> DepartmentPositionExistsAsync(Guid departmentId, Guid positionId, Guid? exceptId, CancellationToken ct) =>
        db.DepartmentPositions.AnyAsync(a =>
            a.DepartmentId == departmentId && a.PositionId == positionId && (exceptId == null || a.Id != exceptId), ct);

    public async Task<DepartmentPositionUsage> DepartmentPositionUsageAsync(Guid departmentId, Guid positionId, CancellationToken ct)
    {
        var hasAnyEmployees = await db.Employees.AnyAsync(e => e.DepartmentId == departmentId && e.PositionId == positionId, ct);
        var hasActiveEmployees = await (from e in db.Employees.AsNoTracking()
            join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
            where e.DepartmentId == departmentId && e.PositionId == positionId && !e.IsArchived && status.AllowsAccess
            select e.Id).AnyAsync(ct);
        return new DepartmentPositionUsage(hasAnyEmployees, hasActiveEmployees);
    }

    public async Task<DepartmentPositionResponse> WriteDepartmentPositionAsync(
        Func<Task<DepartmentPosition>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var assignment = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribeDepartmentPositionsAsync([assignment], ct))[0];
    }

    public void AddDepartmentPosition(DepartmentPosition assignment) => db.DepartmentPositions.Add(assignment);

    public async Task DeleteDepartmentPositionAsync(DepartmentPosition assignment, CancellationToken ct)
    {
        db.DepartmentPositions.Remove(assignment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Department-position assignment still has dependent records.");
        }
    }

    private async Task<List<DepartmentPositionResponse>> DescribeDepartmentPositionsAsync(
        IReadOnlyCollection<DepartmentPosition> assignments, CancellationToken ct)
    {
        var departmentIds = assignments.Select(a => a.DepartmentId).Distinct().ToArray();
        var positionIds = assignments.Select(a => a.PositionId).Distinct().ToArray();
        var departments = departmentIds.Length == 0 ? new Dictionary<Guid, Department>() :
            await db.Departments.AsNoTracking().Where(d => departmentIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, ct);
        var positions = positionIds.Length == 0 ? new Dictionary<Guid, Position>() :
            await db.Positions.AsNoTracking().Where(p => positionIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, ct);

        var totalCounts = new Dictionary<(Guid, Guid), int>();
        var activeCounts = new Dictionary<(Guid, Guid), int>();
        if (departmentIds.Length > 0 && positionIds.Length > 0)
        {
            var totals = await db.Employees.AsNoTracking()
                .Where(e => departmentIds.Contains(e.DepartmentId) && positionIds.Contains(e.PositionId))
                .GroupBy(e => new { e.DepartmentId, e.PositionId })
                .Select(g => new { g.Key.DepartmentId, g.Key.PositionId, Count = g.Count() })
                .ToListAsync(ct);
            foreach (var row in totals) totalCounts[(row.DepartmentId, row.PositionId)] = row.Count;

            var actives = await (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where !e.IsArchived && status.AllowsAccess &&
                    departmentIds.Contains(e.DepartmentId) && positionIds.Contains(e.PositionId)
                group e by new { e.DepartmentId, e.PositionId } into g
                select new { g.Key.DepartmentId, g.Key.PositionId, Count = g.Count() }).ToListAsync(ct);
            foreach (var row in actives) activeCounts[(row.DepartmentId, row.PositionId)] = row.Count;
        }

        return assignments.Select(a =>
        {
            var department = departments.GetValueOrDefault(a.DepartmentId);
            var position = positions.GetValueOrDefault(a.PositionId);
            return new DepartmentPositionResponse(
                a.Id, a.DepartmentId, department?.Code ?? string.Empty, department?.Name ?? string.Empty,
                a.PositionId, position?.Code ?? string.Empty, position?.Title ?? string.Empty,
                a.AuthorizedHeadcount, a.IsActive,
                activeCounts.GetValueOrDefault((a.DepartmentId, a.PositionId)),
                totalCounts.GetValueOrDefault((a.DepartmentId, a.PositionId)),
                a.CreatedAtUtc, a.UpdatedAtUtc, a.RowVersion);
        }).ToList();
    }

    public async Task<List<EmploymentTypeResponse>> EmploymentTypesListAsync(CancellationToken ct)
    {
        var types = await db.EmploymentTypes.AsNoTracking()
            .OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        return await DescribeEmploymentTypesAsync(types, ct);
    }

    public async Task<EmploymentTypeResponse> GetEmploymentTypeAsync(Guid id, CancellationToken ct)
    {
        var type = await db.EmploymentTypes.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribeEmploymentTypesAsync([type], ct))[0];
    }

    public async Task<EmploymentType> GetEmploymentTypeEntityAsync(Guid id, CancellationToken ct) =>
        await db.EmploymentTypes.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<bool> EmploymentTypeCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.EmploymentTypes.AnyAsync(t => t.NormalizedCode == normalizedCode && (exceptId == null || t.Id != exceptId), ct);

    public Task<bool> EmploymentTypeNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct) =>
        db.EmploymentTypes.AnyAsync(t => t.Name.ToUpper() == normalizedName && (exceptId == null || t.Id != exceptId), ct);

    public Task<bool> EmploymentTypeReferencedAsync(Guid id, CancellationToken ct) =>
        db.Employees.AnyAsync(e => e.EmploymentTypeId == id, ct);

    public Task<int> EmploymentTypeActiveEmployeeCountAsync(Guid id, CancellationToken ct) =>
        (from e in db.Employees.AsNoTracking()
         join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
         where e.EmploymentTypeId == id && !e.IsArchived && status.AllowsAccess
         select e.Id).CountAsync(ct);

    public async Task<EmploymentTypeResponse> WriteEmploymentTypeAsync(Func<Task<EmploymentType>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var employmentType = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribeEmploymentTypesAsync([employmentType], ct))[0];
    }

    public void AddEmploymentType(EmploymentType employmentType) => db.EmploymentTypes.Add(employmentType);

    public async Task DeleteEmploymentTypeAsync(EmploymentType employmentType, CancellationToken ct)
    {
        db.EmploymentTypes.Remove(employmentType);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Employment type still has dependent records.");
        }
    }

    private async Task<List<EmploymentTypeResponse>> DescribeEmploymentTypesAsync(
        IReadOnlyCollection<EmploymentType> types, CancellationToken ct)
    {
        var ids = types.Select(t => t.Id).ToArray();
        var employeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Employees.AsNoTracking().Where(e => !e.IsArchived && ids.Contains(e.EmploymentTypeId))
                .GroupBy(e => e.EmploymentTypeId).Select(g => new { EmploymentTypeId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.EmploymentTypeId, x => x.Count, ct);
        var activeEmployeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await (from e in db.Employees.AsNoTracking()
                   join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                   where !e.IsArchived && status.AllowsAccess && ids.Contains(e.EmploymentTypeId)
                   group e by e.EmploymentTypeId into g
                   select new { EmploymentTypeId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.EmploymentTypeId, x => x.Count, ct);

        return types.Select(t => new EmploymentTypeResponse(
            t.Id, t.Code, t.Name, t.Description, t.IsActive, t.SortOrder,
            activeEmployeeCounts.GetValueOrDefault(t.Id),
            employeeCounts.GetValueOrDefault(t.Id),
            t.CreatedAtUtc, t.UpdatedAtUtc, t.RowVersion)).ToList();
    }


    public async Task<List<EmploymentStatusResponse>> EmploymentStatusesListAsync(CancellationToken ct)
    {
        var statuses = await db.EmploymentStatuses.AsNoTracking()
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(ct);
        return await DescribeEmploymentStatusesAsync(statuses, ct);
    }

    public async Task<EmploymentStatusResponse> GetEmploymentStatusAsync(Guid id, CancellationToken ct)
    {
        var status = await db.EmploymentStatuses.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribeEmploymentStatusesAsync([status], ct))[0];
    }

    public async Task<EmploymentStatus> GetEmploymentStatusEntityAsync(Guid id, CancellationToken ct) =>
        await db.EmploymentStatuses.SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<bool> EmploymentStatusCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.EmploymentStatuses.AnyAsync(s => s.NormalizedCode == normalizedCode && (exceptId == null || s.Id != exceptId), ct);

    public Task<bool> EmploymentStatusNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct) =>
        db.EmploymentStatuses.AnyAsync(s => s.Name.ToUpper() == normalizedName && (exceptId == null || s.Id != exceptId), ct);

    public Task<bool> EmploymentStatusReferencedAsync(Guid id, CancellationToken ct) =>
        db.Employees.AnyAsync(e => e.EmploymentStatusId == id, ct);

    public Task<int> EmploymentStatusActiveEmployeeCountAsync(Guid id, CancellationToken ct) =>
        (from e in db.Employees.AsNoTracking()
         join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
         where e.EmploymentStatusId == id && !e.IsArchived && status.AllowsAccess
         select e.Id).CountAsync(ct);

    public async Task<HashSet<Guid>> EmploymentStatusIdsAsync(CancellationToken ct) =>
        (await db.EmploymentStatuses.AsNoTracking().Select(s => s.Id).ToListAsync(ct)).ToHashSet();

    public async Task SyncEmploymentStatusTransitionsAsync(Guid fromStatusId, IReadOnlyCollection<Guid> toStatusIds,
        CancellationToken ct)
    {
        var desired = toStatusIds.Distinct().ToHashSet();
        var existing = await db.EmploymentStatusTransitions.Where(t => t.FromStatusId == fromStatusId).ToListAsync(ct);
        var existingTargets = existing.Select(t => t.ToStatusId).ToHashSet();
        foreach (var transition in existing.Where(t => !desired.Contains(t.ToStatusId)))
            db.EmploymentStatusTransitions.Remove(transition);
        foreach (var targetId in desired.Where(id => !existingTargets.Contains(id)))
            db.EmploymentStatusTransitions.Add(new EmploymentStatusTransition { FromStatusId = fromStatusId, ToStatusId = targetId });
    }

    public async Task<EmploymentStatusResponse> WriteEmploymentStatusAsync(Func<Task<EmploymentStatus>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var employmentStatus = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribeEmploymentStatusesAsync([employmentStatus], ct))[0];
    }

    public void AddEmploymentStatus(EmploymentStatus employmentStatus) => db.EmploymentStatuses.Add(employmentStatus);

    public async Task DeleteEmploymentStatusAsync(EmploymentStatus employmentStatus, CancellationToken ct)
    {
        var transitions = await db.EmploymentStatusTransitions
            .Where(t => t.FromStatusId == employmentStatus.Id || t.ToStatusId == employmentStatus.Id)
            .ToListAsync(ct);
        db.EmploymentStatusTransitions.RemoveRange(transitions);
        db.EmploymentStatuses.Remove(employmentStatus);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Employment status still has dependent records.");
        }
    }

    private async Task<List<EmploymentStatusResponse>> DescribeEmploymentStatusesAsync(
        IReadOnlyCollection<EmploymentStatus> statuses, CancellationToken ct)
    {
        var ids = statuses.Select(s => s.Id).ToArray();
        var employeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Employees.AsNoTracking().Where(e => !e.IsArchived && ids.Contains(e.EmploymentStatusId))
                .GroupBy(e => e.EmploymentStatusId).Select(g => new { EmploymentStatusId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.EmploymentStatusId, x => x.Count, ct);

        var transitions = ids.Length == 0 ? [] :
            await db.EmploymentStatusTransitions.AsNoTracking()
                .Where(t => ids.Contains(t.FromStatusId)).ToListAsync(ct);
        var targetIds = transitions.Select(t => t.ToStatusId).Distinct().ToArray();
        var targetOrders = targetIds.Length == 0 ? new Dictionary<Guid, int>() :
            await db.EmploymentStatuses.AsNoTracking().Where(s => targetIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.SortOrder, ct);
        var targetNames = targetIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.EmploymentStatuses.AsNoTracking().Where(s => targetIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var allowedBySource = transitions.GroupBy(t => t.FromStatusId).ToDictionary(g => g.Key,
            g => g.Select(t => t.ToStatusId).Distinct()
                .OrderBy(id => targetOrders.GetValueOrDefault(id, int.MaxValue))
                .ThenBy(id => targetNames.GetValueOrDefault(id, string.Empty), StringComparer.OrdinalIgnoreCase)
                .ThenBy(id => id)
                .ToArray());

        return statuses.Select(s => new EmploymentStatusResponse(
            s.Id, s.Code, s.Name, s.Description, s.AllowsAccess, s.IsActive, s.SortOrder,
            allowedBySource.GetValueOrDefault(s.Id, []),
            employeeCounts.GetValueOrDefault(s.Id),
            s.CreatedAtUtc, s.UpdatedAtUtc, s.RowVersion)).ToList();
    }

    public Task<List<DirectoryItem>> WorkLocationsAsync(CancellationToken ct) =>
        db.WorkLocations.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> WorkLocationsAsync(Guid companyId, CancellationToken ct) =>
        db.WorkLocations.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name)
            .Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> SeparationReasonsAsync(CancellationToken ct) =>
        db.SeparationReasons.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);
}

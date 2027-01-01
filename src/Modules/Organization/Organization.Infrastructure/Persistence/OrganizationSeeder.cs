using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence;

public sealed class OrganizationSeeder(OrganizationDbContext db)
{
    public static readonly Guid DefaultEmployeeId = new("566f4400-022d-407a-b907-000000000100");
    public static readonly Guid DefaultCompanyId = Company.DefaultId;
    public static readonly Guid HrDepartmentId = new("566f4400-022d-407a-b907-000000000000");
    public static readonly Guid AdminDepartmentId = new("566f4400-022d-407a-b907-000000000001");
    public static readonly Guid HrOfficerPositionId = new("566f4400-022d-407a-b907-000000000010");
    public static readonly Guid ManagerPositionId = new("566f4400-022d-407a-b907-000000000011");
    public static readonly Guid PermanentTypeId = new("566f4400-022d-407a-b907-000000000020");
    public static readonly Guid ContractualTypeId = new("566f4400-022d-407a-b907-000000000021");
    public static readonly Guid ProbationaryTypeId = new("566f4400-022d-407a-b907-000000000022");
    public static readonly Guid CasualTypeId = new("566f4400-022d-407a-b907-000000000023");
    public static readonly Guid JobOrderTypeId = new("566f4400-022d-407a-b907-000000000024");
    public static readonly Guid ContractOfServiceTypeId = new("566f4400-022d-407a-b907-000000000025");
    public static readonly Guid ActiveStatusId = new("566f4400-022d-407a-b907-000000000030");
    public static readonly Guid OnLeaveStatusId = new("566f4400-022d-407a-b907-000000000031");
    public static readonly Guid SeparatedStatusId = new("566f4400-022d-407a-b907-000000000032");
    public static readonly Guid InactiveStatusId = new("566f4400-022d-407a-b907-000000000033");
    public static readonly Guid SuspendedStatusId = new("566f4400-022d-407a-b907-000000000034");
    public static readonly Guid ResignedStatusId = new("566f4400-022d-407a-b907-000000000035");
    public static readonly Guid RetiredStatusId = new("566f4400-022d-407a-b907-000000000036");
    public static readonly Guid TerminatedStatusId = new("566f4400-022d-407a-b907-000000000037");
    public static readonly Guid BirthCertificateTypeId = new("566f4400-022d-407a-b907-000000000200");
    public static readonly Guid AppointmentPaperTypeId = new("566f4400-022d-407a-b907-000000000201");
    public static readonly Guid EmploymentContractTypeId = new("566f4400-022d-407a-b907-000000000202");
    public static readonly Guid PersonalDataSheetTypeId = new("566f4400-022d-407a-b907-000000000203");
    public static readonly Guid DiplomaTypeId = new("566f4400-022d-407a-b907-000000000204");
    public static readonly Guid TranscriptTypeId = new("566f4400-022d-407a-b907-000000000205");
    public static readonly Guid ProfessionalLicenseTypeId = new("566f4400-022d-407a-b907-000000000206");
    public static readonly Guid ClearanceTypeId = new("566f4400-022d-407a-b907-000000000207");
    public static readonly Guid TrainingCertificateTypeId = new("566f4400-022d-407a-b907-000000000208");
    public static readonly Guid OtherDocumentTypeId = new("566f4400-022d-407a-b907-000000000209");

    private static readonly (Guid From, Guid[] To)[] DefaultTransitions =
    [
        (ActiveStatusId, [InactiveStatusId, SuspendedStatusId, OnLeaveStatusId, ResignedStatusId,
            RetiredStatusId, TerminatedStatusId, SeparatedStatusId]),
        (InactiveStatusId, [ActiveStatusId, ResignedStatusId, RetiredStatusId, TerminatedStatusId, SeparatedStatusId]),
        (SuspendedStatusId, [ActiveStatusId, InactiveStatusId, ResignedStatusId, RetiredStatusId,
            TerminatedStatusId, SeparatedStatusId]),
        (OnLeaveStatusId, [ActiveStatusId, InactiveStatusId, SuspendedStatusId, ResignedStatusId,
            RetiredStatusId, TerminatedStatusId, SeparatedStatusId])
    ];

    public async Task SeedAsync(CancellationToken ct = default)
    {
        using var setup = db.BeginSetupScope();
        if (!await db.Companies.AnyAsync(c => c.Id == Company.DefaultId, ct))
        {
            var company = new Company { Id = Company.DefaultId, Code = "DEFAULT", LegalName = "Default Company", DisplayName = "Default Company" };
            company.Validate(); db.Companies.Add(company); await db.SaveChangesAsync(ct);
        }
        await EnsureAsync(SeedDepartment(AdminDepartmentId, "ADMIN", "Administration",
            "General administration, facilities and executive support.", 1), ct);
        await EnsureAsync(SeedPosition(ManagerPositionId, "MANAGER", "Manager"), ct);
        await EnsureAsync(SeedDepartmentPosition(new Guid("566f4400-022d-407a-b907-000000000063"),
            AdminDepartmentId, ManagerPositionId), ct);
        await EnsureAsync(SeedEmploymentType(PermanentTypeId, "PERMANENT", "Permanent",
            "Regular open-ended employment.", 1), ct);
        await EnsureAsync(SeedEmploymentType(ContractualTypeId, "CONTRACTUAL", "Contractual",
            "Fixed-term contractual employment.", 2), ct);
        await EnsureAsync(SeedEmploymentType(ProbationaryTypeId, "PROBATIONARY", "Probationary",
            "Probationary employment pending regularization.", 3), ct);
        await EnsureAsync(SeedEmploymentType(CasualTypeId, "CASUAL", "Casual",
            "Casual or seasonal employment.", 4), ct);
        await EnsureAsync(SeedEmploymentType(JobOrderTypeId, "JOB-ORDER", "Job Order",
            "Job order engagement for a specific scope of work.", 5), ct);
        await EnsureAsync(SeedEmploymentType(ContractOfServiceTypeId, "CONTRACT-OF-SERVICE", "Contract of Service",
            "Engagement under a contract of service.", 6), ct);
        await EnsureAsync(SeedEmploymentStatus(ActiveStatusId, "ACTIVE", "Active",
            "Currently employed and active.", true, 1), ct);
        await EnsureAsync(SeedEmploymentStatus(InactiveStatusId, "INACTIVE", "Inactive",
            "Temporarily not reporting or without active duties.", false, 2), ct);
        await EnsureAsync(SeedEmploymentStatus(SuspendedStatusId, "SUSPENDED", "Suspended",
            "Suspended pending review or disciplinary action.", false, 3), ct);
        await EnsureAsync(SeedEmploymentStatus(OnLeaveStatusId, "ON-LEAVE", "On Leave",
            "Temporarily on approved leave.", true, 4), ct);
        await EnsureAsync(SeedEmploymentStatus(ResignedStatusId, "RESIGNED", "Resigned",
            "Resigned from employment.", false, 5), ct);
        await EnsureAsync(SeedEmploymentStatus(RetiredStatusId, "RETIRED", "Retired",
            "Retired from employment.", false, 6), ct);
        await EnsureAsync(SeedEmploymentStatus(TerminatedStatusId, "TERMINATED", "Terminated",
            "Employment terminated by the employer.", false, 7), ct);
        await EnsureAsync(SeedEmploymentStatus(SeparatedStatusId, "SEPARATED", "Separated",
            "Employment ended or separated.", false, 8), ct);
        await EnsureAsync(new WorkLocation { Id = new Guid("566f4400-022d-407a-b907-000000000040"), Name = "Main Office" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000050"), Name = "Resignation" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000051"), Name = "Retirement" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000052"), Name = "End of Contract" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000053"), Name = "Termination or Dismissal" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000054"), Name = "Redundancy" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000055"), Name = "Retrenchment" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000056"), Name = "Death in Service" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000057"), Name = "Other Separation" }, ct);
        await EnsureAsync(SeedDocumentType(BirthCertificateTypeId, "BIRTH-CERT", "Birth Certificate",
            "Birth certificate issued by the civil registrar.", false, 1, "GOVERNMENT"), ct);
        await EnsureAsync(SeedDocumentType(AppointmentPaperTypeId, "APPOINTMENT", "Appointment Paper",
            "Appointment or designation paper for the position.", false, 2, "PERSONNEL-ACTIONS"), ct);
        await EnsureAsync(SeedDocumentType(EmploymentContractTypeId, "EMPLOYMENT-CONTRACT", "Employment Contract",
            "Signed employment contract or job order.", true, 3, "EMPLOYMENT"), ct);
        await EnsureAsync(SeedDocumentType(PersonalDataSheetTypeId, "PDS", "Personal Data Sheet",
            "Completed Personal Data Sheet (CS Form 212).", true, 4, "PERSONAL"), ct);
        await EnsureAsync(SeedDocumentType(DiplomaTypeId, "DIPLOMA", "Diploma",
            "Diploma or certificate of graduation.", false, 5, "EDUCATIONAL"), ct);
        await EnsureAsync(SeedDocumentType(TranscriptTypeId, "TOR", "Transcript of Records",
            "Official transcript of academic records.", false, 6, "EDUCATIONAL"), ct);
        await EnsureAsync(SeedDocumentType(ProfessionalLicenseTypeId, "PROFESSIONAL-LICENSE", "Professional License",
            "PRC or other professional license and renewal documents.", false, 7, "GOVERNMENT"), ct);
        await EnsureAsync(SeedDocumentType(ClearanceTypeId, "CLEARANCE", "Clearance",
            "NBI, police, barangay, medical or other clearance.", false, 8, "PRE-EMPLOYMENT"), ct);
        await EnsureAsync(SeedDocumentType(TrainingCertificateTypeId, "TRAINING-CERT", "Training Certificate",
            "Certificate of completion for training or seminars.", false, 9, "TRAINING"), ct);
        await EnsureAsync(SeedDocumentType(OtherDocumentTypeId, "OTHER", "Other Personnel Document",
            "Other personnel records that do not fit another document type.", false, 10), ct);
        await db.SaveChangesAsync(ct);
        await EnsureTransitionsAsync(ct);

        if (!await db.Employees.AnyAsync(e => e.Id == DefaultEmployeeId, ct))
        {
            var employee = new Employee
            {
                Id = DefaultEmployeeId,
                EmployeeNumber = "ADMIN-001",
                FirstName = "System",
                LastName = "Administrator",
                DepartmentId = AdminDepartmentId,
                PositionId = ManagerPositionId,
                EmploymentTypeId = PermanentTypeId,
                EmploymentStatusId = ActiveStatusId,
                WorkLocationId = new Guid("566f4400-022d-407a-b907-000000000040"),
                OriginalHireDate = new DateOnly(2020, 1, 1),
                CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
            };
            employee.Validate();
            db.Employees.Add(employee);
            await db.SaveChangesAsync(ct);
        }

        var administrator = await db.Employees.SingleAsync(e => e.Id == DefaultEmployeeId, ct);
        if (!await db.EmployeeAssignments.AnyAsync(a => a.EmployeeId == DefaultEmployeeId, ct))
        {
            var initialAssignment = new EmployeeAssignment
            {
                EmployeeId = administrator.Id,
                DepartmentId = administrator.DepartmentId,
                PositionId = administrator.PositionId,
                SupervisorEmployeeId = administrator.ReportsToEmployeeId,
                EmploymentTypeId = administrator.EmploymentTypeId,
                EffectiveFrom = administrator.CurrentEmploymentStartDate,
                Reason = "Initial employment assignment."
            };
            initialAssignment.Validate();
            db.EmployeeAssignments.Add(initialAssignment);
        }
        if (!await db.EmployeeEmploymentHistories.AnyAsync(h => h.EmployeeId == DefaultEmployeeId, ct))
        {
            var initialHistory = new EmployeeEmploymentHistory
            {
                EmployeeId = administrator.Id,
                NewStatusId = administrator.EmploymentStatusId,
                EffectiveDate = administrator.CurrentEmploymentStartDate,
                Reason = "Initial employment status."
            };
            initialHistory.Validate();
            db.EmployeeEmploymentHistories.Add(initialHistory);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<Dictionary<Guid, string>> EnsureSampleBiometricIdsAsync(Guid companyId, Guid[] eligibleIds,
        CancellationToken ct = default)
    {
        using var setup = db.BeginSetupScope();
        var employees = await db.Employees.IgnoreQueryFilters().Where(e => e.CompanyId == companyId).ToArrayAsync(ct);
        var history = await db.EmployeeBiometricIdAssignments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.CompanyId == companyId).ToArrayAsync(ct);
        var owners = employees.Where(e => e.BiometricsId != null).Select(e => (Code: e.BiometricsId!, Employee: e.Id))
            .Concat(history.Select(a => (Code: a.BiometricsId, Employee: a.EmployeeId)))
            .ToLookup(entry => entry.Code, entry => entry.Employee, StringComparer.OrdinalIgnoreCase);
        var codes = new Dictionary<Guid, string>();
        var eligible = eligibleIds.ToHashSet();
        foreach (var employee in employees.Where(e => e.Id != DefaultEmployeeId && eligible.Contains(e.Id)))
        {
            if (employee.BiometricsId is null)
            {
                var prefix = $"SIM-{employee.Id:N}";
                var code = prefix;
                for (var suffix = 1; owners[code].Any(owner => owner != employee.Id); suffix++)
                    code = $"{prefix}-{suffix}";
                employee.BiometricsId = code;
                employee.Validate();
                if (!history.Any(a => a.EmployeeId == employee.Id && a.BiometricsId.Equals(code, StringComparison.OrdinalIgnoreCase)))
                    db.EmployeeBiometricIdAssignments.Add(new EmployeeBiometricIdAssignment
                    {
                        CompanyId = companyId,
                        EmployeeId = employee.Id,
                        BiometricsId = code,
                        AssignedAtUtc = DateTime.UtcNow
                    });
            }
            codes.Add(employee.Id, employee.BiometricsId);
        }
        await db.SaveChangesAsync(ct);
        return codes;
    }

    private async Task EnsureTransitionsAsync(CancellationToken ct)
    {
        var existing = (await db.EmploymentStatusTransitions.AsNoTracking().ToListAsync(ct))
            .Select(t => (t.FromStatusId, t.ToStatusId)).ToHashSet();
        var added = false;
        foreach (var (from, targets) in DefaultTransitions)
        foreach (var to in targets)
        {
            if (!existing.Add((from, to))) continue;
            db.EmploymentStatusTransitions.Add(new EmploymentStatusTransition { FromStatusId = from, ToStatusId = to });
            added = true;
        }
        if (added) await db.SaveChangesAsync(ct);
    }

    private static Department SeedDepartment(Guid id, string code, string name, string description, int sortOrder)
    {
        var department = new Department
        {
            Id = id,
            Code = code,
            Name = name,
            Description = description,
            SortOrder = sortOrder,
            IsActive = true
        };
        department.Validate();
        return department;
    }

    private static Position SeedPosition(Guid id, string code, string title)
    {
        var position = new Position { Id = id, Code = code, Title = title, IsActive = true };
        position.Validate();
        return position;
    }

    private static DepartmentPosition SeedDepartmentPosition(Guid id, Guid departmentId, Guid positionId)
    {
        var assignment = new DepartmentPosition
        {
            Id = id,
            DepartmentId = departmentId,
            PositionId = positionId,
            IsActive = true
        };
        assignment.Validate();
        return assignment;
    }

    private static EmploymentType SeedEmploymentType(Guid id, string code, string name, string description, int sortOrder)
    {
        var employmentType = new EmploymentType
        {
            Id = id,
            Code = code,
            Name = name,
            Description = description,
            IsActive = true,
            SortOrder = sortOrder
        };
        employmentType.Validate();
        return employmentType;
    }

    private static EmploymentStatus SeedEmploymentStatus(Guid id, string code, string name, string description,
        bool allowsAccess, int sortOrder)
    {
        var employmentStatus = new EmploymentStatus
        {
            Id = id,
            Code = code,
            Name = name,
            Description = description,
            AllowsAccess = allowsAccess,
            IsActive = true,
            SortOrder = sortOrder
        };
        employmentStatus.Validate();
        return employmentStatus;
    }

    private static EmployeeDocumentType SeedDocumentType(Guid id, string code, string name, string description,
        bool isRequired, int sortOrder, string category = "OTHER")
    {
        var type = new EmployeeDocumentType
        {
            Id = id,
            Code = code,
            Name = name,
            Description = description,
            Category = category,
            IsRequired = isRequired,
            IsActive = true,
            SortOrder = sortOrder
        };
        type.Validate();
        return type;
    }

    private async Task EnsureAsync<T>(T entity, CancellationToken ct) where T : class
    {
        var id = (Guid)db.Entry(entity).Property("Id").CurrentValue!;
        if (!await db.Set<T>().AnyAsync(x => EF.Property<Guid>(x, "Id") == id, ct)) db.Add(entity);
    }
}

using System.Text;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence;

// Seeds the client organization chart: three companies, their departments, positions,
// employees, reporting lines and the initial assignment/status history for each employee.
// Seeding is additive and idempotent; a company that already has employees is left untouched.
public sealed class OrganizationDefaultDataSeeder(OrganizationDbContext db)
{
    private sealed record DepartmentSpec(string Code, string Name, string Description, int SortOrder, string? HeadEmployeeNumber);

    private sealed record PositionSpec(string Code, string Title, string JobLevel, string DepartmentCode);

    private sealed record EmployeeSpec(string Number, string FirstName, string LastName, string Sex, DateOnly BirthDate,
        string DepartmentCode, string PositionCode, string? SupervisorNumber, string EmploymentTypeCode, DateOnly HireDate);

    private sealed record CompanySpec(string Code, string LegalName, string DisplayName, string Address, string EmailDomain,
        DepartmentSpec[] Departments, PositionSpec[] Positions, EmployeeSpec[] Employees);

    private static readonly (string Code, string Name, string Description, int SortOrder)[] EmploymentTypes =
    [
        ("PERMANENT", "Permanent", "Regular open-ended employment.", 1),
        ("CONTRACTUAL", "Contractual", "Fixed-term contractual employment.", 2),
        ("PROBATIONARY", "Probationary", "Probationary employment pending regularization.", 3),
        ("CASUAL", "Casual", "Casual or seasonal employment.", 4),
        ("JOB-ORDER", "Job Order", "Job order engagement for a specific scope of work.", 5),
        ("CONTRACT-OF-SERVICE", "Contract of Service", "Engagement under a contract of service.", 6)
    ];

    private static readonly (string Code, string Name, string Description, bool AllowsAccess, int SortOrder)[] Statuses =
    [
        ("ACTIVE", "Active", "Currently employed and active.", true, 1),
        ("INACTIVE", "Inactive", "Temporarily not reporting or without active duties.", false, 2),
        ("SUSPENDED", "Suspended", "Suspended pending review or disciplinary action.", false, 3),
        ("ON-LEAVE", "On Leave", "Temporarily on approved leave.", true, 4),
        ("RESIGNED", "Resigned", "Resigned from employment.", false, 5),
        ("RETIRED", "Retired", "Retired from employment.", false, 6),
        ("TERMINATED", "Terminated", "Employment terminated by the employer.", false, 7),
        ("SEPARATED", "Separated", "Employment ended or separated.", false, 8)
    ];

    private static readonly string[] SeparationReasons =
    [
        "Resignation", "Retirement", "End of Contract", "Termination or Dismissal",
        "Redundancy", "Retrenchment", "Death in Service", "Other Separation"
    ];

    private static readonly CompanySpec[] Companies =
    [
        new("MAIN", "Main Company", "Main Company", "1200 Ayala Avenue, Makati City", "maincompany.com.ph",
            [
                new("EXEC", "Executive & Administration", "Executive office and shared administrative services.", 1, "MAIN-001"),
                new("HR", "Human Resources", "Recruitment, employee relations, benefits and personnel records.", 2, "MAIN-004"),
                new("SALES", "Sales & Marketing", "Sales, marketing campaigns and production coordination.", 3, "MAIN-009"),
                new("FIN", "Finance & Accounting", "Finance, payroll and accounting operations.", 4, "MAIN-014"),
                new("IT", "Information Technology", "Systems, infrastructure and technical support.", 5, "MAIN-018")
            ],
            [
                new("MANAGING-DIRECTOR", "Managing Director", "Executive", "EXEC"),
                new("EXECUTIVE-ASSISTANT", "Executive Assistant", "Staff", "EXEC"),
                new("ADMIN-OFFICER", "Admin Officer", "Staff", "EXEC"),
                new("HR-MANAGER", "HR Manager", "Manager", "HR"),
                new("HR-ADMIN", "HR Admin", "Supervisor", "HR"),
                new("HR-ASSOCIATE", "HR Associate", "Staff", "HR"),
                new("SALES-MANAGER", "Sales & Marketing Manager", "Manager", "SALES"),
                new("PRODUCTION-LEAD", "Production Lead", "Supervisor", "SALES"),
                new("MARKETING-SPECIALIST", "Marketing Specialist", "Staff", "SALES"),
                new("FINANCE-MANAGER", "Finance Manager", "Manager", "FIN"),
                new("PAYROLL-SPECIALIST", "Payroll Specialist", "Staff", "FIN"),
                new("ACCOUNTING-ASSOCIATE", "Accounting Associate", "Staff", "FIN"),
                new("IT-MANAGER", "IT Manager", "Manager", "IT"),
                new("SYSTEM-ADMINISTRATOR", "System Administrator", "Staff", "IT"),
                new("IT-SUPPORT-SPECIALIST", "IT Support Specialist", "Staff", "IT")
            ],
            [
                new("MAIN-001", "Victor", "Sy", "M", new DateOnly(1975, 6, 18), "EXEC", "MANAGING-DIRECTOR", null, "PERMANENT", new DateOnly(2017, 3, 6)),
                new("MAIN-002", "Hannah", "Del Rosario", "F", new DateOnly(1990, 2, 24), "EXEC", "EXECUTIVE-ASSISTANT", "MAIN-001", "PERMANENT", new DateOnly(2019, 7, 1)),
                new("MAIN-003", "Jerome", "Rivera", "M", new DateOnly(1988, 11, 9), "EXEC", "ADMIN-OFFICER", "MAIN-001", "PERMANENT", new DateOnly(2020, 2, 17)),
                new("MAIN-004", "Elena", "Ramos", "F", new DateOnly(1983, 5, 30), "HR", "HR-MANAGER", "MAIN-001", "PERMANENT", new DateOnly(2018, 5, 14)),
                new("MAIN-005", "Marco", "Villanueva", "M", new DateOnly(1987, 8, 12), "HR", "HR-ADMIN", "MAIN-004", "PERMANENT", new DateOnly(2020, 9, 1)),
                new("MAIN-006", "Sophia", "Mendoza", "F", new DateOnly(1994, 1, 7), "HR", "HR-ASSOCIATE", "MAIN-005", "PERMANENT", new DateOnly(2022, 1, 10)),
                new("MAIN-007", "Kevin", "Bautista", "M", new DateOnly(1996, 3, 19), "HR", "HR-ASSOCIATE", "MAIN-005", "PERMANENT", new DateOnly(2023, 4, 17)),
                new("MAIN-008", "Clarisse", "Aquino", "F", new DateOnly(1999, 10, 22), "HR", "HR-ASSOCIATE", "MAIN-005", "PROBATIONARY", new DateOnly(2026, 9, 1)),
                new("MAIN-009", "Daniel", "Soriano", "M", new DateOnly(1982, 12, 3), "SALES", "SALES-MANAGER", "MAIN-001", "PERMANENT", new DateOnly(2018, 11, 5)),
                new("MAIN-010", "Gabriel", "Reyes", "M", new DateOnly(1989, 7, 15), "SALES", "PRODUCTION-LEAD", "MAIN-009", "PERMANENT", new DateOnly(2020, 6, 15)),
                new("MAIN-011", "Alyssa", "Navarro", "F", new DateOnly(1993, 4, 27), "SALES", "MARKETING-SPECIALIST", "MAIN-009", "PERMANENT", new DateOnly(2021, 8, 2)),
                new("MAIN-012", "Joshua", "Mercado", "M", new DateOnly(1995, 9, 8), "SALES", "MARKETING-SPECIALIST", "MAIN-009", "PERMANENT", new DateOnly(2022, 10, 10)),
                new("MAIN-013", "Patricia", "Lim", "F", new DateOnly(1997, 6, 11), "SALES", "MARKETING-SPECIALIST", "MAIN-009", "PROBATIONARY", new DateOnly(2026, 8, 17)),
                new("MAIN-014", "Roberto", "Tan", "M", new DateOnly(1980, 1, 25), "FIN", "FINANCE-MANAGER", "MAIN-001", "PERMANENT", new DateOnly(2018, 2, 19)),
                new("MAIN-015", "Camille", "Santos", "F", new DateOnly(1991, 11, 4), "FIN", "PAYROLL-SPECIALIST", "MAIN-014", "PERMANENT", new DateOnly(2020, 3, 2)),
                new("MAIN-016", "Rafael", "Cruz", "M", new DateOnly(1992, 8, 16), "FIN", "ACCOUNTING-ASSOCIATE", "MAIN-014", "PERMANENT", new DateOnly(2021, 11, 8)),
                new("MAIN-017", "Nicole", "Garcia", "F", new DateOnly(1996, 5, 23), "FIN", "ACCOUNTING-ASSOCIATE", "MAIN-014", "PERMANENT", new DateOnly(2023, 2, 13)),
                new("MAIN-018", "Kenneth", "Torres", "M", new DateOnly(1984, 3, 8), "IT", "IT-MANAGER", "MAIN-001", "PERMANENT", new DateOnly(2019, 4, 1)),
                new("MAIN-019", "Adrian", "Castillo", "M", new DateOnly(1990, 9, 29), "IT", "SYSTEM-ADMINISTRATOR", "MAIN-018", "PERMANENT", new DateOnly(2021, 6, 7)),
                new("MAIN-020", "Bianca", "Flores", "F", new DateOnly(1994, 12, 17), "IT", "IT-SUPPORT-SPECIALIST", "MAIN-018", "PERMANENT", new DateOnly(2022, 7, 18))
            ]),
        new("COMPANY1", "Company 1", "Company 1", "Ayala Business Park, Cebu City", "company1.com.ph",
            [
                new("OPS", "Operations", "Warehousing, inventory and logistics coordination.", 1, "CMP1-001"),
                new("STORE", "Store Sales", "Retail branch sales and customer service.", 2, "CMP1-006"),
                new("FINADMIN", "Finance & Admin", "Branch accounting and administrative support.", 3, "CMP1-010")
            ],
            [
                new("OPS-MANAGER", "Operations Manager", "Manager", "OPS"),
                new("WAREHOUSE-SUPERVISOR", "Warehouse Supervisor", "Supervisor", "OPS"),
                new("LOGISTICS-COORDINATOR", "Logistics Coordinator", "Staff", "OPS"),
                new("BRANCH-MANAGER", "Branch Manager", "Manager", "STORE"),
                new("SALES-ASSOCIATE", "Sales Associate", "Staff", "STORE"),
                new("BRANCH-ACCOUNTANT", "Branch Accountant", "Supervisor", "FINADMIN"),
                new("ADMIN-ASSISTANT", "Admin Assistant", "Staff", "FINADMIN")
            ],
            [
                new("CMP1-001", "Miguel", "Fernandez", "M", new DateOnly(1985, 6, 2), "OPS", "OPS-MANAGER", null, "PERMANENT", new DateOnly(2018, 8, 6)),
                new("CMP1-002", "Dennis", "Ocampo", "M", new DateOnly(1988, 4, 14), "OPS", "WAREHOUSE-SUPERVISOR", "CMP1-001", "PERMANENT", new DateOnly(2019, 10, 14)),
                new("CMP1-003", "Carlo", "Diaz", "M", new DateOnly(1994, 7, 21), "OPS", "LOGISTICS-COORDINATOR", "CMP1-002", "PERMANENT", new DateOnly(2021, 2, 1)),
                new("CMP1-004", "Ryan", "Pascual", "M", new DateOnly(1996, 1, 9), "OPS", "LOGISTICS-COORDINATOR", "CMP1-002", "PERMANENT", new DateOnly(2022, 5, 16)),
                new("CMP1-005", "Christian", "Gomez", "M", new DateOnly(1998, 11, 30), "OPS", "LOGISTICS-COORDINATOR", "CMP1-002", "PROBATIONARY", new DateOnly(2026, 10, 5)),
                new("CMP1-006", "Michelle", "Ong", "F", new DateOnly(1987, 2, 11), "STORE", "BRANCH-MANAGER", "CMP1-001", "PERMANENT", new DateOnly(2019, 1, 21)),
                new("CMP1-007", "Katrina", "Velasco", "F", new DateOnly(1995, 8, 26), "STORE", "SALES-ASSOCIATE", "CMP1-006", "PERMANENT", new DateOnly(2021, 7, 5)),
                new("CMP1-008", "Paolo", "Enriquez", "M", new DateOnly(1993, 5, 13), "STORE", "SALES-ASSOCIATE", "CMP1-006", "PERMANENT", new DateOnly(2022, 9, 12)),
                new("CMP1-009", "Dianne", "Tolentino", "F", new DateOnly(1999, 3, 4), "STORE", "SALES-ASSOCIATE", "CMP1-006", "PROBATIONARY", new DateOnly(2026, 11, 2)),
                new("CMP1-010", "Christine", "Chua", "F", new DateOnly(1986, 9, 15), "FINADMIN", "BRANCH-ACCOUNTANT", "CMP1-001", "PERMANENT", new DateOnly(2020, 4, 13)),
                new("CMP1-011", "Leah", "Manalo", "F", new DateOnly(1997, 12, 6), "FINADMIN", "ADMIN-ASSISTANT", "CMP1-010", "PERMANENT", new DateOnly(2023, 6, 19))
            ]),
        new("COMPANY2", "Company 2", "Company 2", "Davao Business District, Davao City", "company2.com.ph",
            [
                new("OPSFIELD", "Operations & Field Services", "Dispatch and field service delivery.", 1, "CMP2-001"),
                new("CLIENTREL", "Client Relations & Sales", "Account management and client sales.", 2, "CMP2-006"),
                new("FINSUPPORT", "Finance & Support", "Billing and HR/timekeeping support.", 3, "CMP2-009")
            ],
            [
                new("OPS-MANAGER", "Operations Manager", "Manager", "OPSFIELD"),
                new("DISPATCH-LEAD", "Dispatch Lead", "Supervisor", "OPSFIELD"),
                new("FIELD-TECHNICIAN", "Field Technician", "Staff", "OPSFIELD"),
                new("ACCOUNT-MANAGER", "Account Manager", "Manager", "CLIENTREL"),
                new("ACCOUNT-EXECUTIVE", "Account Executive", "Staff", "CLIENTREL"),
                new("BILLING-OFFICER", "Billing Officer", "Supervisor", "FINSUPPORT"),
                new("HR-TIMEKEEPING-COORDINATOR", "HR / Timekeeping Coordinator", "Staff", "FINSUPPORT")
            ],
            [
                new("CMP2-001", "Anthony", "Morales", "M", new DateOnly(1981, 10, 7), "OPSFIELD", "OPS-MANAGER", null, "PERMANENT", new DateOnly(2017, 9, 11)),
                new("CMP2-002", "Mark Anthony", "Ramos", "M", new DateOnly(1987, 3, 25), "OPSFIELD", "DISPATCH-LEAD", "CMP2-001", "PERMANENT", new DateOnly(2019, 3, 4)),
                new("CMP2-003", "Bryan", "Lopez", "M", new DateOnly(1993, 6, 8), "OPSFIELD", "FIELD-TECHNICIAN", "CMP2-002", "PERMANENT", new DateOnly(2021, 5, 17)),
                new("CMP2-004", "Justine", "Aguilar", "F", new DateOnly(1995, 12, 20), "OPSFIELD", "FIELD-TECHNICIAN", "CMP2-002", "PERMANENT", new DateOnly(2022, 2, 21)),
                new("CMP2-005", "Noel", "Padilla", "M", new DateOnly(1998, 2, 14), "OPSFIELD", "FIELD-TECHNICIAN", "CMP2-002", "PROBATIONARY", new DateOnly(2026, 12, 1)),
                new("CMP2-006", "Grace", "Valdez", "F", new DateOnly(1984, 7, 31), "CLIENTREL", "ACCOUNT-MANAGER", "CMP2-001", "PERMANENT", new DateOnly(2018, 12, 3)),
                new("CMP2-007", "Samantha", "Cruz", "F", new DateOnly(1992, 10, 12), "CLIENTREL", "ACCOUNT-EXECUTIVE", "CMP2-006", "PERMANENT", new DateOnly(2021, 9, 6)),
                new("CMP2-008", "Ivan", "De Leon", "M", new DateOnly(1997, 4, 5), "CLIENTREL", "ACCOUNT-EXECUTIVE", "CMP2-006", "PROBATIONARY", new DateOnly(2026, 7, 6)),
                new("CMP2-009", "Rosemarie", "Dizon", "F", new DateOnly(1988, 8, 22), "FINSUPPORT", "BILLING-OFFICER", "CMP2-001", "PERMANENT", new DateOnly(2020, 8, 10)),
                new("CMP2-010", "Erika", "Salazar", "F", new DateOnly(1994, 11, 18), "FINSUPPORT", "HR-TIMEKEEPING-COORDINATOR", "CMP2-001", "PERMANENT", new DateOnly(2022, 11, 14))
            ])
    ];

    public async Task<IReadOnlyList<(Guid CompanyId, string CompanyCode, Guid EmployeeId, string Username, string Email)>>
        SeedAsync(CancellationToken ct = default)
    {
        using var setup = db.BeginSetupScope();
        var accounts = new List<(Guid, string, Guid, string, string)>();
        foreach (var spec in Companies)
        {
            var companyId = await EnsureCompanyAsync(spec, ct);
            if (await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.CompanyId == companyId, ct)) continue;

            var workLocationId = await EnsureWorkLocationAsync(companyId, spec, ct);
            await EnsureEmploymentTypesAsync(companyId, spec, ct);
            await EnsureEmploymentStatusesAsync(companyId, spec, ct);
            await EnsureSeparationReasonsAsync(companyId, spec, ct);
            var departmentIds = await EnsureDepartmentsAsync(companyId, spec, ct);
            var positionIds = await EnsurePositionsAsync(companyId, spec, ct);
            await EnsureDepartmentPositionsAsync(companyId, spec, departmentIds, positionIds, ct);
            await EnsureEmployeesAsync(companyId, spec, workLocationId, departmentIds, positionIds, accounts, ct);
            await EnsureDepartmentHeadsAsync(companyId, spec, departmentIds, ct);
            await db.SaveChangesAsync(ct);
        }
        return accounts;
    }

    private async Task<Guid> EnsureCompanyAsync(CompanySpec spec, CancellationToken ct)
    {
        var existing = await db.Companies.IgnoreQueryFilters()
            .SingleOrDefaultAsync(c => c.NormalizedCode == spec.Code.ToUpperInvariant(), ct);
        if (existing is not null) return existing.Id;
        var id = StableId($"company:{spec.Code}");
        var company = new Company
        {
            Id = id,
            Code = spec.Code,
            LegalName = spec.LegalName,
            DisplayName = spec.DisplayName,
            Address = spec.Address,
            Country = "PH",
            Currency = "PHP",
            TimeZone = "Asia/Manila",
            IsActive = true
        };
        company.Validate();
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);
        return id;
    }

    private static Guid IdOf(string companyCode, string kind, string key) => StableId($"{companyCode}:{kind}:{key}");

    private static string CodeKey(string code) => code.ToUpperInvariant();

    private async Task<Guid> EnsureWorkLocationAsync(Guid companyId, CompanySpec spec, CancellationToken ct)
    {
        var id = IdOf(spec.Code, "work-location", "HEAD-OFFICE");
        if (!await db.WorkLocations.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct))
            db.WorkLocations.Add(new WorkLocation { Id = id, CompanyId = companyId, Name = "Head Office" });
        return id;
    }

    private async Task EnsureEmploymentTypesAsync(Guid companyId, CompanySpec spec, CancellationToken ct)
    {
        foreach (var item in EmploymentTypes)
        {
            var id = IdOf(spec.Code, "employment-type", item.Code);
            if (await db.EmploymentTypes.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)) continue;
            var row = new EmploymentType
            {
                Id = id,
                CompanyId = companyId,
                Code = item.Code,
                Name = item.Name,
                Description = item.Description,
                IsActive = true,
                SortOrder = item.SortOrder
            };
            row.Validate();
            db.EmploymentTypes.Add(row);
        }
    }

    private async Task EnsureEmploymentStatusesAsync(Guid companyId, CompanySpec spec, CancellationToken ct)
    {
        foreach (var item in Statuses)
        {
            var id = IdOf(spec.Code, "employment-status", item.Code);
            if (await db.EmploymentStatuses.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)) continue;
            var row = new EmploymentStatus
            {
                Id = id,
                CompanyId = companyId,
                Code = item.Code,
                Name = item.Name,
                Description = item.Description,
                AllowsAccess = item.AllowsAccess,
                IsActive = true,
                SortOrder = item.SortOrder
            };
            row.Validate();
            db.EmploymentStatuses.Add(row);
        }
    }

    private async Task EnsureSeparationReasonsAsync(Guid companyId, CompanySpec spec, CancellationToken ct)
    {
        foreach (var name in SeparationReasons)
        {
            var id = IdOf(spec.Code, "separation-reason", CodeKey(name.Replace(' ', '-')));
            if (await db.SeparationReasons.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)) continue;
            db.SeparationReasons.Add(new SeparationReason { Id = id, CompanyId = companyId, Name = name });
        }
    }

    private async Task<Dictionary<string, Guid>> EnsureDepartmentsAsync(Guid companyId, CompanySpec spec, CancellationToken ct)
    {
        var ids = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in spec.Departments)
        {
            var id = IdOf(spec.Code, "department", item.Code);
            ids[item.Code] = id;
            if (await db.Departments.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)) continue;
            var row = new Department
            {
                Id = id,
                CompanyId = companyId,
                Code = item.Code,
                Name = item.Name,
                Description = item.Description,
                SortOrder = item.SortOrder,
                IsActive = true
            };
            row.Validate();
            db.Departments.Add(row);
        }
        return ids;
    }

    private async Task<Dictionary<string, Guid>> EnsurePositionsAsync(Guid companyId, CompanySpec spec, CancellationToken ct)
    {
        var ids = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in spec.Positions)
        {
            var id = IdOf(spec.Code, "position", item.Code);
            ids[item.Code] = id;
            if (await db.Positions.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)) continue;
            var row = new Position
            {
                Id = id,
                CompanyId = companyId,
                Code = item.Code,
                Title = item.Title,
                JobLevel = item.JobLevel,
                IsActive = true
            };
            row.Validate();
            db.Positions.Add(row);
        }
        return ids;
    }

    private async Task EnsureDepartmentPositionsAsync(Guid companyId, CompanySpec spec,
        Dictionary<string, Guid> departmentIds, Dictionary<string, Guid> positionIds, CancellationToken ct)
    {
        foreach (var position in spec.Positions)
        {
            var id = IdOf(spec.Code, "department-position", $"{position.DepartmentCode}:{position.Code}");
            if (await db.DepartmentPositions.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)) continue;
            var row = new DepartmentPosition
            {
                Id = id,
                CompanyId = companyId,
                DepartmentId = departmentIds[position.DepartmentCode],
                PositionId = positionIds[position.Code],
                IsActive = true
            };
            row.Validate();
            db.DepartmentPositions.Add(row);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureEmployeesAsync(Guid companyId, CompanySpec spec, Guid workLocationId,
        Dictionary<string, Guid> departmentIds, Dictionary<string, Guid> positionIds,
        List<(Guid, string, Guid, string, string)> accounts, CancellationToken ct)
    {
        var employeeIds = spec.Employees.ToDictionary(e => e.Number,
            e => IdOf(spec.Code, "employee", e.Number), StringComparer.OrdinalIgnoreCase);
        var activeStatusId = IdOf(spec.Code, "employment-status", "ACTIVE");
        foreach (var employee in spec.Employees)
        {
            var id = employeeIds[employee.Number];
            var username = Username(employee);
            var email = $"{username}@{spec.EmailDomain}";
            accounts.Add((companyId, spec.Code, id, username, email));
            if (await db.Employees.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)) continue;
            var row = new Employee
            {
                Id = id,
                CompanyId = companyId,
                EmployeeNumber = employee.Number,
                FirstName = employee.FirstName,
                LastName = employee.LastName,
                DateOfBirth = employee.BirthDate,
                SexCode = employee.Sex,
                NationalityCode = "PH",
                WorkEmail = email,
                DepartmentId = departmentIds[employee.DepartmentCode],
                PositionId = positionIds[employee.PositionCode],
                ReportsToEmployeeId = employee.SupervisorNumber is null ? null : employeeIds[employee.SupervisorNumber],
                WorkLocationId = workLocationId,
                EmploymentTypeId = IdOf(spec.Code, "employment-type", employee.EmploymentTypeCode),
                EmploymentStatusId = activeStatusId,
                OriginalHireDate = employee.HireDate,
                CurrentEmploymentStartDate = employee.HireDate
            };
            row.Validate();
            db.Employees.Add(row);
        }
        await db.SaveChangesAsync(ct);

        foreach (var employee in spec.Employees)
        {
            var id = employeeIds[employee.Number];
            if (!await db.EmployeeAssignments.IgnoreQueryFilters().AnyAsync(a => a.EmployeeId == id, ct))
            {
                var assignment = new EmployeeAssignment
                {
                    CompanyId = companyId,
                    EmployeeId = id,
                    DepartmentId = departmentIds[employee.DepartmentCode],
                    PositionId = positionIds[employee.PositionCode],
                    SupervisorEmployeeId = employee.SupervisorNumber is null ? null : employeeIds[employee.SupervisorNumber],
                    EmploymentTypeId = IdOf(spec.Code, "employment-type", employee.EmploymentTypeCode),
                    EffectiveFrom = employee.HireDate,
                    Reason = "Initial employment assignment."
                };
                assignment.Validate();
                db.EmployeeAssignments.Add(assignment);
            }
            if (!await db.EmployeeEmploymentHistories.IgnoreQueryFilters().AnyAsync(h => h.EmployeeId == id, ct))
            {
                var history = new EmployeeEmploymentHistory
                {
                    CompanyId = companyId,
                    EmployeeId = id,
                    NewStatusId = activeStatusId,
                    EffectiveDate = employee.HireDate,
                    Reason = "Initial employment status."
                };
                history.Validate();
                db.EmployeeEmploymentHistories.Add(history);
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureDepartmentHeadsAsync(Guid companyId, CompanySpec spec,
        Dictionary<string, Guid> departmentIds, CancellationToken ct)
    {
        var employeeIds = spec.Employees.ToDictionary(e => e.Number,
            e => IdOf(spec.Code, "employee", e.Number), StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var departmentSpec in spec.Departments)
        {
            if (departmentSpec.HeadEmployeeNumber is null) continue;
            var departmentId = departmentIds[departmentSpec.Code];
            var department = await db.Departments.IgnoreQueryFilters()
                .SingleOrDefaultAsync(x => x.Id == departmentId, ct);
            if (department is null || department.DepartmentHeadEmployeeId is not null) continue;
            department.DepartmentHeadEmployeeId = employeeIds[departmentSpec.HeadEmployeeNumber];
            changed = true;
        }
        if (changed) await db.SaveChangesAsync(ct);
    }

    private static string Username(EmployeeSpec employee)
    {
        var firstName = employee.FirstName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        var lastName = employee.LastName.Replace(" ", string.Empty, StringComparison.Ordinal);
        return $"{firstName}.{lastName}".ToLowerInvariant();
    }

    // Deterministic 128-bit FNV-1a based identifier so repeated setup runs resolve the same rows.
    private static Guid StableId(string key)
    {
        var bytes = Encoding.UTF8.GetBytes("HrisSys.DefaultOrganization." + key);
        ulong first = 14695981039346656037UL, second = 1099511628211UL;
        foreach (var value in bytes)
        {
            first = unchecked((first ^ value) * 1099511628211UL);
            second = unchecked((second ^ (ulong)(value + 17)) * 14695981039346656037UL);
        }
        Span<byte> buffer = stackalloc byte[16];
        BitConverter.TryWriteBytes(buffer[..8], first);
        BitConverter.TryWriteBytes(buffer[8..], second);
        buffer[7] = (byte)((buffer[7] & 0x0F) | 0x40);
        buffer[8] = (byte)((buffer[8] & 0x3F) | 0x80);
        return new Guid(buffer);
    }
}

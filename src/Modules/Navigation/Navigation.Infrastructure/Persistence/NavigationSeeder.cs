using Microsoft.EntityFrameworkCore;
using Navigation.Domain.Entities;

namespace Navigation.Infrastructure.Persistence;

public sealed class NavigationSeeder(NavigationDbContext db)
{
    public static readonly Guid WorkspaceSectionId = new("9f1a0a10-0001-4a01-8a01-000000000001");
    public static readonly Guid AdministrationSectionId = new("9f1a0a10-0002-4a01-8a01-000000000002");
    public static readonly Guid DashboardId = new("9f1a0a10-0101-4a01-8a01-000000000101");
    public static readonly Guid EmployeesId = new("9f1a0a10-0102-4a01-8a01-000000000102");
    public static readonly Guid DepartmentsId = new("9f1a0a10-0103-4a01-8a01-000000000103");
    public static readonly Guid PositionsId = new("9f1a0a10-0104-4a01-8a01-000000000104");
    public static readonly Guid EmploymentClassificationsId = new("9f1a0a10-0105-4a01-8a01-000000000105");
    public static readonly Guid CompaniesId = new("9f1a0a10-0106-4a01-8a01-000000000106");
    public static readonly Guid ApprovalInboxId = new("9f1a0a10-0107-4a01-8a01-000000000107");
    public static readonly Guid AdministrationMenuId = new("9f1a0a10-0201-4a01-8a01-000000000201");
    public static readonly Guid UsersId = new("9f1a0a10-0202-4a01-8a01-000000000202");
    public static readonly Guid RolesId = new("9f1a0a10-0203-4a01-8a01-000000000203");
    public static readonly Guid PermissionsId = new("9f1a0a10-0204-4a01-8a01-000000000204");
    public static readonly Guid ServiceAccountsId = new("9f1a0a10-0205-4a01-8a01-000000000205");
    public static readonly Guid IdentityAuditId = new("9f1a0a10-0206-4a01-8a01-000000000206");
    public static readonly Guid NavigationMenusId = new("9f1a0a10-0207-4a01-8a01-000000000207");
    public static readonly Guid ApprovalWorkflowsId = new("9f1a0a10-0208-4a01-8a01-000000000208");
    public static readonly Guid LeavePoliciesId = new("9f1a0a10-0209-4a01-8a01-000000000209");
    public static readonly Guid LeaveCalendarId = new("9f1a0a10-0210-4a01-8a01-000000000210");
    public static readonly Guid LeaveBalancesId = new("9f1a0a10-0108-4a01-8a01-000000000108");
    public static readonly Guid LeaveBalancesAdminId = new("9f1a0a10-0211-4a01-8a01-000000000211");
    public static readonly Guid MyLeaveId = new("9f1a0a10-0109-4a01-8a01-000000000109");
    public static readonly Guid LeaveAdministrationId = new("9f1a0a10-0212-4a01-8a01-000000000212");
    public static readonly Guid SchedulingShiftsId = new("9f1a0a10-0213-4a01-8a01-000000000213");
    public static readonly Guid SchedulingPatternsId = new("9f1a0a10-0214-4a01-8a01-000000000214");
    public static readonly Guid SchedulingAdminId = new("9f1a0a10-0215-4a01-8a01-000000000215");
    public static readonly Guid MyScheduleId = new("9f1a0a10-0110-4a01-8a01-000000000110");
    public static readonly Guid ScheduleChangesId = new("9f1a0a10-0111-4a01-8a01-000000000111");
    public static readonly Guid RawAttendanceLogsId = new("9f1a0a10-0112-4a01-8a01-000000000112");
    public static readonly Guid ContractTypesId = new("9f1a0a10-0216-4a01-8a01-000000000216");
    public static readonly Guid MovementTypesId = new("9f1a0a10-0217-4a01-8a01-000000000217");
    public static readonly Guid EmploymentContractsId = new("9f1a0a10-0218-4a01-8a01-000000000218");
    public static readonly Guid EmployeeMovementsId = new("9f1a0a10-0219-4a01-8a01-000000000219");
    public static readonly Guid PersonnelOverviewId = new("9f1a0a10-0220-4a01-8a01-000000000220");
    public static readonly Guid EmploymentHistoryId = new("9f1a0a10-0221-4a01-8a01-000000000221");
    public static readonly Guid EmployeeRelationsReferenceDataId = new("9f1a0a10-0222-4a01-8a01-000000000222");
    public static readonly Guid EmployeeRelationsCodeOfConductId = new("9f1a0a10-0223-4a01-8a01-000000000223");
    public static readonly Guid EmployeeRelationsIncidentReportsId = new("9f1a0a10-0224-4a01-8a01-000000000224");
    public static readonly Guid EmployeeRelationsDisciplinaryCasesId = new("9f1a0a10-0225-4a01-8a01-000000000225");
    public static readonly Guid EmployeeRelationsNoticesId = new("9f1a0a10-0226-4a01-8a01-000000000226");
    public static readonly Guid EmployeeRelationsMyNoticesId = new("9f1a0a10-0227-4a01-8a01-000000000227");
    public static readonly Guid EmployeeRelationsInvestigationsId = new("9f1a0a10-0228-4a01-8a01-000000000228");
    public static readonly Guid EmployeeRelationsDecisionsId = new("9f1a0a10-0229-4a01-8a01-000000000229");
    public static readonly Guid EmployeeRelationsActionsId = new("9f1a0a10-0230-4a01-8a01-000000000230");
    public static readonly Guid EmployeeRelationsOverviewId = new("9f1a0a10-0231-4a01-8a01-000000000231");
    public static readonly Guid EmployeeRelationsCaseHistoryId = new("9f1a0a10-0232-4a01-8a01-000000000232");
    public static readonly Guid RecruitmentSettingsId = new("9f1a0a10-0233-4a01-8a01-000000000233");
    public static readonly Guid RecruitmentManpowerId = new("9f1a0a10-0234-4a01-8a01-000000000234");
    public static readonly Guid RecruitmentMyManpowerId = new("9f1a0a10-0235-4a01-8a01-000000000235");
    public static readonly Guid RecruitmentVacanciesId = new("9f1a0a10-0236-4a01-8a01-000000000236");
    public static readonly Guid RecruitmentPostingsId = new("9f1a0a10-0237-4a01-8a01-000000000237");
    public static readonly Guid RecruitmentCandidatesId = new("9f1a0a10-0238-4a01-8a01-000000000238");
    public static readonly Guid RecruitmentTalentPoolId = new("9f1a0a10-0239-4a01-8a01-000000000239");
    public static readonly Guid RecruitmentOpportunitiesId = new("9f1a0a10-0240-4a01-8a01-000000000240");
    public static readonly Guid RecruitmentMyApplicationsId = new("9f1a0a10-0241-4a01-8a01-000000000241");
    public static readonly Guid RecruitmentPipelineId = new("9f1a0a10-0242-4a01-8a01-000000000242");
    public static readonly Guid RecruitmentInterviewsId = new("9f1a0a10-0243-4a01-8a01-000000000243");
    public static readonly Guid RecruitmentMyInterviewsId = new("9f1a0a10-0244-4a01-8a01-000000000244");
    public static readonly Guid RecruitmentAssessmentsId = new("9f1a0a10-0245-4a01-8a01-000000000245");
    public static readonly Guid RecruitmentVerificationsId = new("9f1a0a10-0246-4a01-8a01-000000000246");
    public static readonly Guid RecruitmentSelectionsId = new("9f1a0a10-0247-4a01-8a01-000000000247");
    public static readonly Guid RecruitmentOffersId = new("9f1a0a10-0248-4a01-8a01-000000000248");
    public static readonly Guid OrganizationGroupId = new("9f1a0a10-0301-4a01-8a01-000000000301");
    public static readonly Guid ApprovalManagementGroupId = new("9f1a0a10-0302-4a01-8a01-000000000302");
    public static readonly Guid LeaveManagementGroupId = new("9f1a0a10-0303-4a01-8a01-000000000303");
    public static readonly Guid WorkshiftSchedulesGroupId = new("9f1a0a10-0304-4a01-8a01-000000000304");
    public static readonly Guid NavigationGroupId = new("9f1a0a10-0305-4a01-8a01-000000000305");
    public static readonly Guid PersonnelManagementGroupId = new("9f1a0a10-0306-4a01-8a01-000000000306");
    public static readonly Guid EmployeeRelationsGroupId = new("9f1a0a10-0307-4a01-8a01-000000000307");
    public static readonly Guid OnboardingGroupId = new("9f1a0a10-0310-4a01-8a01-000000000310");
    public static readonly Guid OnboardingTemplatesId = new("9f1a0a10-0311-4a01-8a01-000000000311");
    public static readonly Guid RecruitmentGroupId = new("9f1a0a10-0308-4a01-8a01-000000000308");

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var sections = await db.MenuSections.ToListAsync(ct);
        var items = await db.MenuItems.Include(i => i.Permissions).ToListAsync(ct);

        MenuSection EnsureSection(Guid id, string code, string label, string description, int sortOrder, bool isActive)
        {
            var existing = sections.SingleOrDefault(s => s.Id == id) ??
                sections.SingleOrDefault(s => string.Equals(s.Code, code, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;
            var created = MenuSection.Create(code, label, description, sortOrder, isActive, null, now, id);
            db.MenuSections.Add(created);
            sections.Add(created);
            return created;
        }

        MenuItem EnsureItem(Guid id, string code, string label, string? description, Guid sectionId,
            Guid? parentId, string icon, string? route, string? externalUrl, MenuType menuType,
            int sortOrder, bool isActive, bool isVisible, bool isSearchable, bool openInNewTab, bool isSystem,
            string[] permissions, string? legacyLabel = null, string? legacyRoute = null,
            (Guid SectionId, Guid? ParentId, int SortOrder)? legacyPlacement = null)
        {
            var existing = items.SingleOrDefault(i => i.Id == id) ??
                items.SingleOrDefault(i => string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                // Keep admin customizations, but bring untouched defaults into the current layout.
                var desiredLabel = legacyLabel is not null &&
                    string.Equals(existing.Label, legacyLabel, StringComparison.Ordinal)
                        ? label
                        : existing.Label;
                var desiredRoute = legacyRoute is not null &&
                    string.Equals(existing.Route, legacyRoute, StringComparison.Ordinal)
                        ? route
                        : existing.Route;
                var desiredSectionId = existing.MenuSectionId;
                var desiredParentId = existing.ParentMenuItemId;
                var desiredSortOrder = existing.SortOrder;
                if (legacyPlacement is { } legacy &&
                    existing.MenuSectionId == legacy.SectionId &&
                    existing.ParentMenuItemId == legacy.ParentId &&
                    existing.SortOrder == legacy.SortOrder)
                {
                    desiredSectionId = sectionId;
                    desiredParentId = parentId;
                    desiredSortOrder = sortOrder;
                }
                if (existing.MenuSectionId != desiredSectionId || existing.ParentMenuItemId != desiredParentId ||
                    existing.SortOrder != desiredSortOrder ||
                    !string.Equals(existing.Label, desiredLabel, StringComparison.Ordinal) ||
                    !string.Equals(existing.Route, desiredRoute, StringComparison.Ordinal))
                    existing.Update(existing.Code, desiredLabel, existing.Description, desiredSectionId,
                        desiredParentId, existing.Icon, desiredRoute, existing.ExternalUrl, existing.MenuType,
                        existing.PermissionMatchMode, desiredSortOrder, existing.IsActive, existing.IsVisible,
                        existing.IsSearchable, existing.OpenInNewTab, null, now);
                return existing;
            }
            var created = MenuItem.Create(code, label, description, sectionId, parentId, icon, route, externalUrl,
                menuType, PermissionMatchMode.All, sortOrder, isActive, isVisible, isSearchable, openInNewTab,
                isSystem, null, now, id);
            created.SetPermissions(permissions);
            db.MenuItems.Add(created);
            items.Add(created);
            return created;
        }

        var workspace = EnsureSection(WorkspaceSectionId, "workspace", "Workspace",
            "Daily workspaces and organization directories.", 10, true);
        var administration = EnsureSection(AdministrationSectionId, "administration", "Administration",
            "Identity, security and navigation configuration.", 20, true);

        EnsureItem(DashboardId, "dashboard", "Dashboard", "Overview of your workspace.", workspace.Id, null,
            "LayoutDashboard", "/dashboard", null, MenuType.InternalLink, 10, true, true, true, false, true, []);

        var administrationMenu = EnsureItem(AdministrationMenuId, "administration", "Administration",
            "Identity, security and navigation configuration.", administration.Id, null, "Settings2", null, null,
            MenuType.Group, 10, true, true, false, false, true, []);

        var organizationGroup = EnsureItem(OrganizationGroupId, "organization", "Organization",
            "Organization directories and company setup.", workspace.Id, null, "Building2", null, null,
            MenuType.Group, 20, true, true, false, false, false, []);
        EnsureItem(DepartmentsId, "organization.departments", "Departments", "Browse organizational departments.",
            workspace.Id, organizationGroup.Id, "Building2", "/organization/departments", null,
            MenuType.InternalLink, 10, true, true, true, false, false, ["departments.read"],
            legacyPlacement: (workspace.Id, null, 30));
        EnsureItem(PositionsId, "organization.positions", "Positions", "Browse positions in the organization.",
            workspace.Id, organizationGroup.Id, "BriefcaseBusiness", "/organization/positions", null,
            MenuType.InternalLink, 20, true, true, true, false, false, ["positions.read"],
            legacyPlacement: (workspace.Id, null, 40));
        EnsureItem(EmployeesId, "organization.employees", "Employees", "Find employees by name or number.",
            workspace.Id, organizationGroup.Id, "ContactRound", "/organization/employees", null,
            MenuType.InternalLink, 30, true, true, true, false, false, ["employees.read"],
            legacyPlacement: (workspace.Id, null, 20));
        EnsureItem(EmploymentClassificationsId, "organization.employment-classifications",
            "Employment Classification", "Configure employment types, statuses and status transitions.",
            workspace.Id, organizationGroup.Id, "Tags", "/organization/employment-classifications", null,
            MenuType.InternalLink, 40, true, true, true, false, false, ["employment.read"],
            legacyLabel: "Employment classifications", legacyPlacement: (workspace.Id, null, 50));
        EnsureItem(CompaniesId, "organization.companies", "Companies", "Manage company configuration.",
            workspace.Id, organizationGroup.Id, "Building2", "/organization/companies", null,
            MenuType.InternalLink, 50, true, true, true, false, false, ["companies.read"],
            legacyPlacement: (workspace.Id, null, 60));

        var personnelManagementGroup = EnsureItem(PersonnelManagementGroupId, "personnel", "Personnel Management",
            "Employment contracts, employee movements and personnel history.", workspace.Id, null,
            "FileText", null, null, MenuType.Group, 25, true, true, false, false, false, []);
        EnsureItem(PersonnelOverviewId, "personnel.overview", "Personnel Overview",
            "Company and group-level overview of contracts, expirations, and movements.", workspace.Id,
            personnelManagementGroup.Id, "LayoutDashboard", "/personnel/overview", null, MenuType.InternalLink,
            1, true, true, true, false, false, ["personnel.overview.read"]);
        EnsureItem(EmploymentContractsId, "personnel.contracts", "Employment Contracts",
            "Manage company employment contracts and drafts.", workspace.Id,
            personnelManagementGroup.Id, "FileSignature", "/personnel/contracts", null, MenuType.InternalLink,
            5, true, true, true, false, false, ["personnel.contracts.read"]);
        EnsureItem(EmployeeMovementsId, "personnel.movements", "Employee Movements",
            "Manage company and cross-company employee movements.", workspace.Id,
            personnelManagementGroup.Id, "ArrowRightLeft", "/personnel/movements", null, MenuType.InternalLink,
            8, true, true, true, false, false, ["personnel.movements.read"]);
        EnsureItem(EmploymentHistoryId, "personnel.history", "Employment History",
            "Read-only chronological employment history across assignments, contracts, and movements.", workspace.Id,
            personnelManagementGroup.Id, "History", "/personnel/history", null, MenuType.InternalLink,
            15, true, true, true, false, false, ["personnel.history.read"]);
        EnsureItem(ContractTypesId, "personnel.contract-types", "Contract Types",
            "Configure company contract types used by employment contracts.", workspace.Id,
            personnelManagementGroup.Id, "FileText", "/personnel/contract-types", null, MenuType.InternalLink,
            10, true, true, true, false, false, ["personnel.contract-types.read"]);
        EnsureItem(MovementTypesId, "personnel.movement-types", "Movement Types",
            "Configure company employee movement types.", workspace.Id, personnelManagementGroup.Id,
            "ArrowRightLeft", "/personnel/movement-types", null, MenuType.InternalLink, 20, true, true, true,
            false, false, ["personnel.movement-types.read"]);

        var employeeRelationsGroup = EnsureItem(EmployeeRelationsGroupId, "employee-relations", "Employee Relations",
            "Incident reports, disciplinary cases and employee relations configuration.", workspace.Id, null,
            "Scale", null, null, MenuType.Group, 26, true, true, false, false, false, []);
        var onboardingGroup = EnsureItem(OnboardingGroupId, "onboarding", "Onboarding Management",
            "Manage company onboarding.", workspace.Id, null,
            "ClipboardCheck", null, null, MenuType.Group, 28, true, true, false, false, false, []);
        EnsureItem(OnboardingTemplatesId, "onboarding.templates", "Onboarding Templates",
            "Configure reusable onboarding checklists.", workspace.Id, onboardingGroup.Id,
            "Settings", "/onboarding/templates", null, MenuType.InternalLink, 30, true, true, true, false, false,
            ["onboarding.templates.read"]);
        EnsureItem(new Guid("9f1a0a10-0312-4a01-8a01-000000000312"), "onboarding.employees", "Employee Onboarding",
            "Initialize and track company onboarding.", workspace.Id, onboardingGroup.Id,
            "Users", "/onboarding/employees", null, MenuType.InternalLink, 20, true, true, true, false, false,
            ["onboarding.employees.read"]);
        EnsureItem(new Guid("9f1a0a10-0315-4a01-8a01-000000000315"), "onboarding.overview", "Overview",
            "Track onboarding progress and deadlines.", workspace.Id, onboardingGroup.Id,
            "LayoutDashboard", "/onboarding/overview", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["onboarding.employees.read"]);
        var offboardingGroup = EnsureItem(new Guid("9f1a0a10-0320-4a01-8a01-000000000320"), "offboarding",
            "Offboarding Management", "Manage company separations and clearance.", workspace.Id, null,
            "ClipboardCheck", null, null, MenuType.Group, 29, true, true, false, false, false, []);
        EnsureItem(new Guid("9f1a0a10-0325-4a01-8a01-000000000325"), "offboarding.overview", "Overview",
            "Track separation requests, clearance, due dates, and completed separations.", workspace.Id,
            offboardingGroup.Id, "LayoutDashboard", "/offboarding/overview", null, MenuType.InternalLink, 10,
            true, true, true, false, false, ["offboarding.employees.read"]);
        EnsureItem(new Guid("9f1a0a10-0321-4a01-8a01-000000000321"), "offboarding.templates", "Offboarding Templates",
            "Configure reusable clearance checklists.", workspace.Id, offboardingGroup.Id, "Settings", "/offboarding/templates",
            null, MenuType.InternalLink, 40, true, true, true, false, false, ["offboarding.templates.read"]);
        EnsureItem(new Guid("9f1a0a10-0322-4a01-8a01-000000000322"), "offboarding.requests", "Separation Requests",
            "Review separation requests and approval cycles.", workspace.Id, offboardingGroup.Id, "FileText", "/offboarding/requests",
            null, MenuType.InternalLink, 20, true, true, true, false, false, ["offboarding.requests.read"]);
        EnsureItem(new Guid("9f1a0a10-0323-4a01-8a01-000000000323"), "offboarding.employees", "Employee Offboarding",
            "Initialize and track employee clearance.", workspace.Id, offboardingGroup.Id, "Users", "/offboarding/employees",
            null, MenuType.InternalLink, 30, true, true, true, false, false, ["offboarding.employees.read"]);
        var performanceGroup = EnsureItem(new Guid("9f1a0a10-0330-4a01-8a01-000000000330"), "performance",
            "Performance Management", "Manage employee performance evaluations.", workspace.Id, null,
            "ClipboardCheck", null, null, MenuType.Group, 29, true, true, false, false, false, []);
        EnsureItem(new Guid("9f1a0a10-0336-4a01-8a01-000000000336"), "performance.overview", "Overview",
            "Track evaluation progress, released ratings, and improvement plans.", workspace.Id, performanceGroup.Id,
            "LayoutDashboard", "/performance/overview", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["performance.overview.read"]);
        EnsureItem(new Guid("9f1a0a10-0331-4a01-8a01-000000000331"), "performance.templates", "Evaluation Templates",
            "Configure evaluation criteria and rating scales.", workspace.Id, performanceGroup.Id, "Settings",
            "/performance/templates", null, MenuType.InternalLink, 30, true, true, true, false, false,
            ["performance.templates.read"]);
        EnsureItem(new Guid("9f1a0a10-0332-4a01-8a01-000000000332"), "performance.periods", "Evaluation Periods",
            "Configure evaluation cycles and assignments.", workspace.Id, performanceGroup.Id, "CalendarDays",
            "/performance/periods", null, MenuType.InternalLink, 20, true, true, true, false, false,
            ["performance.periods.read"]);
        EnsureItem(new Guid("9f1a0a10-0333-4a01-8a01-000000000333"), "performance.evaluations", "Employee Evaluations",
            "Review assigned evaluations and progress.", workspace.Id, performanceGroup.Id, "Users",
            "/performance/evaluations", null, MenuType.InternalLink, 40, true, true, true, false, false,
            ["performance.evaluations.read"]);
        EnsureItem(new Guid("9f1a0a10-0335-4a01-8a01-000000000335"), "performance.plans", "Improvement Plans",
            "Track improvement objectives, support, reviews, and closure.", workspace.Id, performanceGroup.Id, "ClipboardCheck",
            "/performance/plans", null, MenuType.InternalLink, 50, true, true, true, false, false,
            ["performance.plans.read"]);
        var overtimeGroup = EnsureItem(new Guid("9f1a0a10-0350-4a01-8a01-000000000350"), "overtime",
            "Overtime Management", "Manage overtime policies and records.", workspace.Id, null, "CalendarDays",
            null, null, MenuType.Group, 32, true, true, false, false, false, []);
        EnsureItem(new Guid("9f1a0a10-0355-4a01-8a01-000000000355"), "overtime.overview", "Overview",
            "Review overtime activity, verification, and compensation.", workspace.Id, overtimeGroup.Id, "ChartColumn",
            "/overtime/overview", null, MenuType.InternalLink, 10, true, true, true, false, false, ["overtime.overview.read"]);
        EnsureItem(new Guid("9f1a0a10-0351-4a01-8a01-000000000351"), "overtime.policies", "Overtime Policies",
            "Configure published overtime policy revisions.", workspace.Id, overtimeGroup.Id, "Settings",
            "/overtime/policies", null, MenuType.InternalLink, 40, true, true, true, false, false, ["overtime.policies.read"]);
        EnsureItem(new Guid("9f1a0a10-0352-4a01-8a01-000000000352"), "overtime.requests", "Overtime Requests",
            "File and track overtime requests.", workspace.Id, overtimeGroup.Id, "FileText",
            "/overtime/requests", null, MenuType.InternalLink, 20, true, true, true, false, false, ["overtime.requests.read"]);
        EnsureItem(new Guid("9f1a0a10-0353-4a01-8a01-000000000353"), "overtime.verification", "Overtime Verification",
            "Verify actual work and review attendance evidence.", workspace.Id, overtimeGroup.Id, "ClipboardCheck",
            "/overtime/verification", null, MenuType.InternalLink, 30, true, true, true, false, false, ["overtime.verification.read"]);
        var benefitsGroup = EnsureItem(new Guid("9f1a0a10-0340-4a01-8a01-000000000340"), "benefits",
            "Benefits Management", "Manage benefit plans, providers, enrollments, and employee requests.", workspace.Id,
            null, "HeartHandshake", null, null, MenuType.Group, 31, true, true, false, false, false, []);
        EnsureItem(new Guid("9f1a0a10-0341-4a01-8a01-000000000341"), "benefits.plans", "Benefit Plans",
            "Configure benefit categories, types, plans, and published revisions.", workspace.Id, benefitsGroup.Id,
            "Settings", "/benefits/plans", null, MenuType.InternalLink, 20, true, true, true, false, false,
            ["benefits.plans.read"]);
        EnsureItem(new Guid("9f1a0a10-0346-4a01-8a01-000000000346"), "benefits.overview", "Overview",
            "View company benefit coverage, utilization and handoffs.", workspace.Id, benefitsGroup.Id,
            "ChartColumn", "/benefits/overview", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["benefits.overview.read"]);
        EnsureItem(new Guid("9f1a0a10-0342-4a01-8a01-000000000342"), "benefits.providers", "Benefit Providers",
            "Maintain company benefit providers and contact records.", workspace.Id, benefitsGroup.Id,
            "Building2", "/benefits/providers", null, MenuType.InternalLink, 30, true, true, true, false, false,
            ["benefits.providers.read"]);
        EnsureItem(new Guid("9f1a0a10-0343-4a01-8a01-000000000343"), "benefits.employees", "Employee Benefits",
            "Review employee benefit eligibility and statutory membership records.", workspace.Id,
            benefitsGroup.Id, "Users", "/benefits/employees", null, MenuType.InternalLink, 40, true, true, true,
            false, false, ["benefits.employees.read"]);
        EnsureItem(new Guid("9f1a0a10-0344-4a01-8a01-000000000344"), "benefits.requests", "Benefit Requests",
            "Review benefit requests, claims, approval and settlement status.", workspace.Id, benefitsGroup.Id,
            "FileText", "/benefits/requests", null, MenuType.InternalLink, 50, true, true, true, false, false,
            ["benefits.requests.read"]);
        var selfService = EnsureItem(new Guid("9f1a0a10-0313-4a01-8a01-000000000313"), "employee-self-service", "Employee Self-Service",
            "Employee self-service workspaces.", workspace.Id, null, "ContactRound", null, null,
            MenuType.Group, 55, true, true, false, false, false, []);
        EnsureItem(new Guid("9f1a0a10-0314-4a01-8a01-000000000314"), "onboarding.mine", "My Onboarding",
            "View and complete your assigned onboarding tasks.", workspace.Id, selfService.Id,
            "ClipboardCheck", "/onboarding/mine", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["onboarding.self.own"]);
        EnsureItem(new Guid("9f1a0a10-0324-4a01-8a01-000000000324"), "offboarding.mine", "My Offboarding",
            "Complete your offboarding tasks and share exit feedback.", workspace.Id, selfService.Id,
            "ClipboardCheck", "/offboarding/mine", null, MenuType.InternalLink, 20, true, true, true, false, false,
            ["offboarding.self.own"]);
        EnsureItem(new Guid("9f1a0a10-0334-4a01-8a01-000000000334"), "performance.mine", "My Performance",
            "See your assigned evaluations and goals.", workspace.Id, selfService.Id,
            "ClipboardCheck", "/performance/mine", null, MenuType.InternalLink, 30, true, true, true, false, false,
            ["performance.self.own"]);
        EnsureItem(new Guid("9f1a0a10-0345-4a01-8a01-000000000345"), "benefits.mine", "My Benefits",
            "View your benefit coverage, entitlements and requests.", workspace.Id, selfService.Id,
            "HeartHandshake", "/benefits/mine", null, MenuType.InternalLink, 40, true, true, true, false, false,
            ["benefits.self.own"]);
        EnsureItem(new Guid("9f1a0a10-0354-4a01-8a01-000000000354"), "overtime.mine", "My Overtime",
            "File and track your overtime requests and verified work.", workspace.Id, selfService.Id,
            "CalendarDays", "/overtime/mine", null, MenuType.InternalLink, 50, true, true, true, false, false, ["overtime.self.own"]);
        var recruitmentGroup = EnsureItem(RecruitmentGroupId, "recruitment", "Recruitment Management",
            "Company recruitment operations and settings.", workspace.Id, null,
            "Users", null, null, MenuType.Group, 27, true, true, false, false, false, []);
        EnsureItem(RecruitmentSettingsId, "recruitment.settings", "Recruitment Settings",
            "Configure recruitment reference values and pipelines.", workspace.Id, recruitmentGroup.Id,
            "Settings", "/recruitment/settings", null, MenuType.InternalLink, 100, true, true, true, false, false,
            ["recruitment.settings.read"]);
        EnsureItem(RecruitmentManpowerId, "recruitment.manpower", "Manage Manpower Requests",
            "Review and manage company manpower requests.", workspace.Id, recruitmentGroup.Id,
            "FileText", "/recruitment/manpower", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["recruitment.manpower.read"]);
        EnsureItem(RecruitmentMyManpowerId, "recruitment.manpower.own", "My Manpower Requests",
            "Submit and track your manpower requests.", workspace.Id, recruitmentGroup.Id,
            "FileText", "/recruitment/my-manpower", null, MenuType.InternalLink, 11, true, true, true, false, false,
            ["recruitment.manpower.own"]);
        EnsureItem(RecruitmentVacanciesId, "recruitment.vacancies", "Job Requisitions and Vacancies",
            "Allocate approved headcount and manage vacancies.", workspace.Id, recruitmentGroup.Id,
            "Briefcase", "/recruitment/vacancies", null, MenuType.InternalLink, 20, true, true, true, false, false,
            ["recruitment.vacancies.read"]);
        EnsureItem(RecruitmentPostingsId, "recruitment.postings", "Job Postings",
            "Preview and publish vacancy postings by channel.", workspace.Id, recruitmentGroup.Id,
            "FileText", "/recruitment/postings", null, MenuType.InternalLink, 30, true, true, true, false, false,
            ["recruitment.postings.read"]);
        EnsureItem(RecruitmentPipelineId, "recruitment.pipeline", "Recruitment Pipeline",
            "Review candidate applications, screening and stage progress.", workspace.Id, recruitmentGroup.Id,
            "Workflow", "/recruitment/pipeline", null, MenuType.InternalLink, 40, true, true, true, false, false,
            ["recruitment.pipeline.read"]);
        EnsureItem(RecruitmentInterviewsId, "recruitment.interviews", "Interviews",
            "Schedule interviews and review evaluations.", workspace.Id, recruitmentGroup.Id,
            "CalendarDays", "/recruitment/interviews", null, MenuType.InternalLink, 45, true, true, true, false, false,
            ["recruitment.interviews.read"]);
        EnsureItem(RecruitmentMyInterviewsId, "recruitment.my-interviews", "My Interviews",
            "Review assigned interviews and submit scorecards.", workspace.Id, recruitmentGroup.Id,
            "CalendarCheck", "/recruitment/my-interviews", null, MenuType.InternalLink, 46, true, true, true, false, false,
            ["recruitment.interviews.own"]);
        EnsureItem(RecruitmentAssessmentsId, "recruitment.assessments", "Assessments",
            "Assign candidate assessments and record authorized results.", workspace.Id, recruitmentGroup.Id,
            "ClipboardCheck", "/recruitment/assessments", null, MenuType.InternalLink, 47, true, true, true, false, false,
            ["recruitment.assessments.read"]);
        EnsureItem(RecruitmentVerificationsId, "recruitment.verifications", "Background Verification",
            "Track consented candidate verification requirements.", workspace.Id, recruitmentGroup.Id,
            "ShieldCheck", "/recruitment/verifications", null, MenuType.InternalLink, 48, true, true, true, false, false,
            ["recruitment.verifications.read"]);
        EnsureItem(RecruitmentSelectionsId, "recruitment.selections", "Final Selection",
            "Compare candidate evidence and submit human hiring recommendations.", workspace.Id, recruitmentGroup.Id,
            "Award", "/recruitment/selections", null, MenuType.InternalLink, 49, true, true, true, false, false,
            ["recruitment.selections.read"]);
        EnsureItem(RecruitmentOffersId, "recruitment.offers", "Job Offers",
            "Prepare, approve and track candidate job offers.", workspace.Id, recruitmentGroup.Id,
            "FileSignature", "/recruitment/offers", null, MenuType.InternalLink, 49, true, true, true, false, false,
            ["recruitment.offers.read"]);
        EnsureItem(RecruitmentCandidatesId, "recruitment.candidates", "Candidates",
            "Manage candidate profiles, their applications and duplicate review.", workspace.Id, recruitmentGroup.Id,
            "Users", "/recruitment/candidates", null, MenuType.InternalLink, 50, true, true, true, false, false,
            ["recruitment.candidates.read"]);
        EnsureItem(RecruitmentTalentPoolId, "recruitment.talent-pool", "Talent Pool",
            "Find candidates who consented to future recruitment contact.", workspace.Id, recruitmentGroup.Id,
            "Users", "/recruitment/talent-pool", null, MenuType.InternalLink, 51, true, true, true, false, false,
            ["recruitment.candidates.read"]);
        EnsureItem(RecruitmentOpportunitiesId, "recruitment.opportunities", "Internal Job Opportunities",
            "View and apply to vacancies open to employees.", workspace.Id, recruitmentGroup.Id,
            "Briefcase", "/recruitment/opportunities", null, MenuType.InternalLink, 80, true, true, true, false, false,
            ["recruitment.opportunities.own"]);
        EnsureItem(RecruitmentMyApplicationsId, "recruitment.my-applications", "My Applications",
            "Track your internal applications.", workspace.Id, recruitmentGroup.Id,
            "FileText", "/recruitment/my-applications", null, MenuType.InternalLink, 81, true, true, true, false, false,
            ["recruitment.opportunities.own"]);
        EnsureItem(EmployeeRelationsReferenceDataId, "employee-relations.references", "Reference Data",
            "Configure Employee Relations incident, violation, severity, action and closure reference values.",
            workspace.Id, employeeRelationsGroup.Id, "Tags", "/employee-relations/reference-data", null,
            MenuType.InternalLink, 1, true, true, true, false, false,
            ["employee-relations.references.read"]);
        EnsureItem(EmployeeRelationsCodeOfConductId, "employee-relations.policies", "Code of Conduct",
            "Manage policy versions, violation categories and policy offenses.",
            workspace.Id, employeeRelationsGroup.Id, "BookOpen", "/employee-relations/code-of-conduct", null,
            MenuType.InternalLink, 5, true, true, true, false, false,
            ["employee-relations.policies.read"]);
        EnsureItem(EmployeeRelationsIncidentReportsId, "employee-relations.incidents", "Incident Reports",
            "Create, assess and track employee relations incident reports.",
            workspace.Id, employeeRelationsGroup.Id, "ShieldAlert", "/employee-relations/incidents", null,
            MenuType.InternalLink, 10, true, true, true, false, false,
            ["employee-relations.incidents.read"]);
        EnsureItem(EmployeeRelationsDisciplinaryCasesId, "employee-relations.cases", "Disciplinary Cases",
            "Manage respondent cases, linked incidents, assignments and confidential timelines.",
            workspace.Id, employeeRelationsGroup.Id, "Gavel", "/employee-relations/cases", null,
            MenuType.InternalLink, 15, true, true, true, false, false,
            ["employee-relations.cases.read"]);
        EnsureItem(EmployeeRelationsNoticesId, "employee-relations.notices", "Notice to Explain",
            "Issue and track Notices to Explain.",
            workspace.Id, employeeRelationsGroup.Id, "MailWarning", "/employee-relations/notices", null,
            MenuType.InternalLink, 20, true, true, true, false, false,
            ["employee-relations.notices.read"]);
        EnsureItem(EmployeeRelationsMyNoticesId, "employee-relations.my-notices", "My Notices",
            "Review issued notices and submit employee explanations.",
            workspace.Id, employeeRelationsGroup.Id, "Mail", "/employee-relations/my-notices", null,
            MenuType.InternalLink, 25, true, true, true, false, false,
            ["employee-relations.notices.my"]);
        EnsureItem(EmployeeRelationsInvestigationsId, "employee-relations.investigations", "Investigations",
            "Manage investigations, findings and evidence.",
            workspace.Id, employeeRelationsGroup.Id, "Search", "/employee-relations/investigations", null,
            MenuType.InternalLink, 30, true, true, true, false, false,
            ["employee-relations.investigations.read"]);
        EnsureItem(EmployeeRelationsDecisionsId, "employee-relations.decisions", "Notice of Decision",
            "Draft, approve and issue Notices of Decision.",
            workspace.Id, employeeRelationsGroup.Id, "Scale", "/employee-relations/decisions", null,
            MenuType.InternalLink, 35, true, true, true, false, false,
            ["employee-relations.decisions.read"]);
        EnsureItem(EmployeeRelationsActionsId, "employee-relations.actions", "Disciplinary Actions",
            "Manage approved disciplinary actions and execution tracking.",
            workspace.Id, employeeRelationsGroup.Id, "BadgeAlert", "/employee-relations/actions", null,
            MenuType.InternalLink, 40, true, true, true, false, false,
            ["employee-relations.actions.read"]);
        EnsureItem(EmployeeRelationsOverviewId, "employee-relations.overview", "Overview",
            "Employee Relations operational summary.",
            workspace.Id, employeeRelationsGroup.Id, "LayoutDashboard", "/employee-relations/overview", null,
            MenuType.InternalLink, 45, true, true, true, false, false,
            ["employee-relations.overview.read"]);
        EnsureItem(EmployeeRelationsCaseHistoryId, "employee-relations.history", "Case History",
            "Chronological confidential Employee Relations case history.",
            workspace.Id, employeeRelationsGroup.Id, "History", "/employee-relations/case-history", null,
            MenuType.InternalLink, 50, true, true, true, false, false,
            ["employee-relations.history.read"]);

        var approvalManagementGroup = EnsureItem(ApprovalManagementGroupId, "approvals", "Approval Management",
            "Approval inbox and workflow configuration.", workspace.Id, null, "ListTree", null, null,
            MenuType.Group, 30, true, true, false, false, false, []);
        EnsureItem(ApprovalInboxId, "approvals.inbox", "Approval Inbox",
            "Review assigned approval tasks and decision history.", workspace.Id, approvalManagementGroup.Id,
            "ListTree", "/approvals/inbox", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["approvals.inbox.read"], legacyLabel: "My Approval Inbox",
            legacyPlacement: (workspace.Id, null, 70));
        EnsureItem(ApprovalWorkflowsId, "approvals.workflows", "Approval Workflows",
            "Configure company approval workflows and preview routing.", workspace.Id,
            approvalManagementGroup.Id, "ListTree", "/approvals/workflows", null, MenuType.InternalLink, 20,
            true, true, true, false, false, ["approvals.workflows.read"],
            legacyPlacement: (administration.Id, administrationMenu.Id, 70));

        var leaveManagementGroup = EnsureItem(LeaveManagementGroupId, "leave", "Leave Management",
            "Leave policies, balances, administration and employee applications.", workspace.Id, null,
            "CalendarDays", null, null, MenuType.Group, 40, true, true, false, false, false, []);
        EnsureItem(LeavePoliciesId, "leave.policies", "Leave Types",
            "Configure company leave policies and employment eligibility.", workspace.Id, leaveManagementGroup.Id,
            "CalendarDays", "/leave/policies", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["leave.policies.read"], legacyPlacement: (administration.Id, administrationMenu.Id, 80));
        EnsureItem(LeaveBalancesAdminId, "leave.balances.admin", "Leave Balances",
            "Manage company leave periods, opening balances, adjustments and history.", workspace.Id,
            leaveManagementGroup.Id, "Wallet", "/leave/balances/admin", null, MenuType.InternalLink, 20, true,
            true, true, false, false, ["leave.balances.manage"],
            legacyPlacement: (administration.Id, administrationMenu.Id, 100));
        EnsureItem(LeaveAdministrationId, "leave.administration", "Leave Administration",
            "Review company leave and manage cancellations.", workspace.Id, leaveManagementGroup.Id,
            "CalendarRange", "/leave/administration", null, MenuType.InternalLink, 30, true, true, false, false,
            false, ["leave.administration.read"],
            legacyPlacement: (administration.Id, administrationMenu.Id, 110));
        EnsureItem(LeaveBalancesId, "leave.balances", "My Balances", "Review your leave balances.",
            workspace.Id, leaveManagementGroup.Id, "Wallet", "/leave/balances", null, MenuType.InternalLink, 40,
            true, true, true, false, false, ["leave.balances.read"],
            legacyPlacement: (workspace.Id, null, 80));
        EnsureItem(MyLeaveId, "leave.applications", "My Leave",
            "Prepare leave applications and view their details.", workspace.Id, leaveManagementGroup.Id,
            "CalendarDays", "/leave/applications", null, MenuType.InternalLink, 50, true, true, true, false, false,
            ["leave.applications.read"], legacyPlacement: (workspace.Id, null, 90));

        var workshiftSchedulesGroup = EnsureItem(WorkshiftSchedulesGroupId, "scheduling", "Workshift & Schedules",
            "Working calendars, shifts, schedule patterns and employee schedules.", workspace.Id, null,
            "CalendarRange", null, null, MenuType.Group, 50, true, true, false, false, false, []);
        EnsureItem(LeaveCalendarId, "leave.calendar", "Working Calendar",
            "Configure company workweeks and holiday calendars.", workspace.Id, workshiftSchedulesGroup.Id,
            "CalendarRange", "/scheduling/calendar", null, MenuType.InternalLink, 10, true, true, true, false,
            false, ["leave.calendar.read"], legacyRoute: "/leave/calendar",
            legacyPlacement: (administration.Id, administrationMenu.Id, 90));
        EnsureItem(SchedulingShiftsId, "scheduling.shifts", "Shift Definitions", "Manage company shifts and breaks.",
            workspace.Id, workshiftSchedulesGroup.Id, "CalendarRange", "/scheduling/shifts", null,
            MenuType.InternalLink, 20, true, true, true, false, false, ["scheduling.shifts.read"],
            legacyPlacement: (administration.Id, administrationMenu.Id, 120));
        EnsureItem(SchedulingPatternsId, "scheduling.patterns", "Schedule Patterns",
            "Manage weekly and rotating schedule patterns.", workspace.Id, workshiftSchedulesGroup.Id,
            "CalendarRange", "/scheduling/patterns", null, MenuType.InternalLink, 30, true, true, true, false, false,
            ["scheduling.patterns.read"], legacyPlacement: (administration.Id, administrationMenu.Id, 130));
        EnsureItem(SchedulingAdminId, "scheduling.administration", "Schedule Administration",
            "Assign and publish company schedules.", workspace.Id, workshiftSchedulesGroup.Id, "CalendarRange",
            "/scheduling/administration", null, MenuType.InternalLink, 40, true, true, true, false, false,
            ["scheduling.schedules.read"], legacyPlacement: (administration.Id, administrationMenu.Id, 140));
        EnsureItem(MyScheduleId, "scheduling.mine", "My Schedule", "View your published work and rest days.",
            workspace.Id, workshiftSchedulesGroup.Id, "CalendarDays", "/scheduling/mine", null,
            MenuType.InternalLink, 50, true, true, true, false, false, ["scheduling.mine.read"],
            legacyPlacement: (workspace.Id, null, 100));
        EnsureItem(ScheduleChangesId, "scheduling.changes", "Change Schedule", "Request future schedule changes.",
            workspace.Id, workshiftSchedulesGroup.Id, "CalendarRange", "/scheduling/changes", null,
            MenuType.InternalLink, 60, true, true, true, false, false, ["scheduling.changes.read"],
            legacyPlacement: (workspace.Id, null, 110));
        var timekeepingGroup = EnsureItem(new Guid("9f1a0a10-0117-4a01-8a01-000000000117"), "timekeeping", "Timekeeping",
            "Attendance logs and authorizations.", workspace.Id, null, "Fingerprint", null, null,
            MenuType.Group, 65, true, true, false, false, false, []);
        EnsureItem(new Guid("9f1a0a10-0118-4a01-8a01-000000000118"), "timekeeping.overview", "Attendance Overview",
            "Review pending applications and approved attendance exceptions.", workspace.Id, timekeepingGroup.Id,
            "CalendarDays", "/timekeeping/overview", null, MenuType.InternalLink, 10, true, true, true, false,
            false, ["timekeeping.applications.read"]);
        EnsureItem(RawAttendanceLogsId, "timekeeping.attendance", "Biometrics Data",
            "Review raw biometric attendance transactions.", workspace.Id, timekeepingGroup.Id,
            "Fingerprint", "/timekeeping/attendance", null, MenuType.InternalLink, 70, true, true, true, false,
            false, ["timekeeping.attendance.read"], legacyLabel: "Raw Attendance Logs",
            legacyPlacement: (workspace.Id, workshiftSchedulesGroup.Id, 70));
        EnsureItem(new Guid("9f1a0a10-0115-4a01-8a01-000000000115"), "timekeeping.applications", "Attendance Applications",
            "Review attendance applications in your company scope.", workspace.Id, timekeepingGroup.Id,
            "ClipboardCheck", "/timekeeping/applications", null, MenuType.InternalLink, 80, true, true, true, false,
            false, ["timekeeping.applications.read"], legacyPlacement: (workspace.Id, workshiftSchedulesGroup.Id, 80));
        EnsureItem(new Guid("9f1a0a10-0116-4a01-8a01-000000000116"), "timekeeping.applications.mine", "My Attendance Applications",
            "File and track your attendance applications.", workspace.Id, selfService.Id,
            "ClipboardCheck", "/timekeeping/my-applications", null, MenuType.InternalLink, 90, true, true, true, false,
            false, ["timekeeping.applications.mine"]);

        var navigationGroup = EnsureItem(NavigationGroupId, "navigation", "Navigation",
            "Menu sections, items, permissions and ordering.", workspace.Id, null, "ListTree", null, null,
            MenuType.Group, 60, true, true, false, false, false, []);
        EnsureItem(NavigationMenusId, "navigation.menus", "Menu Items",
            "Configure menu sections, items, permissions and ordering.", workspace.Id, navigationGroup.Id,
            "ListTree", "/navigation/menus", null, MenuType.InternalLink, 10, true, true, true, false, true,
            ["navigation.menus.read"], legacyPlacement: (administration.Id, administrationMenu.Id, 60));

        EnsureItem(UsersId, "identity.users", "Users",
            "Manage user accounts, status, role scopes, and sessions.", administration.Id, administrationMenu.Id,
            "Users", "/users", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["identity.users.read"]);
        EnsureItem(RolesId, "identity.roles", "Roles", "Create roles and configure assigned permissions.",
            administration.Id, administrationMenu.Id, "ShieldCheck", "/identity/roles", null,
            MenuType.InternalLink, 20, true, true, true, false, false, ["identity.roles.read"]);
        EnsureItem(PermissionsId, "identity.permissions", "Permission", "Browse registered permission codes.",
            administration.Id, administrationMenu.Id, "KeyRound", "/identity/permissions", null,
            MenuType.InternalLink, 30, true, true, true, false, false, ["identity.permissions.read"],
            legacyLabel: "Permissions");
        EnsureItem(ServiceAccountsId, "identity.service-accounts", "Service Accounts",
            "Manage integration credentials and scoped permissions.", administration.Id, administrationMenu.Id,
            "Bot", "/identity/service-accounts", null, MenuType.InternalLink, 40, true, true, true, false, false,
            ["identity.services.manage"], legacyLabel: "Service accounts");
        EnsureItem(IdentityAuditId, "identity.audit", "Audit Log",
            "Inspect authentication and administration events.", administration.Id, administrationMenu.Id,
            "ScrollText", "/identity/audit", null, MenuType.InternalLink, 50, true, true, true, false, false,
            ["identity.audit.read"], legacyLabel: "Audit log");

        await db.SaveChangesAsync(ct);
    }
}

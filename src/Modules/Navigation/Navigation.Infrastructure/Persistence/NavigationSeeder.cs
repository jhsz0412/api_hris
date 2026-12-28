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
            string[] permissions)
        {
            var existing = items.SingleOrDefault(i => i.Id == id) ??
                items.SingleOrDefault(i => string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;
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

        EnsureItem(EmployeesId, "organization.employees", "Employees", "Find employees by name or number.",
            workspace.Id, null, "ContactRound", "/organization/employees", null, MenuType.InternalLink, 20,
            true, true, true, false, false, ["employees.read"]);
        EnsureItem(CompaniesId, "organization.companies", "Companies", "Manage company configuration.",
            workspace.Id, null, "Building2", "/organization/companies", null, MenuType.InternalLink, 60,
            true, true, true, false, false, ["companies.read"]);
        EnsureItem(DepartmentsId, "organization.departments", "Departments", "Browse organizational departments.",
            workspace.Id, null, "Building2", "/organization/departments", null, MenuType.InternalLink, 30,
            true, true, true, false, false, ["departments.read"]);
        EnsureItem(PositionsId, "organization.positions", "Positions", "Browse positions in the organization.",
            workspace.Id, null, "BriefcaseBusiness", "/organization/positions", null, MenuType.InternalLink, 40,
            true, true, true, false, false, ["positions.read"]);
        EnsureItem(EmploymentClassificationsId, "organization.employment-classifications",
            "Employment classifications", "Configure employment types, statuses and status transitions.",
            workspace.Id, null, "Tags", "/organization/employment-classifications", null, MenuType.InternalLink, 50,
            true, true, true, false, false, ["employment.read"]);
        EnsureItem(ApprovalInboxId, "approvals.inbox", "My Approval Inbox", "Review assigned approval tasks and decision history.",
            workspace.Id, null, "ListTree", "/approvals/inbox", null, MenuType.InternalLink, 70,
            true, true, true, false, false, ["approvals.inbox.read"]);
        EnsureItem(LeaveBalancesId, "leave.balances", "My Balances", "Review your leave balances.",
            workspace.Id, null, "Wallet", "/leave/balances", null, MenuType.InternalLink, 80,
            true, true, true, false, false, ["leave.balances.read"]);
        EnsureItem(MyLeaveId, "leave.applications", "My Leave", "Prepare leave applications and view their details.",
            workspace.Id, null, "CalendarDays", "/leave/applications", null, MenuType.InternalLink, 90,
            true, true, true, false, false, ["leave.applications.read"]);
        EnsureItem(MyScheduleId, "scheduling.mine", "My Schedule", "View your published work and rest days.",
            workspace.Id, null, "CalendarDays", "/scheduling/mine", null, MenuType.InternalLink,
            100, true, true, true, false, false, ["scheduling.mine.read"]);
        EnsureItem(ScheduleChangesId, "scheduling.changes", "Change Schedule", "Request future schedule changes.",
            workspace.Id, null, "CalendarRange", "/scheduling/changes", null, MenuType.InternalLink,
            110, true, true, true, false, false, ["scheduling.changes.read"]);

        var administrationMenu = EnsureItem(AdministrationMenuId, "administration", "Administration",
            "Identity, security and navigation configuration.", administration.Id, null, "Settings2", null, null,
            MenuType.Group, 10, true, true, false, false, true, []);

        EnsureItem(UsersId, "identity.users", "Users",
            "Manage user accounts, status, role scopes, and sessions.", administration.Id, administrationMenu.Id,
            "Users", "/users", null, MenuType.InternalLink, 10, true, true, true, false, false,
            ["identity.users.read"]);
        EnsureItem(RolesId, "identity.roles", "Roles", "Create roles and configure assigned permissions.",
            administration.Id, administrationMenu.Id, "ShieldCheck", "/identity/roles", null,
            MenuType.InternalLink, 20, true, true, true, false, false, ["identity.roles.read"]);
        EnsureItem(PermissionsId, "identity.permissions", "Permissions", "Browse registered permission codes.",
            administration.Id, administrationMenu.Id, "KeyRound", "/identity/permissions", null,
            MenuType.InternalLink, 30, true, true, true, false, false, ["identity.permissions.read"]);
        EnsureItem(ServiceAccountsId, "identity.service-accounts", "Service accounts",
            "Manage integration credentials and scoped permissions.", administration.Id, administrationMenu.Id,
            "Bot", "/identity/service-accounts", null, MenuType.InternalLink, 40, true, true, true, false, false,
            ["identity.services.manage"]);
        EnsureItem(IdentityAuditId, "identity.audit", "Audit log",
            "Inspect authentication and administration events.", administration.Id, administrationMenu.Id,
            "ScrollText", "/identity/audit", null, MenuType.InternalLink, 50, true, true, true, false, false,
            ["identity.audit.read"]);
        EnsureItem(NavigationMenusId, "navigation.menus", "Menu Items",
            "Configure menu sections, items, permissions and ordering.", administration.Id, administrationMenu.Id,
            "ListTree", "/navigation/menus", null, MenuType.InternalLink, 60, true, true, true, false, true,
            ["navigation.menus.read"]);
        EnsureItem(ApprovalWorkflowsId, "approvals.workflows", "Approval Workflows",
            "Configure company approval workflows and preview routing.", administration.Id, administrationMenu.Id,
            "ListTree", "/approvals/workflows", null, MenuType.InternalLink, 70, true, true, true, false, false,
            ["approvals.workflows.read"]);
        EnsureItem(LeavePoliciesId, "leave.policies", "Leave Types",
            "Configure company leave policies and employment eligibility.", administration.Id, administrationMenu.Id,
            "CalendarDays", "/leave/policies", null, MenuType.InternalLink, 80, true, true, true, false, false,
            ["leave.policies.read"]);
        EnsureItem(LeaveCalendarId, "leave.calendar", "Working Calendar",
            "Configure company workweeks and holiday calendars.", administration.Id, administrationMenu.Id,
            "CalendarRange", "/leave/calendar", null, MenuType.InternalLink, 90, true, true, true, false, false,
            ["leave.calendar.read"]);
        EnsureItem(LeaveBalancesAdminId, "leave.balances.admin", "Leave Balances",
            "Manage company leave periods, opening balances, adjustments and history.", administration.Id,
            administrationMenu.Id, "Wallet", "/leave/balances/admin", null, MenuType.InternalLink, 100, true, true,
            true, false, false, ["leave.balances.manage"]);
        EnsureItem(LeaveAdministrationId, "leave.administration", "Leave Administration", "Review company leave and manage cancellations.",
            administration.Id, administrationMenu.Id, "CalendarRange", "/leave/administration", null, MenuType.InternalLink, 110,
            true, true, false, false, false, ["leave.administration.read"]);

        EnsureItem(SchedulingShiftsId, "scheduling.shifts", "Shift Definitions", "Manage company shifts and breaks.",
            administration.Id, administrationMenu.Id, "CalendarRange", "/scheduling/shifts", null,
            MenuType.InternalLink, 120, true, true, true, false, false, ["scheduling.shifts.read"]);

        EnsureItem(SchedulingPatternsId, "scheduling.patterns", "Schedule Patterns", "Manage weekly and rotating schedule patterns.",
            administration.Id, administrationMenu.Id, "CalendarRange", "/scheduling/patterns", null,
            MenuType.InternalLink, 130, true, true, true, false, false, ["scheduling.patterns.read"]);

        EnsureItem(SchedulingAdminId, "scheduling.administration", "Schedule Administration", "Assign and publish company schedules.",
            administration.Id, administrationMenu.Id, "CalendarRange", "/scheduling/administration", null,
            MenuType.InternalLink, 140, true, true, true, false, false, ["scheduling.schedules.read"]);
        await db.SaveChangesAsync(ct);
    }
}

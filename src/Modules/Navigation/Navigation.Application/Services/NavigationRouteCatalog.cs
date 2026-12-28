namespace Navigation.Application.Services;

public static class NavigationRouteCatalog
{
    public static readonly string[] Routes =
    [
        "/dashboard",
        "/account",
        "/users",
        "/identity/roles",
        "/identity/permissions",
        "/identity/service-accounts",
        "/identity/audit",
        "/organization/employees",
        "/organization/companies",
        "/organization/departments",
        "/organization/positions",
        "/organization/employment-classifications",
        "/navigation/menus",
        "/approvals/workflows",
        "/approvals/inbox",
        "/leave/policies",
        "/leave/calendar",
        "/leave/balances",
        "/leave/balances/admin",
        "/leave/applications",
        "/leave/administration",
        "/scheduling/shifts",
        "/scheduling/patterns",
        "/scheduling/administration",
        "/scheduling/mine",
        "/scheduling/calendar",
        "/scheduling/changes",
        "/timekeeping/attendance",
        "/personnel/overview",
        "/personnel/contracts",
        "/personnel/movements",
        "/personnel/history",
        "/personnel/contract-types",
        "/personnel/movement-types",
        "/employee-relations/reference-data",
        "/recruitment/settings",
        "/recruitment/manpower",
        "/recruitment/my-manpower",
        "/employee-relations/code-of-conduct",
        "/employee-relations/incidents",
        "/employee-relations/cases",
        "/employee-relations/notices",
        "/employee-relations/my-notices",
        "/employee-relations/investigations",
        "/employee-relations/decisions",
        "/employee-relations/actions",
        "/employee-relations/overview",
        "/employee-relations/case-history"
    ];

    public static bool IsRegistered(string route) => Routes.Contains(route, StringComparer.Ordinal);
}

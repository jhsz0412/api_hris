using Identity.Application.Interfaces;
using Identity.Application.DTOs;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;
using Organization.Infrastructure.Persistence;

namespace HrisSys.Api.Authorization;

public sealed class CompanyAccess(CurrentAccess current) : ICompanyContext
{
    public Guid? CompanyId => current.CompanyId;
    public IReadOnlyCollection<Guid> ReadCompanyIds => current.SelectedCompanyIds;
    public bool RequiresExplicitWriteCompany => current.SelectedCompanyIds.Length > 1;
    public HashSet<Guid> Memberships { get; } = [];
    private IReadOnlyList<Grant> allGrants = [];
    public bool CanReadCompany(Guid id) => !current.MustChangePassword && (current.GroupRead || Memberships.Contains(id));
    public bool CanWriteCompany(Guid id) => !current.MustChangePassword && (current.GroupWrite || Memberships.Contains(id));
    public bool CanManageEmployment(Guid id) => CanManage(id, "employees.manage");
    public bool CanManageCompany(Guid id) => CanManage(id, "companies.manage");
    private IEnumerable<Grant> EffectiveGrants => allGrants.Concat(current.Grants);
    internal bool HasCompanyGrant(Guid companyId, string permission) =>
        EffectiveGrants.Any(g => g.CompanyId == companyId && g.Permission == permission && g.ScopeType == ScopeType.Organization);
    internal Guid[] GrantedCompanyIds(string permission) =>
        EffectiveGrants.Where(g => g.Permission == permission && g.ScopeType == ScopeType.Organization)
            .Select(g => g.CompanyId).Distinct().ToArray();
    private bool CanManage(Guid id, string permission) => !current.MustChangePassword && (current.GroupWrite ||
        Memberships.Contains(id) && EffectiveGrants.Any(g => g.CompanyId == id && g.ScopeType == ScopeType.Organization && g.Permission == permission));

    public async Task SelectAsync(HttpContext http, CancellationToken ct)
    {
        var db = http.RequestServices.GetRequiredService<IdentityDbContext>();
        allGrants = current.Grants;
        var isService = !current.SessionId.HasValue;
        var memberships = await db.CompanyMemberships.AsNoTracking()
            .Where(m => m.PrincipalId == current.Id && m.IsService == isService && m.IsActive).ToListAsync(ct);
        var organization = http.RequestServices.GetService<OrganizationDbContext>();
        var activeCompanies = organization is null ? [] : await organization.Companies.IgnoreQueryFilters()
            .Where(c => c.IsActive).Select(c => c.Id).ToArrayAsync(ct);
        foreach (var membership in memberships.Where(m => activeCompanies.Contains(m.CompanyId))) Memberships.Add(membership.CompanyId);
        var authenticatedEmployeeId = current.EmployeeId;
        // Oversight is explicitly granted, and its source membership must still be active.
        current.GroupRead = current.Grants.Any(g => g.Permission == CompanySecurity.GroupRead &&
            g.ScopeType == ScopeType.Organization && Memberships.Contains(g.CompanyId));
        current.GroupWrite = current.Grants.Any(g => g.Permission == CompanySecurity.GroupWrite &&
            g.ScopeType == ScopeType.Organization && Memberships.Contains(g.CompanyId));
        var isRead = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);
        var explicitHeader = http.Request.Headers["X-Company-Id"];
        var explicitCompany = explicitHeader.Count == 1 && Guid.TryParse(explicitHeader[0], out var explicitId)
            ? explicitId : (Guid?)null;
        var selectedHeader = http.Request.Headers["X-Company-Ids"];
        var selected = selectedHeader.Count > 0
            ? selectedHeader.SelectMany(value => (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .Select(value => Guid.TryParse(value, out var parsed) ? parsed : Guid.Empty).ToArray()
            : explicitCompany is Guid legacy ? [legacy] : [];
        var validSelection = selected.Length is > 0 and <= 100 && selected.All(id => id != Guid.Empty) && selected.Distinct().Count() == selected.Length &&
            selected.All(id => (CanReadCompany(id) || CanWriteCompany(id)) && activeCompanies.Contains(id));
        if (!validSelection) selected = [];
        if (!isRead)
        {
            // Mutations always execute in one explicitly named, authorized company.
            if (explicitCompany is not Guid writeCompany || !CanWriteCompany(writeCompany) || !activeCompanies.Contains(writeCompany) ||
                selected.Length > 1 || selected.Length == 1 && selected[0] != writeCompany)
                selected = [];
            else selected = [writeCompany];
        }
        current.SelectedCompanyIds = selected;
        var membershipEmployeeByCompany = memberships.Where(m => activeCompanies.Contains(m.CompanyId) && m.EmployeeId.HasValue)
            .ToDictionary(m => m.CompanyId, m => m.EmployeeId!.Value);
        current.EmployeeByCompany = membershipEmployeeByCompany.Where(pair => selected.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var activeDepartments = new Dictionary<Guid, Guid>();
        current.DefaultCompanyId = null;
        if (organization is not null && membershipEmployeeByCompany.Count > 0)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var employeeIds = membershipEmployeeByCompany.Values.ToArray();
            var membershipCompanies = membershipEmployeeByCompany.Keys.ToArray();
            var activeEmployees = (await (from e in organization.Employees.IgnoreQueryFilters()
                join status in organization.EmploymentStatuses.IgnoreQueryFilters() on e.EmploymentStatusId equals status.Id
                where employeeIds.Contains(e.Id) && membershipCompanies.Contains(e.CompanyId) && !e.IsArchived && status.AllowsAccess && e.CurrentEmploymentStartDate <= today &&
                    (e.SeparationDate == null || e.SeparationDate >= today)
                select new { e.CompanyId, e.Id, e.DepartmentId }).ToArrayAsync(ct))
                .Where(employee => membershipEmployeeByCompany.TryGetValue(employee.CompanyId, out var assignedEmployeeId) &&
                    assignedEmployeeId == employee.Id).ToArray();
            var defaultEmployment = authenticatedEmployeeId is Guid linkedEmployee
                ? activeEmployees.FirstOrDefault(employee => employee.Id == linkedEmployee)
                : null;
            current.DefaultCompanyId = defaultEmployment?.CompanyId ?? activeEmployees
                .OrderBy(employee => employee.CompanyId).Select(employee => (Guid?)employee.CompanyId).FirstOrDefault();
            if (current.EmployeeByCompany.Keys.Any(company => activeEmployees.All(employee => employee.CompanyId != company)))
                selected = [];
            else
            {
                var selectedEmployees = activeEmployees.Where(employee => selected.Contains(employee.CompanyId)).ToArray();
                current.EmployeeByCompany = selectedEmployees.ToDictionary(employee => employee.CompanyId, employee => employee.Id);
                activeDepartments = selectedEmployees.ToDictionary(employee => employee.CompanyId, employee => employee.DepartmentId);
            }
        }
        current.SelectedCompanyIds = selected;
        current.EmployeeByCompany = current.EmployeeByCompany.Where(pair => selected.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        current.CompanyId = explicitCompany is Guid explicitIdValue && selected.Contains(explicitIdValue)
            ? explicitIdValue : selected.FirstOrDefault() is var first && first != Guid.Empty ? first : null;
        if (current.CompanyId is Guid selectedCompany) http.Items["CompanyId"] = selectedCompany;
        else http.Items.Remove("CompanyId");
        current.Grants = current.Grants.Where(g => selected.Contains(g.CompanyId) && Memberships.Contains(g.CompanyId)).ToArray();
        if (current.GroupRead) current.Grants = [.. current.Grants, .. selected.Select(company => new Grant(CompanySecurity.GroupRead, ScopeType.Organization, null) { CompanyId = company })];
        if (current.GroupWrite) current.Grants = [.. current.Grants, .. selected.Select(company => new Grant(CompanySecurity.GroupWrite, ScopeType.Organization, null) { CompanyId = company })];
        // Only explicit group oversight expands into the known system read/write permission sets.
        var oversight = AdministrationService.InitialPermissions.Where(code =>
            !code.StartsWith("recruitment.compensation.", StringComparison.Ordinal) &&
            !code.StartsWith("recruitment.candidate-notes.", StringComparison.Ordinal) &&
            (current.GroupRead && (code.EndsWith(".read", StringComparison.Ordinal) || code == "employees.private") ||
             current.GroupWrite && code.EndsWith(".manage", StringComparison.Ordinal)));
        current.Grants = [.. current.Grants, .. selected.SelectMany(company => oversight.Select(code => new Grant(code, ScopeType.Organization, null)
            { CompanyId = company }))];
        current.Roles = selected.Length > 0
            ? await db.UserRoles.Where(a => a.UserId == current.Id && selected.Contains(a.CompanyId) && a.Role.IsActive && a.Scopes.Any())
                .Select(a => a.Role.Name).Distinct().ToArrayAsync(ct) : [];
        current.EmployeeId = current.CompanyId is Guid primary && current.EmployeeByCompany.TryGetValue(primary, out var employee) ? employee : null;
        current.DepartmentId = current.CompanyId is Guid departmentCompany && activeDepartments.TryGetValue(departmentCompany, out var department)
            ? department : null;
    }

    public static async Task GuardAsync(HttpContext http, RequestDelegate next)
    {
        if (http.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null || http.User.Identity?.IsAuthenticated != true)
        { await next(http); return; }
        var path = http.Request.Path.Value?.ToLowerInvariant() ?? "";
        var bootstrap = path is "/api/users/me" or "/api/users/logout" or "/api/users/logout-all" or
            "/api/users/change-password" or "/api/users/sessions" or "/api/companies/available" ||
            path.StartsWith("/api/users/sessions/") || path is "/api/mfa/remove" or "/api/mfa/recovery-codes/regenerate";
        var access = http.RequestServices.GetRequiredService<CurrentAccess>();
        var readRequest = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);
        if (!bootstrap && access.CompanyId is null)
        { http.Response.StatusCode = 403; return; }
        if (!bootstrap && !readRequest && access.SelectedCompanyIds.Length != 1)
        { http.Response.StatusCode = 400; return; }
        // These endpoints mutate/read identities shared by every company.
        var global = !bootstrap && (path.StartsWith("/api/service-accounts") || (path.StartsWith("/api/permissions") && !HttpMethods.IsGet(http.Request.Method)) ||
            path.StartsWith("/api/identity/audit") || path.StartsWith("/api/sso/providers") || path.Contains("/provision/") || path.StartsWith("/api/mfa/admin") ||
            (path.StartsWith("/api/users/") && !path.EndsWith("/roles") && !HttpMethods.IsGet(http.Request.Method)) ||
            (path == "/api/users" && !HttpMethods.IsGet(http.Request.Method)) || path.Contains("/sessions"));
        if (global && !(readRequest ? access.GroupRead : access.GroupWrite))
        { http.Response.StatusCode = 403; return; }
        await next(http);
    }
}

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
    public HashSet<Guid> Memberships { get; } = [];
    private IReadOnlyList<Grant> allGrants = [];
    public bool CanReadCompany(Guid id) => !current.MustChangePassword && (current.GroupRead || Memberships.Contains(id));
    public bool CanWriteCompany(Guid id) => !current.MustChangePassword && (current.GroupWrite || Memberships.Contains(id));
    public bool CanManageEmployment(Guid id) => CanManage(id, "employees.manage");
    public bool CanManageCompany(Guid id) => CanManage(id, "companies.manage");
    private bool CanManage(Guid id, string permission) => !current.MustChangePassword && (current.GroupWrite ||
        Memberships.Contains(id) && allGrants.Any(g => g.CompanyId == id && g.ScopeType == ScopeType.Organization && g.Permission == permission));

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
        // Oversight is explicitly granted, and its source membership must still be active.
        current.GroupRead = current.Grants.Any(g => g.Permission == CompanySecurity.GroupRead &&
            g.ScopeType == ScopeType.Organization && Memberships.Contains(g.CompanyId));
        current.GroupWrite = current.Grants.Any(g => g.Permission == CompanySecurity.GroupWrite &&
            g.ScopeType == ScopeType.Organization && Memberships.Contains(g.CompanyId));
        var selected = http.Request.Headers["X-Company-Id"];
        if (selected.Count == 1 && Guid.TryParse(selected[0], out var id) &&
            (CanReadCompany(id) || CanWriteCompany(id)) && organization is not null &&
            await organization.Companies.IgnoreQueryFilters().AnyAsync(c => c.Id == id && c.IsActive, ct))
        {
            current.CompanyId = id;
            http.Items["CompanyId"] = id;
        }
        current.Grants = current.Grants.Where(g => g.CompanyId == current.CompanyId && Memberships.Contains(g.CompanyId)).ToArray();
        if (current.GroupRead) current.Grants = [.. current.Grants, new(CompanySecurity.GroupRead, ScopeType.Organization, null)];
        if (current.GroupWrite) current.Grants = [.. current.Grants, new(CompanySecurity.GroupWrite, ScopeType.Organization, null)];
        // Only explicit group oversight expands into the known system read/write permission sets.
        var oversight = AdministrationService.InitialPermissions.Where(code =>
            current.GroupRead && (code.EndsWith(".read", StringComparison.Ordinal) || code == "employees.private") ||
            current.GroupWrite && code.EndsWith(".manage", StringComparison.Ordinal));
        current.Grants = [.. current.Grants, .. oversight.Select(code => new Grant(code, ScopeType.Organization, null)
            { CompanyId = current.CompanyId ?? Guid.Empty })];
        current.Roles = current.CompanyId is Guid company
            ? await db.UserRoles.Where(a => a.UserId == current.Id && a.CompanyId == company && a.Role.IsActive && a.Scopes.Any())
                .Select(a => a.Role.Name).Distinct().ToArrayAsync(ct) : [];
        current.EmployeeId = memberships.SingleOrDefault(m => m.CompanyId == current.CompanyId)?.EmployeeId;
        current.DepartmentId = null;
        if (current.EmployeeId is Guid employee && organization is not null)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            current.DepartmentId = await (from e in organization.Employees
                join status in organization.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where e.Id == employee && !e.IsArchived && status.AllowsAccess && e.CurrentEmploymentStartDate <= today &&
                    (e.SeparationDate == null || e.SeparationDate >= today)
                select (Guid?)e.DepartmentId).SingleOrDefaultAsync(ct);
            if (current.DepartmentId is null)
            {
                current.CompanyId = null; current.Grants = []; current.Roles = [];
                http.Items.Remove("CompanyId");
            }
        }
        if (current.DepartmentId is null) current.EmployeeId = null;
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
        if (!bootstrap && access.CompanyId is null)
        { http.Response.StatusCode = 403; return; }
        // These endpoints mutate/read identities shared by every company.
        var global = !bootstrap && (path.StartsWith("/api/service-accounts") || (path.StartsWith("/api/permissions") && !HttpMethods.IsGet(http.Request.Method)) ||
            path.StartsWith("/api/identity/audit") || path.StartsWith("/api/sso/providers") || path.Contains("/provision/") || path.StartsWith("/api/mfa/admin") ||
            (path.StartsWith("/api/users/") && !path.EndsWith("/roles") && !HttpMethods.IsGet(http.Request.Method)) ||
            (path == "/api/users" && !HttpMethods.IsGet(http.Request.Method)) || path.Contains("/sessions"));
        var read = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);
        if (global && !(read ? access.GroupRead : access.GroupWrite))
        { http.Response.StatusCode = 403; return; }
        await next(http);
    }
}

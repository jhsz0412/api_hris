using System.Security.Claims;
using Approvals.Application;
using Benefits.Application;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Performance.Application;
using Overtime.Application;
using Timekeeping.Application;

namespace HrisSys.Api.Authorization;

internal static class TokenAccess
{
    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var identity = (ClaimsIdentity)context.Principal!.Identity!;
        var http = context.HttpContext;
        var services = http.RequestServices;
        var ct = http.RequestAborted;
        if (!Guid.TryParse(identity.FindFirst("sub")?.Value, out var id))
        {
            context.Fail("Invalid subject.");
            return;
        }

        var access = services.GetRequiredService<CurrentAccess>();
        access.Id = id;
        try
        {
            switch (identity.FindFirst("principal_type")?.Value)
            {
                case "human" when Guid.TryParse(identity.FindFirst("sid")?.Value, out var sid)
                    && long.TryParse(identity.FindFirst("auth_time")?.Value, out var seconds)
                    && seconds is >= 0 and <= 253402300799:
                    var profile = await services.GetRequiredService<AccountService>().ValidateAsync(id, sid, ct);
                    if (profile == null) { context.Fail("Invalid session."); return; }
                    access.SessionId = sid;
                    access.AuthenticatedAtUtc = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
                    access.Username = profile.Username;
                    access.EmployeeId = profile.EmployeeId;
                    access.DepartmentId = profile.DepartmentId;
                    access.MustChangePassword = profile.MustChangePassword;
                    access.Roles = profile.Roles;
                    access.Grants = profile.Grants;
                    break;
                case "service" when Guid.TryParse(identity.FindFirst("credential_id")?.Value, out var credential):
                    var grants = await services.GetRequiredService<ServiceAccountService>().ValidateAsync(id, credential, ct);
                    if (grants == null) { context.Fail("Invalid service credential."); return; }
                    access.Grants = grants;
                    break;
                default:
                    context.Fail("Invalid principal.");
                    return;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            context.NoResult();
            return;
        }

        http.Items[CurrentAccess.HttpContextKey] = access;
        await services.GetRequiredService<CompanyAccess>().SelectAsync(http, ct);
        foreach (var claim in identity.Claims.Where(c => c.Type is "role" or "permission" or "name" or "employeeId" or "departmentId" or "mustChange").ToArray())
            identity.RemoveClaim(claim);
        identity.AddClaim(new("name", access.Username));
        if (access.MustChangePassword) identity.AddClaim(new("mustChange", "true"));
        if (access.EmployeeId is Guid employee) identity.AddClaim(new("employeeId", employee.ToString()));
        if (access.DepartmentId is Guid department) identity.AddClaim(new("departmentId", department.ToString()));
        foreach (var role in access.Roles) identity.AddClaim(new("role", role));
        foreach (var code in access.Grants.Where(g =>
                         g.Permission is "identity.users.read" or "employees.read" or "employees.private" or
                             "employees.history.read" or "employees.documents.read" or "employees.identifiers.read" or
                             "employees.documents.verify" or "employees.documents.requirements.manage" or
                             "employees.documents.self.read" or "employees.documents.self.manage" or
                             ApprovalPermissions.InboxRead or ApprovalPermissions.Decide or
                             TimekeepingPermissions.AttendanceRead or
                             PerformancePermissions.Own or PerformancePermissions.EvaluationsRead or
                             PerformancePermissions.PlansRead or PerformancePermissions.PlansManage or
                             BenefitsPermissions.PlansRead or BenefitsPermissions.PlansManage or
                             BenefitsPermissions.ProvidersRead or BenefitsPermissions.ProvidersManage or
                             BenefitsPermissions.EmployeesRead or BenefitsPermissions.EmployeesManage or
                             BenefitsPermissions.MembershipsRead or BenefitsPermissions.MembershipsManage or
                             BenefitsPermissions.EnrollmentsRead or BenefitsPermissions.EnrollmentsManage or
                             BenefitsPermissions.EntitlementsRead or BenefitsPermissions.EntitlementsManage or
                             BenefitsPermissions.RequestsRead or BenefitsPermissions.RequestsManage or
                             BenefitsPermissions.SettlementManage or
                             BenefitsPermissions.OverviewRead or BenefitsPermissions.HandoffRead or
                             BenefitsPermissions.HandoffManage or
                             BenefitsPermissions.SensitiveRead or BenefitsPermissions.SelfOwn or
                             OvertimePermissions.RequestsRead or OvertimePermissions.RequestsManage or OvertimePermissions.ExceptionsManage or
                             OvertimePermissions.RequestsReview or OvertimePermissions.VerificationRead or
                             OvertimePermissions.VerificationManage or OvertimePermissions.VerificationReview or
                             OvertimePermissions.CompensationRead or OvertimePermissions.CompensationManage or
                             OvertimePermissions.PayrollManage or OvertimePermissions.CtoReconcile or OvertimePermissions.SelfOwn or
                             OvertimePermissions.OverviewRead or OvertimePermissions.HistoryRead
                             ? access.HasPermissionForEverySelectedCompany(g.Permission)
                             : access.HasGlobal(g.Permission))
                     .Select(g => g.Permission).Distinct())
            identity.AddClaim(new("permission", code));
    }
}

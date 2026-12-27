using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;

namespace HrisSys.Api.Integrations;

[ApiController, Route("api/company-memberships")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CompanyMembershipsController(IdentityDbContext db, OrganizationDbContext organization, CurrentAccess actor) : ControllerBase
{
    public sealed record MembershipRequest(bool IsActive, Guid? EmployeeId);

    [HttpGet, Authorize(Policy = "permission:identity.users.read")]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (!actor.HasGlobal("identity.users.read") || actor.CompanyId is null) return Forbid();
        return Ok(await db.CompanyMemberships.AsNoTracking().Where(m => m.CompanyId == actor.CompanyId)
            .OrderBy(m => m.PrincipalId).ToArrayAsync(ct));
    }

    [HttpPut("{principalId:guid}"), Authorize(Policy = "permission:identity.group.write")]
    public async Task<IActionResult> Put(Guid principalId, [FromQuery] bool isService, MembershipRequest request, CancellationToken ct)
    {
        if (!actor.GroupWrite || actor.CompanyId is not Guid company || principalId == actor.Id) return Forbid();
        var exists = isService ? await db.ServiceAccounts.AnyAsync(a => a.Id == principalId, ct)
            : await db.Users.AnyAsync(u => u.Id == principalId, ct);
        if (!exists) return NotFound();
        if (request.EmployeeId is Guid employee && (isService ||
            !await organization.Employees.AnyAsync(e => e.Id == employee && e.CompanyId == company && !e.IsArchived, ct)))
            return BadRequest("Choose an employment in the selected company.");
        var membership = await db.CompanyMemberships.SingleOrDefaultAsync(m => m.PrincipalId == principalId &&
            m.CompanyId == company && m.IsService == isService, ct);
        if (membership is null)
        {
            membership = new CompanyMembership { PrincipalId = principalId, CompanyId = company, IsService = isService };
            db.CompanyMemberships.Add(membership);
        }
        membership.IsActive = request.IsActive;
        membership.EmployeeId = request.EmployeeId;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}

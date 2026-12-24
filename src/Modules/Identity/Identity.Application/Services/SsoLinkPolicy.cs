using Identity.Domain.Entities;

namespace Identity.Application.Services;

public static class SsoLinkPolicy
{
    public static bool CanAttach(User target, Guid actorId, bool provisioning, bool hasRole,
        bool hasPassword, bool hasLogin, bool identityInUse)
    {
        if (!target.IsActive || identityInUse || actorId == Guid.Empty) return false;
        if (!provisioning) return actorId == target.Id;

        // Administrators can bootstrap an unassigned external-only user, never add a
        // credential to an existing account or one with any role (including system roles).
        return actorId != target.Id && target.Id != AdministrationService.AdministratorId &&
            !hasRole && !hasPassword && !hasLogin;
    }
}

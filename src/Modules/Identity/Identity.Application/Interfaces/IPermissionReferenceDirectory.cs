namespace Identity.Application.Interfaces;

public interface IPermissionReferenceDirectory
{
    Task<bool> IsReferencedByNavigationAsync(string permissionCode, CancellationToken ct);
}

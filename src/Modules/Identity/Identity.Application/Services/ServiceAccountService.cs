using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class ServiceAccountService(IServiceAccountRepository accounts,
    IPasswordService passwords, ITokenService tokens, IEmployeeDirectory employees, CurrentAccess? currentAccess = null)
{
    private const string AllowedPermission = "identity.users.read";

    public async Task<PageResult<ServiceAccountResponse>> ListAsync(PageQuery page, CancellationToken ct)
    {
        if (page.Page is < 1 or > 1000000 || page.PageSize is < 1 or > 100)
            throw new ArgumentException("Use a positive page and a page size of 1 to 100.");
        var result = await accounts.ListAsync(page, ct);
        return new(result.Items.Select(Describe).ToArray(), result.Total);
    }

    public async Task<ServiceAccountDetails> GetAsync(Guid id, CancellationToken ct)
    {
        var account = await accounts.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        var credentials = await accounts.CredentialHistoryAsync(id, ct);
        var permissions = await accounts.PermissionsAsync(id, ct);
        return new(Describe(account), credentials, permissions.SelectMany(p => p.Scopes)
            .Where(s => currentAccess is null || s.CompanyId == currentAccess.CompanyId)
            .Select(s => new ServicePermissionGrant(s.PermissionId, s.ScopeType, s.DepartmentId) { CompanyId = s.CompanyId }).ToArray());
    }

    public async Task<IssuedServiceCredential> CreateAsync(Guid actor, CreateServiceAccountRequest request, CancellationToken ct)
    {
        var (account, credential, secret) = await ChangeAsync("ServiceAccountCreated", actor, async () =>
        {
            await CheckOwnerAsync(request.OwnerUserId, ct);
            var account = new ServiceAccount(request.Name, request.Description, request.OwnerUserId, request.ExpiresAtUtc);
            var (credential, secret) = Generate(account, request.CredentialExpiresAtUtc, DateTime.UtcNow);
            accounts.Add(account);
            accounts.Add(credential);
            return (account, credential, secret);
        }, ct);
        return Issued(account, credential, secret);
    }

    public Task UpdateAsync(Guid id, Guid actor, UpdateServiceAccountRequest request, CancellationToken ct) =>
        ChangeAsync("ServiceAccountUpdated", actor, async () =>
        {
            var account = await ForUpdateAsync(id, request.RowVersion, ct);
            await CheckOwnerAsync(request.OwnerUserId, ct);
            account.Configure(request.Name, request.Description, request.OwnerUserId, request.ExpiresAtUtc);
            return account;
        }, ct);

    public Task SetStatusAsync(Guid id, Guid actor, ServiceAccountStatusRequest request, CancellationToken ct) =>
        ChangeAsync("ServiceAccountStatusChanged", actor, async () =>
        {
            var account = await ForUpdateAsync(id, request.RowVersion, ct);
            account.SetActive(request.IsActive ?? throw new ArgumentException("Specify active status."));
            return account;
        }, ct);

    public async Task<IssuedServiceCredential> RotateAsync(Guid id, Guid actor, RotateServiceCredentialRequest request, CancellationToken ct)
    {
        var (account, credential, secret) = await ChangeAsync("ServiceCredentialRotated", actor, async () =>
        {
            var account = await ForUpdateAsync(id, request.RowVersion, ct);
            var now = DateTime.UtcNow;
            if (request.OverlapMinutes is < 0 or > 1440)
                throw new ArgumentException("Overlap must be between 0 and 1440 minutes.");
            var active = await accounts.ActiveCredentialsAsync(id, now, ct);
            if (request.OverlapMinutes > 0 && active.Count > 1)
                throw new ArgumentException("Revoke a credential or rotate without overlap first.");
            var (credential, secret) = Generate(account, request.CredentialExpiresAtUtc, now);
            foreach (var previous in active) previous.Retire(now, request.OverlapMinutes);
            accounts.Add(credential);
            account.Touch();
            return (account, credential, secret);
        }, ct);
        return Issued(account, credential, secret);
    }

    public Task RevokeAsync(Guid id, Guid credentialId, Guid actor, RevokeServiceCredentialRequest request, CancellationToken ct) =>
        ChangeAsync("ServiceCredentialRevoked", actor, async () =>
        {
            var account = await ForUpdateAsync(id, request.RowVersion, ct);
            var credential = await accounts.CredentialAsync(id, credentialId, ct) ?? throw new KeyNotFoundException();
            credential.Revoke(DateTime.UtcNow);
            account.Touch();
            return account;
        }, ct);

    public Task SetPermissionsAsync(Guid id, Guid actor, ServicePermissionsRequest request, CancellationToken ct) =>
        ChangeAsync("ServicePermissionsChanged", actor, async () =>
        {
            var account = await ForUpdateAsync(id, request.RowVersion, ct);
            var grants = request.Grants;
            if (grants is null || grants.Length > 100 || grants.Any(g => g is null) || grants.Distinct().Count() != grants.Length)
                throw new ArgumentException("Provide up to 100 distinct grants.");

            foreach (var permissionId in grants.Select(g => g.PermissionId).Distinct())
            {
                if (await accounts.FindPermissionAsync(permissionId, ct) is not { IsActive: true, Code: AllowedPermission })
                    throw new ArgumentException("Only active identity.users.read grants are supported.");
            }

            var company = currentAccess?.CompanyId ?? CompanySecurity.DefaultCompanyId;
            if (grants.Any(g => g.CompanyId != company)) throw new ArgumentException("Grant company must match the selected company.");
            var scopes = grants.Select(g => new ServiceAccountPermissionScope(id, g.PermissionId, g.ScopeType, g.DepartmentId) { CompanyId = company }).ToArray();
            foreach (var scope in scopes)
                if (scope.DepartmentId is Guid department && !await employees.DepartmentExistsAsync(department, ct))
                    throw new ArgumentException("Unknown department.");

            var current = await accounts.PermissionsAsync(id, ct);
            foreach (var permission in current)
                permission.Scopes.RemoveAll(s => s.CompanyId == company && scopes.All(g => g.PermissionId != s.PermissionId));

            foreach (var group in scopes.GroupBy(s => s.PermissionId))
            {
                var permission = current.SingleOrDefault(p => p.PermissionId == group.Key);
                if (permission is null)
                {
                    permission = new ServiceAccountPermission { ServiceAccountId = id, PermissionId = group.Key };
                    accounts.Add(permission);
                }
                // Match by grant key to preserve unchanged rows and avoid delete/reinsert conflicts.
                permission.Scopes.RemoveAll(s => s.CompanyId == company && !group.Any(g => g.ScopeType == s.ScopeType && g.DepartmentId == s.DepartmentId));
                foreach (var scope in group)
                    if (!permission.Scopes.Any(s => s.CompanyId == company && s.ScopeType == scope.ScopeType && s.DepartmentId == scope.DepartmentId))
                        permission.Scopes.Add(scope);
            }
            account.Touch();
            return account;
        }, ct);

    public async Task<ServiceToken?> AuthenticateAsync(ServiceAuthenticationRequest request, CancellationToken ct)
    {
        // The public credential ID selects one hash, even during rotation. Verify the entire secret.
        var secret = request.ClientSecret;
        var match = secret is { Length: > 33 and <= 256 } && secret[32] == '.' && Guid.TryParseExact(secret.AsSpan(0, 32), "N", out var id)
            ? await accounts.FindClientAsync(request.ClientId, id, ct) : null;
        if (match is null)
        {
            passwords.VerifyDummy(secret ?? string.Empty);
            return await DeniedAsync(ct);
        }

        var (account, credential) = match.Value;
        var verified = passwords.Verify(credential.SecretHash, secret);
        var now = DateTime.UtcNow;
        if (!verified || account.ClientId != request.ClientId || !account.CanAuthenticate(now) || !credential.IsValid(now))
            return await DeniedAsync(ct);

        var expiry = Earlier(now.AddMinutes(5), credential.ExpiresAtUtc);
        if (account.ExpiresAtUtc is DateTime limit) expiry = Earlier(expiry, limit);
        if (expiry <= now.AddSeconds(1)) return await DeniedAsync(ct);
        var token = tokens.IssueService(account.Id, credential.Id, DateTime.SpecifyKind(expiry, DateTimeKind.Utc));
        credential.MarkUsed(now);
        await accounts.SaveAsync("ServiceAuthentication", null, ct);
        return token;
    }

    public async Task<IReadOnlyList<Grant>?> ValidateAsync(Guid accountId, Guid credentialId, CancellationToken ct)
    {
        var grants = await accounts.CurrentGrantsAsync(accountId, credentialId, DateTime.UtcNow, ct);
        if (grants is null)
        {
            await accounts.RecordFailureAsync("ServiceTokenValidation", null, ct);
            return null;
        }
        return grants.Where(g => g.Permission == AllowedPermission &&
            ServiceAccountPermissionScope.IsValid(g.ScopeType, g.DepartmentId)).ToArray();
    }

    private async Task<ServiceToken?> DeniedAsync(CancellationToken ct)
    {
        await accounts.RecordFailureAsync("ServiceAuthentication", null, ct);
        return null;
    }

    private async Task<ServiceAccount> ForUpdateAsync(Guid id, byte[] version, CancellationToken ct)
    {
        var account = await accounts.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        if (version is null || !account.RowVersion.SequenceEqual(version)) throw new StaleUserException();
        return account;
    }

    private async Task CheckOwnerAsync(Guid owner, CancellationToken ct)
    {
        if (!await accounts.IsActiveUserAsync(owner, ct)) throw new ArgumentException("Choose an active user as owner.");
    }

    private async Task<T> ChangeAsync<T>(string action, Guid actor, Func<Task<T>> change, CancellationToken ct)
    {
        T result;
        try
        {
            result = await change();
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or StaleUserException)
        {
            await accounts.RecordFailureAsync(action, actor, ct);
            throw;
        }
        await accounts.SaveAsync(action, actor, ct);
        return result;
    }

    private (ServiceAccountCredential Credential, string Secret) Generate(ServiceAccount account, DateTime? requested, DateTime now)
    {
        var latest = now.AddDays(90);
        if (account.ExpiresAtUtc is DateTime limit) latest = Earlier(latest, limit);
        var expiry = requested ?? latest;
        if (requested?.Kind is not (null or DateTimeKind.Utc) || expiry <= now.AddSeconds(1) || expiry > latest)
            throw new ArgumentException("Choose a future UTC expiry within 90 days and the account lifetime.");
        var id = Guid.NewGuid();
        var secret = $"{id:N}.{tokens.GenerateSecret()}";
        return (new ServiceAccountCredential(DateTime.SpecifyKind(expiry, DateTimeKind.Utc))
        {
            Id = id, ServiceAccountId = account.Id, SecretHash = passwords.Hash(secret)
        }, secret);
    }

    private static DateTime Earlier(DateTime first, DateTime second) => first < second ? first : second;

    private static IssuedServiceCredential Issued(ServiceAccount account, ServiceAccountCredential credential, string secret) =>
        new(account.Id, account.ClientId, credential.Id, secret, credential.ExpiresAtUtc, account.RowVersion);

    private static ServiceAccountResponse Describe(ServiceAccount a) =>
        new(a.Id, a.Name, a.Description, a.ClientId, a.OwnerUserId, a.IsActive, a.ExpiresAtUtc,
            a.CreatedAtUtc, a.CreatedByUserId, a.UpdatedAtUtc, a.UpdatedByUserId, a.RowVersion);
}

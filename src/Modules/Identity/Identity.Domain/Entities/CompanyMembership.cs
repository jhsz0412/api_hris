namespace Identity.Domain.Entities;

public static class CompanySecurity
{
    public static readonly Guid DefaultCompanyId = new("11111111-1111-1111-1111-111111111111");
    public const string GroupRead = "identity.group.read";
    public const string GroupWrite = "identity.group.write";
}

public sealed class CompanyMembership
{
    public Guid PrincipalId { get; init; }
    public Guid CompanyId { get; init; }
    public bool IsService { get; init; }
    public bool IsActive { get; set; } = true;
    public Guid? EmployeeId { get; set; }
}

namespace Benefits.Application;

public static class BenefitsPermissions
{
    public const string PlansRead = "benefits.plans.read";
    public const string PlansManage = "benefits.plans.manage";
    public const string ProvidersRead = "benefits.providers.read";
    public const string ProvidersManage = "benefits.providers.manage";
    public const string EmployeesRead = "benefits.employees.read";
    public const string EmployeesManage = "benefits.employees.manage";
    public const string MembershipsRead = "benefits.memberships.read";
    public const string MembershipsManage = "benefits.memberships.manage";
    public const string EnrollmentsRead = "benefits.enrollments.read";
    public const string EnrollmentsManage = "benefits.enrollments.manage";
    public const string EntitlementsRead = "benefits.entitlements.read";
    public const string EntitlementsManage = "benefits.entitlements.manage";
    public const string RequestsRead = "benefits.requests.read";
    public const string RequestsManage = "benefits.requests.manage";
    public const string SettlementManage = "benefits.settlement.manage";
    public const string OverviewRead = "benefits.overview.read";
    public const string HandoffRead = "benefits.handoffs.read";
    public const string HandoffManage = "benefits.handoffs.manage";
    public const string SensitiveRead = "benefits.sensitive.read";
    public const string SelfOwn = "benefits.self.own";
}

public sealed record BenefitsActor(Guid CompanyId, Guid UserId, Guid? EmployeeId, bool CompanyWide = true,
    bool Sensitive = false);

public interface IBenefitsAccess
{
    BenefitsActor Require(string permission, bool write);
    BenefitsActor RequireOwn(string permission, bool write = false);
}

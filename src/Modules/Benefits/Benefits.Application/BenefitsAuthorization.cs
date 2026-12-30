namespace Benefits.Application;

public static class BenefitsPermissions
{
    public const string PlansRead = "benefits.plans.read";
    public const string PlansManage = "benefits.plans.manage";
    public const string ProvidersRead = "benefits.providers.read";
    public const string ProvidersManage = "benefits.providers.manage";
}

public sealed record BenefitsActor(Guid CompanyId, Guid UserId, Guid? EmployeeId, bool CompanyWide = true);

public interface IBenefitsAccess
{
    BenefitsActor Require(string permission, bool write);
}

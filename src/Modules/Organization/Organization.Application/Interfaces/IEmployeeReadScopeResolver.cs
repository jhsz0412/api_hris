namespace Organization.Application.Interfaces;

public sealed record EmployeeReadScope(
    bool HasGlobalAccess,
    Guid? CallerEmployeeId,
    bool IncludeOwn,
    bool IncludeTeam,
    IReadOnlyCollection<Guid> DepartmentIds)
{
    public static EmployeeReadScope Global { get; } = new(true, null, false, false, []);
    public static EmployeeReadScope None { get; } = new(false, null, false, false, []);
}

public interface IEmployeeReadScopeResolver
{
    EmployeeReadScope Resolve(string permission = "employees.read");
}

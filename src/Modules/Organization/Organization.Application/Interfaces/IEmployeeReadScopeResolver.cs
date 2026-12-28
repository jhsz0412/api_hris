namespace Organization.Application.Interfaces;

public sealed record EmployeeReadScope(
    bool HasGlobalAccess,
    Guid? CallerEmployeeId,
    bool IncludeOwn,
    bool IncludeTeam,
    IReadOnlyCollection<Guid> DepartmentIds)
{
    public IReadOnlyCollection<Guid> OwnEmployeeIds { get; init; } = IncludeOwn && CallerEmployeeId is Guid own ? [own] : [];
    public IReadOnlyCollection<Guid> TeamEmployeeIds { get; init; } = IncludeTeam && CallerEmployeeId is Guid team ? [team] : [];
    public static EmployeeReadScope Global { get; } = new(true, null, false, false, []);
    public static EmployeeReadScope None { get; } = new(false, null, false, false, []);
}

public interface IEmployeeReadScopeResolver
{
    Guid? CallerEmployeeId => null;
    EmployeeReadScope Resolve(string permission = "employees.read");
}

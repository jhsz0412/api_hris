namespace Organization.Domain.Entities;

public sealed class Department
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}

public sealed class Position
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}

public sealed class EmploymentType
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}

public sealed class EmploymentStatus
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public bool AllowsAccess { get; init; }
    public byte[] RowVersion { get; private set; } = [];
}

public sealed class WorkLocation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}

public sealed class SeparationReason
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}

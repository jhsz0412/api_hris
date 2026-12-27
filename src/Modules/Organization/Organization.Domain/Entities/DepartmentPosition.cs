namespace Organization.Domain.Entities;

public sealed class DepartmentPosition : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DepartmentId { get; set; }
    public Guid PositionId { get; set; }
    public int? AuthorizedHeadcount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (DepartmentId == Guid.Empty || PositionId == Guid.Empty)
            throw new ArgumentException("Department and position are required.");
        if (AuthorizedHeadcount is < 0)
            throw new ArgumentException("Authorized headcount cannot be negative.");
        if (AuthorizedHeadcount is > 100000)
            throw new ArgumentException("Authorized headcount must be at most 100000.");
    }
}

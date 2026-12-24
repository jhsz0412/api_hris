namespace Navigation.Domain.Entities;

public sealed class MenuSection
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; private set; } = "";
    public string Label { get; private set; } = "";
    public string? Description { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static MenuSection Create(string code, string label, string? description, int sortOrder, bool isActive,
        Guid? actorId, DateTime now, Guid? id = null)
    {
        var section = new MenuSection { Id = id ?? Guid.NewGuid() };
        section.Apply(code, label, description, sortOrder, isActive);
        section.CreatedAtUtc = now;
        section.CreatedByUserId = actorId;
        return section;
    }

    public void Update(string code, string label, string? description, int sortOrder, bool isActive,
        Guid? actorId, DateTime now)
    {
        Apply(code, label, description, sortOrder, isActive);
        UpdatedAtUtc = now;
        UpdatedByUserId = actorId;
    }

    public void Reorder(int sortOrder, Guid? actorId, DateTime now)
    {
        if (sortOrder < 0) throw new ArgumentException("Sort order cannot be negative.");
        SortOrder = sortOrder;
        UpdatedAtUtc = now;
        UpdatedByUserId = actorId;
    }

    private void Apply(string code, string label, string? description, int sortOrder, bool isActive)
    {
        if (sortOrder < 0) throw new ArgumentException("Sort order cannot be negative.");
        Code = NavigationRules.NormalizeCode(code, "Section code");
        Label = NavigationRules.NormalizeLabel(label);
        Description = NavigationRules.NormalizeText(description, 500, "Description");
        SortOrder = sortOrder;
        IsActive = isActive;
    }
}

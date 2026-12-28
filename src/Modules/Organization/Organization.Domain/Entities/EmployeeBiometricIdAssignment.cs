namespace Organization.Domain.Entities;

// Append-only ownership history. A biometrics ID remains reserved for the first
// employee that used it within a company, even after the ID is cleared or changed.
public sealed class EmployeeBiometricIdAssignment : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string BiometricsId { get; set; } = string.Empty;
    public DateTime AssignedAtUtc { get; set; }
    public Guid? AssignedByUserId { get; set; }

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a biometrics ID assignment.");
        var normalized = BiometricsId?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException("Biometrics ID is required for an assignment.");
        if (normalized.Length > 50)
            throw new ArgumentException("Biometrics ID must be at most 50 characters.");
        BiometricsId = normalized;
        if (AssignedAtUtc == default) AssignedAtUtc = DateTime.UtcNow;
    }
}

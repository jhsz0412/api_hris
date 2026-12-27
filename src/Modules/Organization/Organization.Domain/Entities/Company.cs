namespace Organization.Domain.Entities;

public interface ICompanyOwned { Guid CompanyId { get; set; } }

public sealed class Company
{
    public static readonly Guid DefaultId = new("11111111-1111-1111-1111-111111111111");
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string LegalName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? LogoUrl { get; set; }
    public string Country { get; set; } = "PH";
    public string Currency { get; set; } = "PHP";
    public string TimeZone { get; set; } = "Asia/Manila";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public void Validate()
    {
        Code = Code.Trim(); LegalName = LegalName.Trim(); DisplayName = DisplayName.Trim();
        NormalizedCode = Code.ToUpperInvariant(); Country = Country.Trim().ToUpperInvariant(); Currency = Currency.Trim().ToUpperInvariant();
        Address = string.IsNullOrWhiteSpace(Address) ? null : Address.Trim(); TimeZone = TimeZone.Trim();
        if (Code.Length is < 1 or > 30 || !Code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
            throw new ArgumentException("Company code must contain 1-30 letters, digits, dots, underscores or hyphens.");
        if (LegalName.Length is < 1 or > 200 || DisplayName.Length is < 1 or > 100 || Address?.Length > 500)
            throw new ArgumentException("Company legal/display name is required; check field lengths.");
        if (Country.Length != 2 || !Country.All(char.IsAsciiLetter) || Currency.Length != 3 || !Currency.All(char.IsAsciiLetter))
            throw new ArgumentException("Use a two-letter country and three-letter currency code.");
        try { TimeZoneInfo.FindSystemTimeZoneById(TimeZone); }
        catch (TimeZoneNotFoundException) { throw new ArgumentException("Unknown company time zone."); }
    }
}

// Shared identity only; private HR data stays on the company employment record.
public sealed class Person
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
}

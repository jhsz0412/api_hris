using System.Text.RegularExpressions;

namespace Organization.Domain.Entities;

public static class EmployeeProfileRules
{
    public static readonly string[] SexCodes = ["M", "F"];
    public static readonly string[] CivilStatusCodes = ["S", "M", "W", "D", "SEP", "A"];
    public static readonly string[] BloodTypes = ["A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-"];
    public static readonly string[] AddressTypes = ["Residential", "Permanent", "Mailing"];
    public static readonly string[] FamilyRelationships = ["Spouse", "Parent", "Child", "Sibling", "Other"];
    public static readonly string[] GovernmentIdTypes = ["GSIS", "SSS", "PhilHealth", "Pag-IBIG", "TIN", "Other"];

    public static string NormalizeRequired(string? value, int maxLength, string fieldName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException($"{fieldName} is required.");
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{fieldName} must be at most {maxLength} characters.");
        return normalized;
    }

    public static string? NormalizeOptional(string? value, int maxLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{fieldName} must be at most {maxLength} characters.");
        return normalized;
    }

    public static string NormalizeCode(string? value, IReadOnlyCollection<string> allowed, string fieldName,
        bool uppercaseInput = true)
    {
        var normalized = NormalizeRequired(value, 30, fieldName);
        if (uppercaseInput) normalized = normalized.ToUpperInvariant();
        var match = allowed.FirstOrDefault(item => string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            throw new ArgumentException($"{fieldName} is not valid.");
        return match;
    }

    public static void ValidatePhone(string? value, int maxLength, string fieldName, bool required)
    {
        var normalized = required
            ? NormalizeRequired(value, maxLength, fieldName)
            : NormalizeOptional(value, maxLength, fieldName);
        if (normalized is null) return;
        if (!Regex.IsMatch(normalized, @"\A[0-9+()\-.\s]{5,30}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException($"{fieldName} is not a valid contact number.");
    }

    public static string? NormalizeEmail(string? value)
    {
        var normalized = NormalizeOptional(value, 254, "Personal email");
        if (normalized is null) return null;
        if (!Regex.IsMatch(normalized, @"\A[^\s@]+@[^\s@]+\.[^\s@]+\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Personal email is not a valid email address.");
        return normalized;
    }
}

public sealed class EmployeePersonalInformation : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid EmployeeId { get; set; }
    public DateOnly BirthDate { get; set; }
    public string? BirthPlace { get; set; }
    public string SexCode { get; set; } = string.Empty;
    public string? CivilStatusCode { get; set; }
    public string? Citizenship { get; set; }
    public string? BloodType { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for personal information.");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (BirthDate == default) throw new ArgumentException("Birth date is required.");
        if (BirthDate > today) throw new ArgumentException("Birth date cannot be in the future.");
        if (BirthDate < today.AddYears(-130)) throw new ArgumentException("Birth date is not valid.");
        BirthPlace = EmployeeProfileRules.NormalizeOptional(BirthPlace, 200, "Birthplace");
        SexCode = EmployeeProfileRules.NormalizeCode(SexCode, EmployeeProfileRules.SexCodes, "Sex");
        CivilStatusCode = string.IsNullOrWhiteSpace(CivilStatusCode) ? null :
            EmployeeProfileRules.NormalizeCode(CivilStatusCode, EmployeeProfileRules.CivilStatusCodes, "Civil status");
        Citizenship = string.IsNullOrWhiteSpace(Citizenship) ? null : Citizenship.Trim().ToUpperInvariant();
        if (Citizenship is not null && !Regex.IsMatch(Citizenship, @"\A[A-Z]{3}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Citizenship must be a 3-letter country code.");
        BloodType = string.IsNullOrWhiteSpace(BloodType) ? null :
            EmployeeProfileRules.NormalizeCode(BloodType, EmployeeProfileRules.BloodTypes, "Blood type");
    }
}

public sealed class EmployeeContactInformation : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid EmployeeId { get; set; }
    public string? PersonalEmail { get; set; }
    public string? MobileNumber { get; set; }
    public string? TelephoneNumber { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for contact information.");
        PersonalEmail = EmployeeProfileRules.NormalizeEmail(PersonalEmail);
        MobileNumber = EmployeeProfileRules.NormalizeOptional(MobileNumber, 30, "Mobile number");
        TelephoneNumber = EmployeeProfileRules.NormalizeOptional(TelephoneNumber, 30, "Telephone number");
        if (MobileNumber is not null) EmployeeProfileRules.ValidatePhone(MobileNumber, 30, "Mobile number", true);
        if (TelephoneNumber is not null) EmployeeProfileRules.ValidatePhone(TelephoneNumber, 30, "Telephone number", true);
        if (PersonalEmail is null && MobileNumber is null && TelephoneNumber is null)
            throw new ArgumentException("Enter at least one personal contact detail.");
    }
}

public sealed class EmployeeAddress : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string AddressType { get; set; } = string.Empty;
    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string? Barangay { get; set; }
    public string City { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string? PostalCode { get; set; }
    public string Country { get; set; } = "Philippines";
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for an address.");
        AddressType = EmployeeProfileRules.NormalizeCode(AddressType, EmployeeProfileRules.AddressTypes, "Address type", false);
        AddressLine1 = EmployeeProfileRules.NormalizeRequired(AddressLine1, 200, "Address line 1");
        AddressLine2 = EmployeeProfileRules.NormalizeOptional(AddressLine2, 200, "Address line 2");
        Barangay = EmployeeProfileRules.NormalizeOptional(Barangay, 100, "Barangay");
        City = EmployeeProfileRules.NormalizeRequired(City, 100, "City or municipality");
        Province = EmployeeProfileRules.NormalizeRequired(Province, 100, "Province");
        PostalCode = EmployeeProfileRules.NormalizeOptional(PostalCode, 10, "Postal code");
        if (PostalCode is not null && !Regex.IsMatch(PostalCode, @"\A[0-9]{3,10}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Postal code must contain 3 to 10 digits.");
        Country = EmployeeProfileRules.NormalizeOptional(Country, 100, "Country") ?? "Philippines";
    }
}

public sealed class EmployeeEmergencyContact : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Relationship { get; set; } = string.Empty;
    public string ContactNumber { get; set; } = string.Empty;
    public string? Address { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for an emergency contact.");
        FullName = EmployeeProfileRules.NormalizeRequired(FullName, 200, "Emergency contact name");
        Relationship = EmployeeProfileRules.NormalizeRequired(Relationship, 100, "Relationship");
        ContactNumber = EmployeeProfileRules.NormalizeRequired(ContactNumber, 30, "Contact number");
        EmployeeProfileRules.ValidatePhone(ContactNumber, 30, "Contact number", true);
        Address = EmployeeProfileRules.NormalizeOptional(Address, 500, "Address");
    }
}

public sealed class EmployeeFamilyMember : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Relationship { get; set; } = string.Empty;
    public DateOnly? DateOfBirth { get; set; }
    public string? SexCode { get; set; }
    public string? Occupation { get; set; }
    public string? Employer { get; set; }
    public string? ContactNumber { get; set; }
    public bool IsDependent { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a family member.");
        FullName = EmployeeProfileRules.NormalizeRequired(FullName, 200, "Family member name");
        Relationship = EmployeeProfileRules.NormalizeCode(Relationship, EmployeeProfileRules.FamilyRelationships,
            "Relationship", false);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (DateOfBirth.HasValue && (DateOfBirth.Value == default || DateOfBirth.Value > today))
            throw new ArgumentException("Family member birth date is not valid.");
        SexCode = string.IsNullOrWhiteSpace(SexCode) ? null :
            EmployeeProfileRules.NormalizeCode(SexCode, EmployeeProfileRules.SexCodes, "Sex");
        Occupation = EmployeeProfileRules.NormalizeOptional(Occupation, 100, "Occupation");
        Employer = EmployeeProfileRules.NormalizeOptional(Employer, 200, "Employer");
        ContactNumber = EmployeeProfileRules.NormalizeOptional(ContactNumber, 30, "Contact number");
        if (ContactNumber is not null)
            EmployeeProfileRules.ValidatePhone(ContactNumber, 30, "Contact number", true);
    }
}

public sealed class EmployeeGovernmentIdentification : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string IdType { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public DateOnly? IssueDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a government identification.");
        IdType = NormalizeIdType(IdType);
        Number = NormalizeNumber(IdType, Number);
        if (IssueDate == DateOnly.MinValue) throw new ArgumentException("Issue date is not valid.");
        if (ExpiryDate == DateOnly.MinValue) throw new ArgumentException("Expiry date is not valid.");
        if (IssueDate.HasValue && ExpiryDate.HasValue && ExpiryDate.Value < IssueDate.Value)
            throw new ArgumentException("Expiry date cannot precede the issue date.");
    }

    private static string NormalizeIdType(string? value)
    {
        var raw = value?.Trim();
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("Identification type is required.");
        var key = raw.ToLowerInvariant().Replace(" ", "").Replace("_", "");
        return key switch
        {
            "gsis" => "GSIS",
            "sss" => "SSS",
            "philhealth" => "PhilHealth",
            "pag-ibig" or "pagibig" or "phil-hibig" or "philhibig" or "hdmf" => "Pag-IBIG",
            "tin" => "TIN",
            "other" => "Other",
            _ => throw new ArgumentException("Identification type must be GSIS, SSS, PhilHealth, Pag-IBIG, TIN or Other.")
        };
    }

    private static string NormalizeNumber(string idType, string? value)
    {
        var raw = value?.Trim();
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("Identification number is required.");
        if (idType == "Other")
        {
            var other = raw.ToUpperInvariant();
            if (other.Length > 30 || !Regex.IsMatch(other, @"\A[A-Z0-9][A-Z0-9 \-]{2,29}\z", RegexOptions.CultureInvariant))
                throw new ArgumentException("Other identification number must contain 3 to 30 letters, digits, spaces or hyphens.");
            return other;
        }
        var compact = new string(raw.Where(c => c is not (' ' or '-')).ToArray());
        var valid = idType switch
        {
            "GSIS" => Regex.IsMatch(compact, @"\A[0-9]{11}\z"),
            "SSS" => Regex.IsMatch(compact, @"\A[0-9]{10}\z"),
            "PhilHealth" => Regex.IsMatch(compact, @"\A[0-9]{12}\z"),
            "Pag-IBIG" => Regex.IsMatch(compact, @"\A[0-9]{12}\z"),
            "TIN" => Regex.IsMatch(compact, @"\A[0-9]{9,12}\z") && (compact.Length == 9 || compact.Length == 12),
            _ => false
        };
        if (!valid)
        {
            var expected = idType switch
            {
                "GSIS" => "11 digits",
                "SSS" => "10 digits",
                "PhilHealth" => "12 digits",
                "Pag-IBIG" => "12 digits",
                "TIN" => "9 or 12 digits",
                _ => "a valid format"
            };
            throw new ArgumentException($"{idType} number must contain {expected}.");
        }
        return compact;
    }
}

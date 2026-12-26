using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed class EmployeeProfileDeleteRequest
{
    public byte[]? RowVersion { get; init; }
}

public sealed class EmployeePersonalInformationRequest
{
    public DateOnly? BirthDate { get; init; }
    [MaxLength(200)] public string? BirthPlace { get; init; }
    [MaxLength(30)] public string? SexCode { get; init; }
    [MaxLength(30)] public string? CivilStatusCode { get; init; }
    [MaxLength(3)] public string? Citizenship { get; init; }
    [MaxLength(30)] public string? BloodType { get; init; }
    public byte[]? RowVersion { get; init; }

    public void Apply(EmployeePersonalInformation entity)
    {
        entity.BirthDate = BirthDate ?? default;
        entity.BirthPlace = BirthPlace;
        entity.SexCode = SexCode ?? string.Empty;
        entity.CivilStatusCode = CivilStatusCode;
        entity.Citizenship = Citizenship;
        entity.BloodType = BloodType;
        entity.Validate();
    }
}

public sealed class EmployeeContactInformationRequest
{
    [EmailAddress, MaxLength(254)] public string? PersonalEmail { get; init; }
    [MaxLength(30)] public string? MobileNumber { get; init; }
    [MaxLength(30)] public string? TelephoneNumber { get; init; }
    public byte[]? RowVersion { get; init; }

    public void Apply(EmployeeContactInformation entity)
    {
        entity.PersonalEmail = PersonalEmail;
        entity.MobileNumber = MobileNumber;
        entity.TelephoneNumber = TelephoneNumber;
        entity.Validate();
    }
}

public sealed class EmployeeAddressRequest
{
    [MaxLength(30)] public string? AddressType { get; init; }
    [MaxLength(200)] public string? AddressLine1 { get; init; }
    [MaxLength(200)] public string? AddressLine2 { get; init; }
    [MaxLength(100)] public string? Barangay { get; init; }
    [MaxLength(100)] public string? City { get; init; }
    [MaxLength(100)] public string? Province { get; init; }
    [MaxLength(10)] public string? PostalCode { get; init; }
    [MaxLength(100)] public string? Country { get; init; }
    public byte[]? RowVersion { get; init; }

    public void Apply(EmployeeAddress entity)
    {
        entity.AddressType = AddressType ?? string.Empty;
        entity.AddressLine1 = AddressLine1 ?? string.Empty;
        entity.AddressLine2 = AddressLine2;
        entity.Barangay = Barangay;
        entity.City = City ?? string.Empty;
        entity.Province = Province ?? string.Empty;
        entity.PostalCode = PostalCode;
        entity.Country = Country ?? string.Empty;
        entity.Validate();
    }
}

public sealed class EmployeeEmergencyContactRequest
{
    [MaxLength(200)] public string? FullName { get; init; }
    [MaxLength(100)] public string? Relationship { get; init; }
    [MaxLength(30)] public string? ContactNumber { get; init; }
    [MaxLength(500)] public string? Address { get; init; }
    public byte[]? RowVersion { get; init; }

    public void Apply(EmployeeEmergencyContact entity)
    {
        entity.FullName = FullName ?? string.Empty;
        entity.Relationship = Relationship ?? string.Empty;
        entity.ContactNumber = ContactNumber ?? string.Empty;
        entity.Address = Address;
        entity.Validate();
    }
}

public sealed class EmployeeFamilyMemberRequest
{
    [MaxLength(200)] public string? FullName { get; init; }
    [MaxLength(30)] public string? Relationship { get; init; }
    public DateOnly? DateOfBirth { get; init; }
    [MaxLength(30)] public string? SexCode { get; init; }
    [MaxLength(100)] public string? Occupation { get; init; }
    [MaxLength(200)] public string? Employer { get; init; }
    [MaxLength(30)] public string? ContactNumber { get; init; }
    public bool IsDependent { get; init; }
    public byte[]? RowVersion { get; init; }

    public void Apply(EmployeeFamilyMember entity)
    {
        entity.FullName = FullName ?? string.Empty;
        entity.Relationship = Relationship ?? string.Empty;
        entity.DateOfBirth = DateOfBirth;
        entity.SexCode = SexCode;
        entity.Occupation = Occupation;
        entity.Employer = Employer;
        entity.ContactNumber = ContactNumber;
        entity.IsDependent = IsDependent;
        entity.Validate();
    }
}

public sealed class EmployeeGovernmentIdentificationRequest
{
    [MaxLength(30)] public string? IdType { get; init; }
    [MaxLength(30)] public string? Number { get; init; }
    public DateOnly? IssueDate { get; init; }
    public DateOnly? ExpiryDate { get; init; }
    public byte[]? RowVersion { get; init; }

    public void Apply(EmployeeGovernmentIdentification entity)
    {
        entity.IdType = IdType ?? string.Empty;
        entity.Number = Number ?? string.Empty;
        entity.IssueDate = IssueDate;
        entity.ExpiryDate = ExpiryDate;
        entity.Validate();
    }
}

public sealed record EmployeePersonalInformationResponse(
    DateOnly BirthDate,
    string? BirthPlace,
    string SexCode,
    string? CivilStatusCode,
    string? Citizenship,
    string? BloodType,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    Guid? CreatedByUserId,
    Guid? UpdatedByUserId,
    byte[] RowVersion)
{
    public static EmployeePersonalInformationResponse From(EmployeePersonalInformation entity) =>
        new(entity.BirthDate, entity.BirthPlace, entity.SexCode, entity.CivilStatusCode,
            entity.Citizenship, entity.BloodType, entity.CreatedAtUtc, entity.UpdatedAtUtc,
            entity.CreatedByUserId, entity.UpdatedByUserId, entity.RowVersion);
}

public sealed record EmployeeContactInformationResponse(
    string? PersonalEmail,
    string? MobileNumber,
    string? TelephoneNumber,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    Guid? CreatedByUserId,
    Guid? UpdatedByUserId,
    byte[] RowVersion)
{
    public static EmployeeContactInformationResponse From(EmployeeContactInformation entity) =>
        new(entity.PersonalEmail, entity.MobileNumber, entity.TelephoneNumber,
            entity.CreatedAtUtc, entity.UpdatedAtUtc, entity.CreatedByUserId,
            entity.UpdatedByUserId, entity.RowVersion);
}

public sealed record EmployeeAddressResponse(
    Guid Id,
    Guid EmployeeId,
    string AddressType,
    string AddressLine1,
    string? AddressLine2,
    string? Barangay,
    string City,
    string Province,
    string? PostalCode,
    string Country,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    Guid? CreatedByUserId,
    Guid? UpdatedByUserId,
    byte[] RowVersion)
{
    public static EmployeeAddressResponse From(EmployeeAddress entity) =>
        new(entity.Id, entity.EmployeeId, entity.AddressType, entity.AddressLine1, entity.AddressLine2,
            entity.Barangay, entity.City, entity.Province, entity.PostalCode, entity.Country,
            entity.CreatedAtUtc, entity.UpdatedAtUtc, entity.CreatedByUserId, entity.UpdatedByUserId,
            entity.RowVersion);
}

public sealed record EmployeeEmergencyContactResponse(
    Guid Id,
    Guid EmployeeId,
    string FullName,
    string Relationship,
    string ContactNumber,
    string? Address,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    Guid? CreatedByUserId,
    Guid? UpdatedByUserId,
    byte[] RowVersion)
{
    public static EmployeeEmergencyContactResponse From(EmployeeEmergencyContact entity) =>
        new(entity.Id, entity.EmployeeId, entity.FullName, entity.Relationship, entity.ContactNumber,
            entity.Address, entity.CreatedAtUtc, entity.UpdatedAtUtc, entity.CreatedByUserId,
            entity.UpdatedByUserId, entity.RowVersion);
}

public sealed record EmployeeFamilyMemberResponse(
    Guid Id,
    Guid EmployeeId,
    string FullName,
    string Relationship,
    DateOnly? DateOfBirth,
    string? SexCode,
    string? Occupation,
    string? Employer,
    string? ContactNumber,
    bool IsDependent,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    Guid? CreatedByUserId,
    Guid? UpdatedByUserId,
    byte[] RowVersion)
{
    public static EmployeeFamilyMemberResponse From(EmployeeFamilyMember entity) =>
        new(entity.Id, entity.EmployeeId, entity.FullName, entity.Relationship, entity.DateOfBirth,
            entity.SexCode, entity.Occupation, entity.Employer, entity.ContactNumber, entity.IsDependent,
            entity.CreatedAtUtc, entity.UpdatedAtUtc, entity.CreatedByUserId, entity.UpdatedByUserId,
            entity.RowVersion);
}

public sealed record EmployeeGovernmentIdentificationResponse(
    Guid Id,
    Guid EmployeeId,
    string IdType,
    string Number,
    bool IsMasked,
    DateOnly? IssueDate,
    DateOnly? ExpiryDate,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    Guid? CreatedByUserId,
    Guid? UpdatedByUserId,
    byte[] RowVersion)
{
    public static string Mask(string number)
    {
        if (string.IsNullOrWhiteSpace(number)) return "****";
        return number.Length <= 4 ? "****" : "****" + number[^4..];
    }

    public static EmployeeGovernmentIdentificationResponse From(EmployeeGovernmentIdentification entity,
        bool includeIdentifiers) => new(entity.Id, entity.EmployeeId, entity.IdType,
        includeIdentifiers ? entity.Number : Mask(entity.Number), !includeIdentifiers,
        entity.IssueDate, entity.ExpiryDate, entity.CreatedAtUtc, entity.UpdatedAtUtc,
        entity.CreatedByUserId, entity.UpdatedByUserId, entity.RowVersion);
}

public sealed record EmployeeProfileResponse(
    Guid EmployeeId,
    bool IsArchived,
    bool IdentifiersMasked,
    EmployeePersonalInformationResponse? PersonalInformation,
    EmployeeContactInformationResponse? ContactInformation,
    EmployeeAddressResponse[] Addresses,
    EmployeeEmergencyContactResponse[] EmergencyContacts,
    EmployeeFamilyMemberResponse[] FamilyMembers,
    EmployeeGovernmentIdentificationResponse[] GovernmentIdentifications);

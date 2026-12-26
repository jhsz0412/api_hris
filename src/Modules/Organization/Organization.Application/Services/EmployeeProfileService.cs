using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class EmployeeProfileService(
    IOrganizationRepository repository,
    IEmployeeReadScopeResolver? scopeResolver = null)
{
    private EmployeeReadScope ReadScope() => scopeResolver?.Resolve() ?? EmployeeReadScope.Global;

    public async Task<EmployeeProfileResponse> GetAsync(Guid employeeId, bool includeIdentifiers, CancellationToken ct) =>
        await repository.EmployeeProfileReadAsync(employeeId, includeIdentifiers, ReadScope(), ct)
            ?? throw new KeyNotFoundException();

    public Task<EmployeeProfileResponse> SavePersonalInformationAsync(Guid employeeId,
        EmployeePersonalInformationRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetPersonalInformationAsync(employeeId, ct);
            EmployeePersonalInformation saved;
            if (existing is null)
            {
                if (request.RowVersion is not null) throw new StaleRecordException();
                saved = new EmployeePersonalInformation { EmployeeId = employeeId };
                request.Apply(saved);
                repository.AddPersonalInformation(saved);
            }
            else
            {
                CheckVersion(existing.RowVersion, request.RowVersion);
                var candidate = new EmployeePersonalInformation { EmployeeId = employeeId };
                request.Apply(candidate);
                CopyPersonal(existing, candidate);
                existing.Validate();
                saved = existing;
            }

            // Keep the legacy employee master columns synchronized for existing consumers.
            employee.DateOfBirth = saved.BirthDate;
            employee.SexCode = saved.SexCode;
            employee.CivilStatusCode = saved.CivilStatusCode;
            employee.NationalityCode = saved.Citizenship;
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> SaveContactInformationAsync(Guid employeeId,
        EmployeeContactInformationRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetContactInformationAsync(employeeId, ct);
            if (existing is null)
            {
                if (request.RowVersion is not null) throw new StaleRecordException();
                var created = new EmployeeContactInformation { EmployeeId = employeeId };
                request.Apply(created);
                repository.AddContactInformation(created);
            }
            else
            {
                CheckVersion(existing.RowVersion, request.RowVersion);
                var candidate = new EmployeeContactInformation { EmployeeId = employeeId };
                request.Apply(candidate);
                existing.PersonalEmail = candidate.PersonalEmail;
                existing.MobileNumber = candidate.MobileNumber;
                existing.TelephoneNumber = candidate.TelephoneNumber;
                existing.Validate();
            }
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateAddressAsync(Guid employeeId, EmployeeAddressRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeAddress { EmployeeId = employeeId };
            request.Apply(created);
            if (await repository.EmployeeAddressTypeExistsAsync(employeeId, created.AddressType, null, ct))
                throw new InvalidOperationException("An address of this type is already recorded for the employee.");
            repository.AddEmployeeAddress(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateAddressAsync(Guid employeeId, Guid id, EmployeeAddressRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeAddressAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeAddress { EmployeeId = employeeId };
            request.Apply(candidate);
            if (await repository.EmployeeAddressTypeExistsAsync(employeeId, candidate.AddressType, id, ct))
                throw new InvalidOperationException("An address of this type is already recorded for the employee.");
            CopyAddress(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteAddressAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeAddressAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeAddress(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateEmergencyContactAsync(Guid employeeId,
        EmployeeEmergencyContactRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeEmergencyContact { EmployeeId = employeeId };
            request.Apply(created);
            repository.AddEmployeeEmergencyContact(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateEmergencyContactAsync(Guid employeeId, Guid id,
        EmployeeEmergencyContactRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeEmergencyContactAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeEmergencyContact { EmployeeId = employeeId };
            request.Apply(candidate);
            existing.FullName = candidate.FullName;
            existing.Relationship = candidate.Relationship;
            existing.ContactNumber = candidate.ContactNumber;
            existing.Address = candidate.Address;
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteEmergencyContactAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeEmergencyContactAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeEmergencyContact(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateFamilyMemberAsync(Guid employeeId, EmployeeFamilyMemberRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeFamilyMember { EmployeeId = employeeId };
            request.Apply(created);
            if (created.Relationship == "Spouse" &&
                await repository.EmployeeSpouseExistsAsync(employeeId, null, ct))
                throw new InvalidOperationException("A spouse is already recorded for the employee.");
            repository.AddEmployeeFamilyMember(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateFamilyMemberAsync(Guid employeeId, Guid id,
        EmployeeFamilyMemberRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeFamilyMemberAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeFamilyMember { EmployeeId = employeeId };
            request.Apply(candidate);
            if (candidate.Relationship == "Spouse" &&
                await repository.EmployeeSpouseExistsAsync(employeeId, id, ct))
                throw new InvalidOperationException("A spouse is already recorded for the employee.");
            CopyFamilyMember(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteFamilyMemberAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeFamilyMemberAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeFamilyMember(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateGovernmentIdentificationAsync(Guid employeeId,
        EmployeeGovernmentIdentificationRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeGovernmentIdentification { EmployeeId = employeeId };
            request.Apply(created);
            await EnsureGovernmentIdentificationUniqueAsync(employeeId, created, null, ct);
            repository.AddEmployeeGovernmentIdentification(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateGovernmentIdentificationAsync(Guid employeeId, Guid id,
        EmployeeGovernmentIdentificationRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeGovernmentIdentificationAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeGovernmentIdentification { EmployeeId = employeeId };
            request.Apply(candidate);
            await EnsureGovernmentIdentificationUniqueAsync(employeeId, candidate, id, ct);
            existing.IdType = candidate.IdType;
            existing.Number = candidate.Number;
            existing.IssueDate = candidate.IssueDate;
            existing.ExpiryDate = candidate.ExpiryDate;
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteGovernmentIdentificationAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeGovernmentIdentificationAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeGovernmentIdentification(existing);
            return employee;
        }, includeIdentifiers, ct);

    private async Task<Employee> LoadWritableEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await repository.GetScopedAsync(employeeId, ReadScope(), ct);
        if (employee.IsArchived) throw new ArgumentException("Archived employee records are read-only.");
        return employee;
    }

    private async Task EnsureGovernmentIdentificationUniqueAsync(Guid employeeId,
        EmployeeGovernmentIdentification candidate, Guid? exceptId, CancellationToken ct)
    {
        if (!await repository.EmployeeGovernmentIdentificationExistsAsync(employeeId, candidate.IdType,
                candidate.Number, exceptId, ct)) return;
        var message = candidate.IdType == "Other"
            ? "This identification is already recorded for the employee."
            : $"A {candidate.IdType} identification is already recorded for the employee.";
        throw new InvalidOperationException(message);
    }

    private static void CheckVersion(byte[] current, byte[]? requested)
    {
        if (requested is null || !current.SequenceEqual(requested))
            throw new StaleRecordException();
    }

    private static void CopyPersonal(EmployeePersonalInformation target, EmployeePersonalInformation source)
    {
        target.BirthDate = source.BirthDate;
        target.BirthPlace = source.BirthPlace;
        target.SexCode = source.SexCode;
        target.CivilStatusCode = source.CivilStatusCode;
        target.Citizenship = source.Citizenship;
        target.BloodType = source.BloodType;
    }

    private static void CopyAddress(EmployeeAddress target, EmployeeAddress source)
    {
        target.AddressType = source.AddressType;
        target.AddressLine1 = source.AddressLine1;
        target.AddressLine2 = source.AddressLine2;
        target.Barangay = source.Barangay;
        target.City = source.City;
        target.Province = source.Province;
        target.PostalCode = source.PostalCode;
        target.Country = source.Country;
    }

    private static void CopyFamilyMember(EmployeeFamilyMember target, EmployeeFamilyMember source)
    {
        target.FullName = source.FullName;
        target.Relationship = source.Relationship;
        target.DateOfBirth = source.DateOfBirth;
        target.SexCode = source.SexCode;
        target.Occupation = source.Occupation;
        target.Employer = source.Employer;
        target.ContactNumber = source.ContactNumber;
        target.IsDependent = source.IsDependent;
    }
}

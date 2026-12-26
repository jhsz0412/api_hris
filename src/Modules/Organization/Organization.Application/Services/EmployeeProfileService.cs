using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class EmployeeProfileService(
    IOrganizationRepository repository,
    IEmployeeReadScopeResolver? scopeResolver = null)
{
    private EmployeeReadScope ReadScope(string permission = "employees.private") =>
        scopeResolver?.Resolve(permission) ?? EmployeeReadScope.Global;

    public async Task<EmployeeProfileResponse> GetAsync(Guid employeeId, bool includeIdentifiers, CancellationToken ct)
    {
        if (!await repository.IsInScopeAsync(employeeId, ReadScope("employees.read"), ct))
            throw new KeyNotFoundException();
        var scopedIdentifiers = includeIdentifiers &&
            await repository.IsInScopeAsync(employeeId, ReadScope("employees.identifiers.read"), ct);
        var profile = await repository.EmployeeProfileReadAsync(
            employeeId, scopedIdentifiers, ReadScope("employees.private"), ct)
            ?? throw new KeyNotFoundException();
        await repository.RecordAccessAuditAsync("EmployeeProfile", employeeId.ToString(), "Accessed",
            scopedIdentifiers ? "identifiers:full" : "identifiers:masked", ct);
        return profile;
    }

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

    public Task<EmployeeProfileResponse> CreateEducationAsync(Guid employeeId, EmployeeEducationRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeEducation { EmployeeId = employeeId };
            request.Apply(created);
            repository.AddEmployeeEducation(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateEducationAsync(Guid employeeId, Guid id,
        EmployeeEducationRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeEducationAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeEducation { EmployeeId = employeeId };
            request.Apply(candidate);
            CopyEducation(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteEducationAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeEducationAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeEducation(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateWorkExperienceAsync(Guid employeeId,
        EmployeeWorkExperienceRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeWorkExperience { EmployeeId = employeeId };
            request.Apply(created);
            repository.AddEmployeeWorkExperience(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateWorkExperienceAsync(Guid employeeId, Guid id,
        EmployeeWorkExperienceRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeWorkExperienceAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeWorkExperience { EmployeeId = employeeId };
            request.Apply(candidate);
            CopyWorkExperience(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteWorkExperienceAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeWorkExperienceAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeWorkExperience(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateEligibilityAsync(Guid employeeId, EmployeeEligibilityRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeEligibility { EmployeeId = employeeId };
            request.Apply(created);
            repository.AddEmployeeEligibility(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateEligibilityAsync(Guid employeeId, Guid id,
        EmployeeEligibilityRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeEligibilityAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeEligibility { EmployeeId = employeeId };
            request.Apply(candidate);
            CopyEligibility(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteEligibilityAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeEligibilityAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeEligibility(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateLicenseAsync(Guid employeeId, EmployeeLicenseRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeLicense { EmployeeId = employeeId };
            request.Apply(created);
            if (await repository.EmployeeLicenseNumberExistsAsync(employeeId, created.LicenseNumber, null, ct))
                throw new InvalidOperationException("A license with this number is already recorded for the employee.");
            repository.AddEmployeeLicense(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateLicenseAsync(Guid employeeId, Guid id,
        EmployeeLicenseRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeLicenseAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeLicense { EmployeeId = employeeId };
            request.Apply(candidate);
            if (await repository.EmployeeLicenseNumberExistsAsync(employeeId, candidate.LicenseNumber, id, ct))
                throw new InvalidOperationException("A license with this number is already recorded for the employee.");
            CopyLicense(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteLicenseAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeLicenseAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeLicense(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateTrainingAsync(Guid employeeId, EmployeeTrainingRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeTraining { EmployeeId = employeeId };
            request.Apply(created);
            repository.AddEmployeeTraining(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateTrainingAsync(Guid employeeId, Guid id,
        EmployeeTrainingRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeTrainingAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeTraining { EmployeeId = employeeId };
            request.Apply(candidate);
            CopyTraining(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteTrainingAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeTrainingAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeTraining(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateSkillAsync(Guid employeeId, EmployeeSkillRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeSkill { EmployeeId = employeeId };
            request.Apply(created);
            if (await repository.EmployeeSkillNameExistsAsync(employeeId, created.SkillName, null, ct))
                throw new InvalidOperationException("This skill is already recorded for the employee.");
            repository.AddEmployeeSkill(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateSkillAsync(Guid employeeId, Guid id, EmployeeSkillRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeSkillAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeSkill { EmployeeId = employeeId };
            request.Apply(candidate);
            if (await repository.EmployeeSkillNameExistsAsync(employeeId, candidate.SkillName, id, ct))
                throw new InvalidOperationException("This skill is already recorded for the employee.");
            CopySkill(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteSkillAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeSkillAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeSkill(existing);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> CreateReferenceAsync(Guid employeeId, EmployeeReferenceRequest request,
        bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var created = new EmployeeReference { EmployeeId = employeeId };
            request.Apply(created);
            repository.AddEmployeeReference(created);
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> UpdateReferenceAsync(Guid employeeId, Guid id,
        EmployeeReferenceRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeReferenceAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var candidate = new EmployeeReference { EmployeeId = employeeId };
            request.Apply(candidate);
            CopyReference(existing, candidate);
            existing.Validate();
            return employee;
        }, includeIdentifiers, ct);

    public Task<EmployeeProfileResponse> DeleteReferenceAsync(Guid employeeId, Guid id,
        EmployeeProfileDeleteRequest request, bool includeIdentifiers, CancellationToken ct) =>
        repository.WriteProfileAsync(async () =>
        {
            var employee = await LoadWritableEmployeeAsync(employeeId, ct);
            var existing = await repository.GetEmployeeReferenceAsync(employeeId, id, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            repository.RemoveEmployeeReference(existing);
            return employee;
        }, includeIdentifiers, ct);

    private async Task<Employee> LoadWritableEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        if (!await repository.IsInScopeAsync(employeeId, ReadScope("employees.read"), ct))
            throw new KeyNotFoundException();
        if (!await repository.IsInScopeAsync(employeeId, ReadScope("employees.private"), ct))
            throw new KeyNotFoundException();
        var employee = await repository.GetScopedAsync(employeeId, ReadScope("employees.manage"), ct);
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

    private static void CopyEducation(EmployeeEducation target, EmployeeEducation source)
    {
        target.EducationLevel = source.EducationLevel;
        target.School = source.School;
        target.Degree = source.Degree;
        target.StartDate = source.StartDate;
        target.EndDate = source.EndDate;
        target.Honors = source.Honors;
    }

    private static void CopyWorkExperience(EmployeeWorkExperience target, EmployeeWorkExperience source)
    {
        target.Employer = source.Employer;
        target.Position = source.Position;
        target.StartDate = source.StartDate;
        target.EndDate = source.EndDate;
        target.Responsibilities = source.Responsibilities;
    }

    private static void CopyEligibility(EmployeeEligibility target, EmployeeEligibility source)
    {
        target.EligibilityType = source.EligibilityType;
        target.Rating = source.Rating;
        target.ExaminationDate = source.ExaminationDate;
        target.LicenseReference = source.LicenseReference;
    }

    private static void CopyLicense(EmployeeLicense target, EmployeeLicense source)
    {
        target.LicenseName = source.LicenseName;
        target.LicenseNumber = source.LicenseNumber;
        target.IssuingAuthority = source.IssuingAuthority;
        target.IssueDate = source.IssueDate;
        target.ExpirationDate = source.ExpirationDate;
    }

    private static void CopyTraining(EmployeeTraining target, EmployeeTraining source)
    {
        target.TrainingTitle = source.TrainingTitle;
        target.Provider = source.Provider;
        target.StartDate = source.StartDate;
        target.EndDate = source.EndDate;
        target.TrainingHours = source.TrainingHours;
    }

    private static void CopySkill(EmployeeSkill target, EmployeeSkill source)
    {
        target.SkillName = source.SkillName;
        target.Category = source.Category;
        target.Proficiency = source.Proficiency;
    }

    private static void CopyReference(EmployeeReference target, EmployeeReference source)
    {
        target.ReferenceName = source.ReferenceName;
        target.Relationship = source.Relationship;
        target.ContactDetails = source.ContactDetails;
    }
}

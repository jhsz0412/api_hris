using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class EmployeeProfileTests
{
    private sealed class FixedScopeResolver(EmployeeReadScope scope) : IEmployeeReadScopeResolver
    {
        public EmployeeReadScope Scope { get; set; } = scope;
        public EmployeeReadScope Resolve(string permission = "employees.read") => Scope;
    }

    private static async Task<(OrganizationDbContext Db, EmployeeService Employees, EmployeeProfileService Profiles)>
        CreateAsync(IEmployeeReadScopeResolver? scopeResolver = null)
    {
        var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await new OrganizationSeeder(db).SeedAsync();
        var repository = new OrganizationRepository(db);
        return (db, new EmployeeService(repository, scopeResolver),
            new EmployeeProfileService(repository, scopeResolver));
    }

    private static EmployeeRequest Input(string number, Guid? departmentId = null)
    {
        var employee = new EmployeeRequest
        {
            EmployeeNumber = number,
            FirstName = "Test",
            LastName = "Employee",
            DepartmentId = departmentId ?? OrganizationSeeder.HrDepartmentId,
            PositionId = OrganizationSeeder.HrOfficerPositionId,
            EmploymentTypeId = OrganizationSeeder.PermanentTypeId,
            EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
            OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        };
        return employee;
    }

    private static EmployeePersonalInformationRequest Personal(
        string birthDate = "1990-05-06", string? birthPlace = "Cebu City", string sex = "F",
        string? civilStatus = "M", string? citizenship = "PHL", string? bloodType = "O+",
        byte[]? rowVersion = null) => new()
    {
        BirthDate = DateOnly.Parse(birthDate),
        BirthPlace = birthPlace,
        SexCode = sex,
        CivilStatusCode = civilStatus,
        Citizenship = citizenship,
        BloodType = bloodType,
        RowVersion = rowVersion
    };

    private static EmployeeAddressRequest Address(
        string? addressType = "Residential", string? line1 = "12 Mabini Street",
        string? city = "Cebu City", string? province = "Cebu", string? postalCode = "6000",
        byte[]? rowVersion = null) => new()
    {
        AddressType = addressType,
        AddressLine1 = line1,
        AddressLine2 = "Unit 4",
        Barangay = "Lahug",
        City = city,
        Province = province,
        PostalCode = postalCode,
        Country = "Philippines",
        RowVersion = rowVersion
    };

    private static EmployeeFamilyMemberRequest Family(
        string? relationship = "Child", string? fullName = "Maria Employee",
        string? dateOfBirth = "2015-03-04", bool isDependent = true, byte[]? rowVersion = null) => new()
    {
        FullName = fullName,
        Relationship = relationship,
        DateOfBirth = dateOfBirth is null ? null : DateOnly.Parse(dateOfBirth),
        SexCode = "F",
        Occupation = "Student",
        Employer = "School",
        ContactNumber = "+63 917 555 0101",
        IsDependent = isDependent,
        RowVersion = rowVersion
    };

    private static EmployeeGovernmentIdentificationRequest GovernmentId(
        string? idType = "GSIS", string? number = "1234-5678-901",
        string? issueDate = "2020-01-01", string? expiryDate = "2030-01-01",
        byte[]? rowVersion = null) => new()
    {
        IdType = idType,
        Number = number,
        IssueDate = issueDate is null ? null : DateOnly.Parse(issueDate),
        ExpiryDate = expiryDate is null ? null : DateOnly.Parse(expiryDate),
        RowVersion = rowVersion
    };

    [Fact]
    public async Task ProfileCrudValidatesNormalizesAuditsAndMasksIdentifiers()
    {
        var (db, employees, profiles) = await CreateAsync();
        await using var _ = db;

        var employee = await employees.SaveAsync(null, Input("PROF-01", OrganizationSeeder.HrDepartmentId), default);
        var empty = await profiles.GetAsync(employee.Id, false, default);
        Assert.False(empty.IsArchived);
        Assert.True(empty.IdentifiersMasked);
        Assert.Null(empty.PersonalInformation);
        Assert.Null(empty.ContactInformation);
        Assert.Empty(empty.Addresses);
        Assert.Empty(empty.EmergencyContacts);
        Assert.Empty(empty.FamilyMembers);
        Assert.Empty(empty.GovernmentIdentifications);

        var created = await profiles.SavePersonalInformationAsync(employee.Id,
            Personal(birthPlace: "  Cebu City  ", sex: "f", civilStatus: "m", citizenship: "phl",
                bloodType: "o+"), false, default);
        var personal = Assert.IsType<EmployeePersonalInformationResponse>(created.PersonalInformation);
        Assert.Equal(new DateOnly(1990, 5, 6), personal.BirthDate);
        Assert.Equal("Cebu City", personal.BirthPlace);
        Assert.Equal("F", personal.SexCode);
        Assert.Equal("M", personal.CivilStatusCode);
        Assert.Equal("PHL", personal.Citizenship);
        Assert.Equal("O+", personal.BloodType);
        Assert.NotEqual(default, personal.CreatedAtUtc);
        Assert.Null(personal.UpdatedAtUtc);

        // The profile is authoritative and keeps legacy Employee columns synchronized.
        var mirrored = await db.Employees.AsNoTracking().SingleAsync(e => e.Id == employee.Id);
        Assert.Equal(new DateOnly(1990, 5, 6), mirrored.DateOfBirth);
        Assert.Equal("F", mirrored.SexCode);
        Assert.Equal("M", mirrored.CivilStatusCode);
        Assert.Equal("PHL", mirrored.NationalityCode);

        var updated = await profiles.SavePersonalInformationAsync(employee.Id,
            Personal(birthPlace: "Manila", bloodType: "AB+", rowVersion: personal.RowVersion), false, default);
        Assert.Equal("Manila", updated.PersonalInformation!.BirthPlace);
        Assert.Equal("AB+", updated.PersonalInformation.BloodType);
        Assert.NotNull(updated.PersonalInformation.UpdatedAtUtc);
        await Assert.ThrowsAsync<StaleRecordException>(() => profiles.SavePersonalInformationAsync(employee.Id,
            Personal(rowVersion: [9]), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SavePersonalInformationAsync(employee.Id,
            Personal(birthDate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1).ToString("yyyy-MM-dd"),
                rowVersion: updated.PersonalInformation!.RowVersion), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SavePersonalInformationAsync(employee.Id,
            Personal(sex: "X", rowVersion: updated.PersonalInformation!.RowVersion), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SavePersonalInformationAsync(employee.Id,
            Personal(citizenship: "Filipino", rowVersion: updated.PersonalInformation!.RowVersion), false, default));

        // Once the profile exists, employee master updates cannot overwrite personal information.
        var currentEmployee = await db.Employees.AsNoTracking().SingleAsync(e => e.Id == employee.Id);
        var masterUpdate = await employees.SaveAsync(employee.Id, new EmployeeRequest
        {
            EmployeeNumber = "PROF-01",
            FirstName = "Test",
            LastName = "Employee",
            DateOfBirth = new DateOnly(2000, 1, 2),
            SexCode = "M",
            CivilStatusCode = "S",
            NationalityCode = "USA",
            DepartmentId = OrganizationSeeder.HrDepartmentId,
            PositionId = OrganizationSeeder.HrOfficerPositionId,
            EmploymentTypeId = OrganizationSeeder.PermanentTypeId,
            EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
            OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1),
            RowVersion = currentEmployee.RowVersion
        }, default);
        Assert.Equal(new DateOnly(1990, 5, 6), masterUpdate.DateOfBirth);
        Assert.Equal("F", masterUpdate.SexCode);
        Assert.Equal("M", masterUpdate.CivilStatusCode);
        Assert.Equal("PHL", masterUpdate.NationalityCode);

        // Contact information (1:1).
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SaveContactInformationAsync(employee.Id,
            new EmployeeContactInformationRequest(), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SaveContactInformationAsync(employee.Id,
            new EmployeeContactInformationRequest { PersonalEmail = "not-an-email" }, false, default));
        var contactSaved = await profiles.SaveContactInformationAsync(employee.Id,
            new EmployeeContactInformationRequest
            {
                PersonalEmail = "  private.person@example.com ",
                MobileNumber = " +63 917 555 0199 ",
                TelephoneNumber = "(032) 255-0100"
            }, false, default);
        Assert.Equal("private.person@example.com", contactSaved.ContactInformation!.PersonalEmail);
        Assert.Equal("+63 917 555 0199", contactSaved.ContactInformation.MobileNumber);
        var contactUpdated = await profiles.SaveContactInformationAsync(employee.Id,
            new EmployeeContactInformationRequest
            {
                PersonalEmail = "private.person@example.com",
                MobileNumber = "09171234567",
                TelephoneNumber = "(032) 255-0101",
                RowVersion = contactSaved.ContactInformation.RowVersion
            }, false, default);
        Assert.Equal("09171234567", contactUpdated.ContactInformation!.MobileNumber);
        Assert.NotNull(contactUpdated.ContactInformation.UpdatedAtUtc);
        await Assert.ThrowsAsync<StaleRecordException>(() => profiles.SaveContactInformationAsync(employee.Id,
            new EmployeeContactInformationRequest { PersonalEmail = "x@example.com", RowVersion = [1] }, false, default));

        // Addresses (1:many, one record per address type).
        var residential = await profiles.CreateAddressAsync(employee.Id, Address(), false, default);
        var residentialId = Assert.Single(residential.Addresses).Id;
        Assert.Equal("Residential", residential.Addresses[0].AddressType);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            profiles.CreateAddressAsync(employee.Id, Address(addressType: "residential"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            profiles.CreateAddressAsync(employee.Id, Address(addressType: "Unknown"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            profiles.CreateAddressAsync(employee.Id, Address(postalCode: "12"), false, default));
        var withTwo = await profiles.CreateAddressAsync(employee.Id, Address(addressType: "Permanent",
            line1: "5 Rizal Avenue", city: "Davao City", province: "Davao del Sur"), false, default);
        Assert.Equal(2, withTwo.Addresses.Length);
        var permanentId = withTwo.Addresses.Single(a => a.AddressType == "Permanent").Id;
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.UpdateAddressAsync(employee.Id, permanentId,
            Address(addressType: "Residential", rowVersion: withTwo.Addresses.Single(a => a.Id == permanentId).RowVersion),
            false, default));
        await Assert.ThrowsAsync<StaleRecordException>(() => profiles.UpdateAddressAsync(employee.Id, permanentId,
            Address(addressType: "Permanent", rowVersion: [7]), false, default));
        var addressUpdated = await profiles.UpdateAddressAsync(employee.Id, permanentId,
            Address(addressType: "Permanent", line1: "5 Rizal Avenue", city: "Makati City", province: "Metro Manila",
                rowVersion: withTwo.Addresses.Single(a => a.Id == permanentId).RowVersion), false, default);
        Assert.Equal("Makati City", addressUpdated.Addresses.Single(a => a.Id == permanentId).City);
        var residentialVersion = withTwo.Addresses.Single(a => a.Id == residentialId).RowVersion;
        var afterDelete = await profiles.DeleteAddressAsync(employee.Id, residentialId,
            new EmployeeProfileDeleteRequest { RowVersion = residentialVersion }, false, default);
        Assert.Equal(permanentId, Assert.Single(afterDelete.Addresses).Id);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.DeleteAddressAsync(employee.Id, residentialId,
            new EmployeeProfileDeleteRequest { RowVersion = residentialVersion }, false, default));

        // Emergency contacts (1:many).
        var emergency = await profiles.CreateEmergencyContactAsync(employee.Id,
            new EmployeeEmergencyContactRequest
            {
                FullName = "  Liza Employee ", Relationship = "  Sister ", ContactNumber = " +63 918 555 0102 ",
                Address = "  Cebu City "
            }, false, default);
        var emergencyId = Assert.Single(emergency.EmergencyContacts).Id;
        Assert.Equal("Liza Employee", emergency.EmergencyContacts[0].FullName);
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEmergencyContactAsync(employee.Id,
            new EmployeeEmergencyContactRequest
            {
                FullName = "Bad Phone", Relationship = "Friend", ContactNumber = "abc"
            }, false, default));
        var emergencyUpdated = await profiles.UpdateEmergencyContactAsync(employee.Id, emergencyId,
            new EmployeeEmergencyContactRequest
            {
                FullName = "Liza Employee", Relationship = "Sister", ContactNumber = "+63 918 555 0103",
                Address = "Cebu City", RowVersion = emergency.EmergencyContacts[0].RowVersion
            }, false, default);
        Assert.Equal("+63 918 555 0103", emergencyUpdated.EmergencyContacts.Single().ContactNumber);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.UpdateEmergencyContactAsync(employee.Id,
            Guid.NewGuid(), new EmployeeEmergencyContactRequest
            {
                FullName = "Missing", Relationship = "Friend", ContactNumber = "0917 555 0104"
            }, false, default));
        var afterEmergencyDelete = await profiles.DeleteEmergencyContactAsync(employee.Id, emergencyId,
            new EmployeeProfileDeleteRequest { RowVersion = emergencyUpdated.EmergencyContacts.Single().RowVersion },
            false, default);
        Assert.Empty(afterEmergencyDelete.EmergencyContacts);

        // Family members and dependents (1:many, single spouse).
        await Assert.ThrowsAsync<ArgumentException>(() =>
            profiles.CreateFamilyMemberAsync(employee.Id, Family(relationship: "Cousin"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            profiles.CreateFamilyMemberAsync(employee.Id, Family(dateOfBirth: "2999-01-01"), false, default));
        var spouse = await profiles.CreateFamilyMemberAsync(employee.Id,
            Family(relationship: "spouse", fullName: "Jose Employee", dateOfBirth: "1989-02-03",
                isDependent: false), false, default);
        var spouseId = Assert.Single(spouse.FamilyMembers).Id;
        Assert.Equal("Spouse", spouse.FamilyMembers[0].Relationship);
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.CreateFamilyMemberAsync(employee.Id,
            Family(relationship: "Spouse", fullName: "Another Spouse"), false, default));
        var withChild = await profiles.CreateFamilyMemberAsync(employee.Id, Family(), false, default);
        var childId = withChild.FamilyMembers.Single(m => m.Relationship == "Child").Id;
        Assert.True(withChild.FamilyMembers.Single(m => m.Id == childId).IsDependent);
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.UpdateFamilyMemberAsync(employee.Id, childId,
            Family(relationship: "Spouse", fullName: "Maria Employee",
                rowVersion: withChild.FamilyMembers.Single(m => m.Id == childId).RowVersion), false, default));
        var familyUpdated = await profiles.UpdateFamilyMemberAsync(employee.Id, childId,
            Family(relationship: "Child", fullName: "Maria Employee", dateOfBirth: "2016-04-05",
                rowVersion: withChild.FamilyMembers.Single(m => m.Id == childId).RowVersion), false, default);
        Assert.Equal(new DateOnly(2016, 4, 5),
            familyUpdated.FamilyMembers.Single(m => m.Id == childId).DateOfBirth);
        await profiles.DeleteFamilyMemberAsync(employee.Id, spouseId,
            new EmployeeProfileDeleteRequest
            {
                RowVersion = familyUpdated.FamilyMembers.Single(m => m.Id == spouseId).RowVersion
            }, false, default);
        var childNowSpouse = await profiles.UpdateFamilyMemberAsync(employee.Id, childId,
            Family(relationship: "Spouse", fullName: "Maria Employee", dateOfBirth: "1992-04-05",
                rowVersion: familyUpdated.FamilyMembers.Single(m => m.Id == childId).RowVersion), false, default);
        Assert.Equal("Spouse", childNowSpouse.FamilyMembers.Single(m => m.Id == childId).Relationship);

        // Government identifications: formats, uniqueness, masking and audit.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            profiles.CreateGovernmentIdentificationAsync(employee.Id, GovernmentId(number: "12345"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateGovernmentIdentificationAsync(employee.Id,
            GovernmentId(idType: "GSIS", number: "12345678901", issueDate: "2030-01-01", expiryDate: "2020-01-01"),
            false, default));
        var gsisMasked = await profiles.CreateGovernmentIdentificationAsync(employee.Id,
            GovernmentId(number: "1234-5678-901"), false, default);
        var gsis = Assert.Single(gsisMasked.GovernmentIdentifications);
        Assert.Equal("GSIS", gsis.IdType);
        Assert.True(gsis.IsMasked);
        Assert.Equal("****8901", gsis.Number);
        Assert.True(gsisMasked.IdentifiersMasked);
        var gsisFull = await profiles.GetAsync(employee.Id, true, default);
        Assert.False(gsisFull.IdentifiersMasked);
        Assert.Equal("12345678901", gsisFull.GovernmentIdentifications.Single().Number);
        Assert.False(gsisFull.GovernmentIdentifications.Single().IsMasked);
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.CreateGovernmentIdentificationAsync(
            employee.Id, GovernmentId(number: "99999999999"), false, default));
        var other = await profiles.CreateGovernmentIdentificationAsync(employee.Id,
            GovernmentId(idType: "Other", number: "ab-1234", issueDate: null, expiryDate: null), false, default);
        Assert.Equal("****1234", other.GovernmentIdentifications.Single(x => x.IdType == "Other").Number);
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.CreateGovernmentIdentificationAsync(
            employee.Id, GovernmentId(idType: "Other", number: "AB-1234", issueDate: null, expiryDate: null),
            false, default));
        var secondOther = await profiles.CreateGovernmentIdentificationAsync(employee.Id,
            GovernmentId(idType: "Other", number: "CD-5678", issueDate: null, expiryDate: null), true, default);
        Assert.Equal(3, secondOther.GovernmentIdentifications.Length);
        Assert.All(secondOther.GovernmentIdentifications, x => Assert.False(x.IsMasked));
        var gsisId = gsisFull.GovernmentIdentifications.Single().Id;
        var gsisVersion = gsisFull.GovernmentIdentifications.Single().RowVersion;
        await Assert.ThrowsAsync<StaleRecordException>(() => profiles.UpdateGovernmentIdentificationAsync(
            employee.Id, gsisId, GovernmentId(number: "12345678902", rowVersion: [3]), false, default));
        var gsisUpdated = await profiles.UpdateGovernmentIdentificationAsync(employee.Id, gsisId,
            GovernmentId(number: "12345678902", rowVersion: gsisVersion), true, default);
        Assert.Equal("12345678902",
            gsisUpdated.GovernmentIdentifications.Single(x => x.Id == gsisId).Number);
        var afterGsisDelete = await profiles.DeleteGovernmentIdentificationAsync(employee.Id, gsisId,
            new EmployeeProfileDeleteRequest
            {
                RowVersion = gsisUpdated.GovernmentIdentifications.Single(x => x.Id == gsisId).RowVersion
            }, false, default);
        Assert.DoesNotContain(afterGsisDelete.GovernmentIdentifications, x => x.Id == gsisId);

        // Audit tracking records entities and field names, never sensitive values.
        var audit = await db.AuditLogs.AsNoTracking().ToListAsync();
        Assert.Contains(audit, a => a.Entity == "EmployeePersonalInformation" && a.Action is "Added" or "Modified");
        Assert.Contains(audit, a => a.Entity == "EmployeeAddress" && a.Action == "Added");
        Assert.Contains(audit, a => a.Entity == "EmployeeFamilyMember" && a.Action == "Deleted");
        Assert.Contains(audit, a => a.Entity == "EmployeeGovernmentIdentification" && a.Action == "Added");
        var auditText = string.Join("|", audit.Select(a => $"{a.RecordKey}|{a.Fields}"));
        foreach (var secret in new[] { "12345678901", "12345678902", "123456789", "AB-1234", "CD-5678",
                     "private.person@example.com", "09171234567", "Maria Employee" })
            Assert.DoesNotContain(secret, auditText, StringComparison.Ordinal);

        // Archived employees are read-only for profile writes, while still readable.
        var current = await db.Employees.AsNoTracking().SingleAsync(e => e.Id == employee.Id);
        var archived = await employees.ArchiveAsync(employee.Id, current.RowVersion, Guid.NewGuid(), default);
        Assert.True(archived.IsArchived);
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SavePersonalInformationAsync(employee.Id,
            Personal(), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateAddressAsync(employee.Id,
            Address(addressType: "Mailing"), false, default));
        var archivedProfile = await profiles.GetAsync(employee.Id, false, default);
        Assert.True(archivedProfile.IsArchived);
        Assert.Equal("Manila", archivedProfile.PersonalInformation!.BirthPlace);
    }

    [Fact]
    public async Task ProfileOperationsRespectEmployeeReadScopeForReadsAndWrites()
    {
        var resolver = new FixedScopeResolver(EmployeeReadScope.None);
        var (db, employees, profiles) = await CreateAsync(resolver);
        await using var _ = db;

        var own = await employees.SaveAsync(null, Input("SCOPE-A", OrganizationSeeder.HrDepartmentId), default);
        var other = await employees.SaveAsync(null, Input("SCOPE-B", OrganizationSeeder.AdminDepartmentId), default);
        resolver.Scope = EmployeeReadScope.Global;
        await profiles.SavePersonalInformationAsync(own.Id, Personal(), false, default);
        await profiles.SavePersonalInformationAsync(other.Id, Personal(birthDate: "1988-01-02"), false, default);

        resolver.Scope = EmployeeReadScope.None;
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.GetAsync(own.Id, false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            profiles.SaveContactInformationAsync(own.Id, new EmployeeContactInformationRequest
            {
                PersonalEmail = "none@example.com"
            }, false, default));

        resolver.Scope = new EmployeeReadScope(false, own.Id, IncludeOwn: true, IncludeTeam: false, []);
        Assert.Equal(own.Id, (await profiles.GetAsync(own.Id, false, default)).EmployeeId);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.GetAsync(other.Id, false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.CreateAddressAsync(other.Id,
            Address(), false, default));
        var savedOwn = await profiles.SaveContactInformationAsync(own.Id,
            new EmployeeContactInformationRequest { PersonalEmail = "own@example.com" }, false, default);
        Assert.Equal("own@example.com", savedOwn.ContactInformation!.PersonalEmail);

        resolver.Scope = new EmployeeReadScope(false, null, false, false, [OrganizationSeeder.HrDepartmentId]);
        Assert.Equal(own.Id, (await profiles.GetAsync(own.Id, false, default)).EmployeeId);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.GetAsync(other.Id, false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.CreateEmergencyContactAsync(other.Id,
            new EmployeeEmergencyContactRequest
            {
                FullName = "Blocked Contact", Relationship = "Friend", ContactNumber = "0917 555 0199"
            }, false, default));

        resolver.Scope = new EmployeeReadScope(false, own.Id, IncludeOwn: false, IncludeTeam: true, []);
        Assert.Equal(own.Id, (await profiles.GetAsync(own.Id, false, default)).EmployeeId);
    }

    [Fact]
    public async Task DirectoryListSearchAndProfileDtosNeverExposeConfidentialProfileValues()
    {
        var (db, employees, profiles) = await CreateAsync();
        await using var _ = db;

        var employee = await employees.SaveAsync(null, new EmployeeRequest
        {
            EmployeeNumber = "CONF-01",
            FirstName = "Confidential",
            LastName = "Person",
            DateOfBirth = new DateOnly(1990, 1, 1),
            SexCode = "F",
            CivilStatusCode = "M",
            NationalityCode = "PHL",
            WorkEmail = "work@example.com",
            DepartmentId = OrganizationSeeder.HrDepartmentId,
            PositionId = OrganizationSeeder.HrOfficerPositionId,
            EmploymentTypeId = OrganizationSeeder.PermanentTypeId,
            EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
            OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        }, default);

        await profiles.SavePersonalInformationAsync(employee.Id,
            Personal(birthPlace: "Secret Island", bloodType: "AB-"), false, default);
        await profiles.SaveContactInformationAsync(employee.Id, new EmployeeContactInformationRequest
        {
            PersonalEmail = "hidden.personal@example.com",
            MobileNumber = "+63 917 000 7777",
            TelephoneNumber = "(032) 000-7777"
        }, false, default);
        await profiles.CreateAddressAsync(employee.Id, Address(line1: "77 Hidden Lane"), false, default);
        await profiles.CreateEmergencyContactAsync(employee.Id, new EmployeeEmergencyContactRequest
        {
            FullName = "Secret Emergency Contact", Relationship = "Sister",
            ContactNumber = "+63 918 000 8888", Address = "Hidden Street"
        }, false, default);
        await profiles.CreateFamilyMemberAsync(employee.Id, Family(relationship: "Child",
            fullName: "Secret Family Member"), false, default);
        await profiles.CreateGovernmentIdentificationAsync(employee.Id,
            GovernmentId(number: "98765432109"), true, default);

        // Directory search only matches public master identity fields, never profile data.
        foreach (var term in new[]
                 {
                     "hidden.personal@example.com", "Secret Island", "Secret Emergency Contact",
                     "Secret Family Member", "98765432109", "Hidden Lane", "000-7777"
                 })
        {
            var page = await employees.DirectoryAsync(new EmployeeDirectoryQuery { Search = term }, true, default);
            Assert.Equal(0, page.Total);
        }

        var publicPage = await employees.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "CONF-01" }, false, default);
        var publicRow = Assert.Single(publicPage.Items);
        Assert.Null(publicRow.DateOfBirth);
        Assert.Null(publicRow.SexCode);
        Assert.Null(publicRow.CivilStatusCode);
        Assert.Null(publicRow.NationalityCode);
        var publicJson = JsonSerializer.Serialize(publicPage);
        Assert.DoesNotContain("hidden.personal@example.com", publicJson, StringComparison.Ordinal);
        Assert.DoesNotContain("98765432109", publicJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret Island", publicJson, StringComparison.Ordinal);
        Assert.DoesNotContain("77 Hidden Lane", publicJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret Emergency Contact", publicJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret Family Member", publicJson, StringComparison.Ordinal);

        var publicList = await employees.ListAsync(false, false, default);
        var publicListJson = JsonSerializer.Serialize(publicList);
        Assert.DoesNotContain("hidden.personal@example.com", publicListJson, StringComparison.Ordinal);
        Assert.DoesNotContain("98765432109", publicListJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret Island", publicListJson, StringComparison.Ordinal);
        Assert.Null(publicList.Single(e => e.Id == employee.Id).DateOfBirth);

        var publicProfile = await profiles.GetAsync(employee.Id, false, default);
        Assert.True(publicProfile.IdentifiersMasked);
        Assert.Equal("****2109", publicProfile.GovernmentIdentifications.Single().Number);
        Assert.DoesNotContain("98765432109", JsonSerializer.Serialize(publicProfile), StringComparison.Ordinal);
        var privateProfile = await profiles.GetAsync(employee.Id, true, default);
        Assert.Equal("98765432109", privateProfile.GovernmentIdentifications.Single().Number);

        // The audit trail records only field names, not identifiers, contact data or family names.
        var audit = await db.AuditLogs.AsNoTracking().ToListAsync();
        Assert.NotEmpty(audit);
        var auditText = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(string.Join("|",
            audit.Select(a => $"{a.Entity}:{a.RecordKey}:{a.Action}:{a.Fields}"))));
        foreach (var secret in new[]
                 {
                     "98765432109", "hidden.personal@example.com", "Secret Island", "77 Hidden Lane",
                     "Secret Emergency Contact", "Secret Family Member", "000-7777"
                 })
            Assert.DoesNotContain(secret, auditText, StringComparison.Ordinal);
    }
}

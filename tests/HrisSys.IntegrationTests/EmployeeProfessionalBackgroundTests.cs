using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class EmployeeProfessionalBackgroundTests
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

    private static EmployeeRequest Input(string number) => new()
    {
        EmployeeNumber = number,
        FirstName = "Test",
        LastName = "Employee",
        DepartmentId = OrganizationSeeder.HrDepartmentId,
        PositionId = OrganizationSeeder.HrOfficerPositionId,
        EmploymentTypeId = OrganizationSeeder.PermanentTypeId,
        EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
        OriginalHireDate = new DateOnly(2020, 1, 1),
        CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
    };

    private static string Day(int offsetFromToday) =>
        DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offsetFromToday).ToString("yyyy-MM-dd");

    private static DateOnly Date(int offsetFromToday) =>
        DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offsetFromToday);

    private static EmployeeEducationRequest Education(string? level = "College",
        string? school = "University of San Carlos", string? degree = "BS Computer Science",
        string? start = "2010-06-01", string? end = "2014-03-31", string? honors = "Cum Laude",
        byte[]? rowVersion = null) => new()
    {
        EducationLevel = level,
        School = school,
        Degree = degree,
        StartDate = start is null ? null : DateOnly.Parse(start),
        EndDate = end is null ? null : DateOnly.Parse(end),
        Honors = honors,
        RowVersion = rowVersion
    };

    private static EmployeeWorkExperienceRequest Work(string? employer = "Acme Corp",
        string? position = "Software Engineer", string? start = "2015-01-05", string? end = "2019-12-31",
        string? responsibilities = "Built internal systems", byte[]? rowVersion = null) => new()
    {
        Employer = employer,
        Position = position,
        StartDate = start is null ? null : DateOnly.Parse(start),
        EndDate = end is null ? null : DateOnly.Parse(end),
        Responsibilities = responsibilities,
        RowVersion = rowVersion
    };

    private static EmployeeEligibilityRequest Eligibility(string? type = "Career Service Professional",
        string? rating = "85.50", string? examDate = "2016-08-14", string? reference = "CSC-2016-001",
        byte[]? rowVersion = null) => new()
    {
        EligibilityType = type,
        Rating = rating,
        ExaminationDate = examDate is null ? null : DateOnly.Parse(examDate),
        LicenseReference = reference,
        RowVersion = rowVersion
    };

    private static EmployeeLicenseRequest License(string? name = "Registered Nurse",
        string? number = "RN-123456", string? authority = "Professional Regulation Commission",
        string? issue = "2020-01-01", string? expiration = "2030-01-01", byte[]? rowVersion = null) => new()
    {
        LicenseName = name,
        LicenseNumber = number,
        IssuingAuthority = authority,
        IssueDate = issue is null ? null : DateOnly.Parse(issue),
        ExpirationDate = expiration is null ? null : DateOnly.Parse(expiration),
        RowVersion = rowVersion
    };

    private static EmployeeTrainingRequest Training(string? title = "Leadership Seminar",
        string? provider = "Civil Service Commission", string? start = "2021-05-03", string? end = "2021-05-05",
        decimal? hours = 24.50m, byte[]? rowVersion = null) => new()
    {
        TrainingTitle = title,
        Provider = provider,
        StartDate = start is null ? null : DateOnly.Parse(start),
        EndDate = end is null ? null : DateOnly.Parse(end),
        TrainingHours = hours,
        RowVersion = rowVersion
    };

    private static EmployeeSkillRequest Skill(string? name = "C#", string? category = "Technical",
        string? proficiency = "Advanced", byte[]? rowVersion = null) => new()
    {
        SkillName = name,
        Category = category,
        Proficiency = proficiency,
        RowVersion = rowVersion
    };

    private static EmployeeReferenceRequest Reference(string? name = "Jane Doe",
        string? relationship = "Former Supervisor", string? contact = "jane@example.com / +63 917 555 0100",
        byte[]? rowVersion = null) => new()
    {
        ReferenceName = name,
        Relationship = relationship,
        ContactDetails = contact,
        RowVersion = rowVersion
    };

    [Fact]
    public async Task ProfessionalBackgroundRecordsCrudNormalizeValidateAndAudit()
    {
        var (db, employees, profiles) = await CreateAsync();
        await using var _ = db;

        var employee = await employees.SaveAsync(null, Input("PROF-P8-01"), default);
        var empty = await profiles.GetAsync(employee.Id, false, default);
        Assert.Empty(empty.Education);
        Assert.Empty(empty.WorkExperiences);
        Assert.Empty(empty.Eligibilities);
        Assert.Empty(empty.Licenses);
        Assert.Empty(empty.Trainings);
        Assert.Empty(empty.Skills);
        Assert.Empty(empty.References);

        var withEducation = await profiles.CreateEducationAsync(employee.Id,
            Education(level: "  College  ", school: "  University of San Carlos  ",
                degree: "  BS Computer Science  ", honors: "  Cum Laude  "), false, default);
        var education = Assert.Single(withEducation.Education);
        Assert.Equal("College", education.EducationLevel);
        Assert.Equal("University of San Carlos", education.School);
        Assert.Equal("BS Computer Science", education.Degree);
        Assert.Equal("Cum Laude", education.Honors);
        Assert.Equal(new DateOnly(2010, 6, 1), education.StartDate);
        Assert.Equal(new DateOnly(2014, 3, 31), education.EndDate);
        Assert.NotEqual(Guid.Empty, education.Id);
        Assert.NotEqual(default, education.CreatedAtUtc);
        Assert.Null(education.UpdatedAtUtc);

        // Open-ended current studies are allowed and optional fields normalize to null.
        var secondEducation = await profiles.CreateEducationAsync(employee.Id,
            Education(level: "Graduate Studies", school: "University of the Philippines", degree: "  ",
                end: null, honors: " "), false, default);
        Assert.Equal(2, secondEducation.Education.Length);
        var currentStudies = secondEducation.Education.Single(x => x.School == "University of the Philippines");
        Assert.Null(currentStudies.EndDate);
        Assert.Null(currentStudies.Degree);
        Assert.Null(currentStudies.Honors);

        var updatedEducation = await profiles.UpdateEducationAsync(employee.Id, education.Id,
            Education(honors: "Magna Cum Laude", rowVersion: education.RowVersion), false, default);
        var editedEducation = updatedEducation.Education.Single(x => x.Id == education.Id);
        Assert.Equal("Magna Cum Laude", editedEducation.Honors);
        Assert.NotNull(editedEducation.UpdatedAtUtc);
        await Assert.ThrowsAsync<StaleRecordException>(() => profiles.UpdateEducationAsync(employee.Id,
            education.Id, Education(rowVersion: [9]), false, default));
        await Assert.ThrowsAsync<StaleRecordException>(() => profiles.DeleteEducationAsync(employee.Id,
            education.Id, new EmployeeProfileDeleteRequest { RowVersion = [9] }, false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.DeleteEducationAsync(employee.Id,
            Guid.NewGuid(), new EmployeeProfileDeleteRequest { RowVersion = editedEducation.RowVersion },
            false, default));

        var withWork = await profiles.CreateWorkExperienceAsync(employee.Id,
            Work(employer: "  Acme Corp  ", responsibilities: "  Built internal systems  "), false, default);
        var work = Assert.Single(withWork.WorkExperiences);
        Assert.Equal("Acme Corp", work.Employer);
        Assert.Equal("Built internal systems", work.Responsibilities);

        var withEligibility = await profiles.CreateEligibilityAsync(employee.Id,
            Eligibility(type: "  Career Service Professional  ", rating: " 85.50 "), false, default);
        var eligibility = Assert.Single(withEligibility.Eligibilities);
        Assert.Equal("Career Service Professional", eligibility.EligibilityType);
        Assert.Equal("85.50", eligibility.Rating);

        var withLicense = await profiles.CreateLicenseAsync(employee.Id,
            License(name: "  Registered Nurse  ", number: " RN-123456 "), false, default);
        var license = Assert.Single(withLicense.Licenses);
        Assert.Equal("Registered Nurse", license.LicenseName);
        Assert.Equal("RN-123456", license.LicenseNumber);
        Assert.False(license.IsExpired);
        Assert.False(license.IsExpiringSoon);

        var withTraining = await profiles.CreateTrainingAsync(employee.Id,
            Training(title: "  Leadership Seminar  ", hours: 24.50m), false, default);
        var training = Assert.Single(withTraining.Trainings);
        Assert.Equal("Leadership Seminar", training.TrainingTitle);
        Assert.Equal(24.50m, training.TrainingHours);

        var withSkill = await profiles.CreateSkillAsync(employee.Id,
            Skill(name: "  C#  ", category: " Technical ", proficiency: " Advanced "), false, default);
        var skill = Assert.Single(withSkill.Skills);
        Assert.Equal("C#", skill.SkillName);
        Assert.Equal("Technical", skill.Category);
        Assert.Equal("Advanced", skill.Proficiency);

        var withReference = await profiles.CreateReferenceAsync(employee.Id,
            Reference(name: "  Jane Doe  "), false, default);
        var reference = Assert.Single(withReference.References);
        Assert.Equal("Jane Doe", reference.ReferenceName);

        // Full profile round-trips every professional section.
        var full = await profiles.GetAsync(employee.Id, false, default);
        Assert.Equal(2, full.Education.Length);
        Assert.Single(full.WorkExperiences);
        Assert.Single(full.Eligibilities);
        Assert.Single(full.Licenses);
        Assert.Single(full.Trainings);
        Assert.Single(full.Skills);
        Assert.Single(full.References);

        // Updates preserve the record id and enforce optimistic concurrency.
        var updatedWork = await profiles.UpdateWorkExperienceAsync(employee.Id, work.Id,
            Work(position: "Senior Software Engineer", end: null, rowVersion: work.RowVersion), false, default);
        Assert.Equal("Senior Software Engineer",
            updatedWork.WorkExperiences.Single(x => x.Id == work.Id).Position);
        Assert.Null(updatedWork.WorkExperiences.Single(x => x.Id == work.Id).EndDate);

        var updatedEligibility = await profiles.UpdateEligibilityAsync(employee.Id, eligibility.Id,
            Eligibility(rating: "88.00", rowVersion: eligibility.RowVersion), false, default);
        Assert.Equal("88.00",
            updatedEligibility.Eligibilities.Single(x => x.Id == eligibility.Id).Rating);

        var updatedLicense = await profiles.UpdateLicenseAsync(employee.Id, license.Id,
            License(number: "RN-654321", rowVersion: license.RowVersion), false, default);
        Assert.Equal("RN-654321",
            updatedLicense.Licenses.Single(x => x.Id == license.Id).LicenseNumber);

        var updatedTraining = await profiles.UpdateTrainingAsync(employee.Id, training.Id,
            Training(hours: 32m, rowVersion: training.RowVersion), false, default);
        Assert.Equal(32m, updatedTraining.Trainings.Single(x => x.Id == training.Id).TrainingHours);

        var updatedSkill = await profiles.UpdateSkillAsync(employee.Id, skill.Id,
            Skill(proficiency: "Expert", rowVersion: skill.RowVersion), false, default);
        Assert.Equal("Expert", updatedSkill.Skills.Single(x => x.Id == skill.Id).Proficiency);

        var updatedReference = await profiles.UpdateReferenceAsync(employee.Id, reference.Id,
            Reference(relationship: "Former Manager", rowVersion: reference.RowVersion), false, default);
        Assert.Equal("Former Manager",
            updatedReference.References.Single(x => x.Id == reference.Id).Relationship);

        // Duplicate license numbers and skill names are rejected; different records remain allowed.
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.CreateLicenseAsync(employee.Id,
            License(number: "RN-654321"), false, default));
        var duplicateTarget = await profiles.CreateLicenseAsync(employee.Id,
            License(name: "Second License", number: "RN-SECOND"), false, default);
        var secondLicense = duplicateTarget.Licenses.Single(x => x.LicenseNumber == "RN-SECOND");
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.UpdateLicenseAsync(employee.Id,
            secondLicense.Id, License(name: "Second License", number: "RN-654321",
                rowVersion: secondLicense.RowVersion), false, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.CreateSkillAsync(employee.Id,
            Skill(name: "C#"), false, default));
        await profiles.CreateSkillAsync(employee.Id, Skill(name: "SQL"), false, default);

        // Date, hours and required-field validations.
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEducationAsync(employee.Id,
            Education(level: " "), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEducationAsync(employee.Id,
            Education(school: null), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEducationAsync(employee.Id,
            Education(start: "2020-06-01", end: "2020-01-01"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEducationAsync(employee.Id,
            Education(start: Day(1)), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateWorkExperienceAsync(employee.Id,
            Work(end: Day(1)), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateWorkExperienceAsync(employee.Id,
            Work(employer: null), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEligibilityAsync(employee.Id,
            Eligibility(examDate: Day(1)), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEligibilityAsync(employee.Id,
            Eligibility(type: null), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateLicenseAsync(employee.Id,
            License(name: null, number: "RN-NULL"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateLicenseAsync(employee.Id,
            License(number: "RN-DATE", issue: Day(1)), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateLicenseAsync(employee.Id,
            License(number: "RN-RANGE", issue: "2020-01-02", expiration: "2020-01-01"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateTrainingAsync(employee.Id,
            Training(hours: 0), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateTrainingAsync(employee.Id,
            Training(hours: -1), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateTrainingAsync(employee.Id,
            Training(hours: 12.345m), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateTrainingAsync(employee.Id,
            Training(provider: null), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateTrainingAsync(employee.Id,
            Training(start: "2021-05-05", end: "2021-05-03"), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateSkillAsync(employee.Id,
            Skill(name: "  "), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateSkillAsync(employee.Id,
            Skill(category: null), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateSkillAsync(employee.Id,
            Skill(proficiency: null), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateReferenceAsync(employee.Id,
            Reference(contact: " "), false, default));

        // Failed validations leave the persisted profile untouched.
        var unchanged = await profiles.GetAsync(employee.Id, false, default);
        Assert.Equal(2, unchanged.Education.Length);
        Assert.Equal(2, unchanged.Skills.Length);
        Assert.Equal(2, unchanged.Licenses.Length);

        // Deletes remove records and return the refreshed profile.
        var afterEducationDelete = await profiles.DeleteEducationAsync(employee.Id, education.Id,
            new EmployeeProfileDeleteRequest { RowVersion = editedEducation.RowVersion }, false, default);
        Assert.Single(afterEducationDelete.Education);
        var afterWorkDelete = await profiles.DeleteWorkExperienceAsync(employee.Id, work.Id,
            new EmployeeProfileDeleteRequest { RowVersion = updatedWork.WorkExperiences.Single(x => x.Id == work.Id).RowVersion },
            false, default);
        Assert.Empty(afterWorkDelete.WorkExperiences);
        var afterEligibilityDelete = await profiles.DeleteEligibilityAsync(employee.Id, eligibility.Id,
            new EmployeeProfileDeleteRequest
            {
                RowVersion = updatedEligibility.Eligibilities.Single(x => x.Id == eligibility.Id).RowVersion
            }, false, default);
        Assert.Empty(afterEligibilityDelete.Eligibilities);
        var afterLicenseDelete = await profiles.DeleteLicenseAsync(employee.Id, license.Id,
            new EmployeeProfileDeleteRequest
            {
                RowVersion = updatedLicense.Licenses.Single(x => x.Id == license.Id).RowVersion
            }, false, default);
        Assert.Single(afterLicenseDelete.Licenses);
        var afterTrainingDelete = await profiles.DeleteTrainingAsync(employee.Id, training.Id,
            new EmployeeProfileDeleteRequest
            {
                RowVersion = updatedTraining.Trainings.Single(x => x.Id == training.Id).RowVersion
            }, false, default);
        Assert.Empty(afterTrainingDelete.Trainings);
        var afterSkillDelete = await profiles.DeleteSkillAsync(employee.Id, skill.Id,
            new EmployeeProfileDeleteRequest
            {
                RowVersion = updatedSkill.Skills.Single(x => x.Id == skill.Id).RowVersion
            }, false, default);
        Assert.Single(afterSkillDelete.Skills);
        var afterReferenceDelete = await profiles.DeleteReferenceAsync(employee.Id, reference.Id,
            new EmployeeProfileDeleteRequest
            {
                RowVersion = updatedReference.References.Single(x => x.Id == reference.Id).RowVersion
            }, false, default);
        Assert.Empty(afterReferenceDelete.References);

        var audit = await db.AuditLogs.AsNoTracking().ToListAsync();
        Assert.Contains(audit, a => a.Entity == "EmployeeEducation" && a.Action == "Added");
        Assert.Contains(audit, a => a.Entity == "EmployeeEducation" && a.Action == "Modified");
        Assert.Contains(audit, a => a.Entity == "EmployeeEducation" && a.Action == "Deleted");
        Assert.Contains(audit, a => a.Entity == "EmployeeWorkExperience" && a.Action == "Added");
        Assert.Contains(audit, a => a.Entity == "EmployeeEligibility" && a.Action == "Added");
        Assert.Contains(audit, a => a.Entity == "EmployeeLicense" && a.Action == "Added");
        Assert.Contains(audit, a => a.Entity == "EmployeeTraining" && a.Action == "Added");
        Assert.Contains(audit, a => a.Entity == "EmployeeSkill" && a.Action == "Deleted");
        Assert.Contains(audit, a => a.Entity == "EmployeeReference" && a.Action == "Deleted");
    }

    [Fact]
    public async Task LicenseExpirationTrackingMarksExpiredAndExpiringSoonLicenses()
    {
        var (db, employees, profiles) = await CreateAsync();
        await using var _ = db;

        var employee = await employees.SaveAsync(null, Input("PROF-P8-02"), default);
        await profiles.CreateLicenseAsync(employee.Id,
            License(name: "Expired License", number: "LIC-EXPIRED", issue: Day(-60), expiration: Day(-1)),
            false, default);
        await profiles.CreateLicenseAsync(employee.Id,
            License(name: "Expiring Today", number: "LIC-TODAY", issue: Day(-60), expiration: Day(0)),
            false, default);
        await profiles.CreateLicenseAsync(employee.Id,
            License(name: "Expiring Soon", number: "LIC-SOON", issue: Day(-60), expiration: Day(30)),
            false, default);
        await profiles.CreateLicenseAsync(employee.Id,
            License(name: "Valid License", number: "LIC-VALID", issue: Day(-60), expiration: Day(31)),
            false, default);
        await profiles.CreateLicenseAsync(employee.Id,
            License(name: "Lifetime License", number: "LIC-LIFETIME", issue: Day(-60), expiration: null),
            false, default);

        var profile = await profiles.GetAsync(employee.Id, false, default);
        var expired = profile.Licenses.Single(x => x.LicenseNumber == "LIC-EXPIRED");
        Assert.True(expired.IsExpired);
        Assert.False(expired.IsExpiringSoon);
        var today = profile.Licenses.Single(x => x.LicenseNumber == "LIC-TODAY");
        Assert.False(today.IsExpired);
        Assert.True(today.IsExpiringSoon);
        var soon = profile.Licenses.Single(x => x.LicenseNumber == "LIC-SOON");
        Assert.False(soon.IsExpired);
        Assert.True(soon.IsExpiringSoon);
        var valid = profile.Licenses.Single(x => x.LicenseNumber == "LIC-VALID");
        Assert.False(valid.IsExpired);
        Assert.False(valid.IsExpiringSoon);
        var lifetime = profile.Licenses.Single(x => x.LicenseNumber == "LIC-LIFETIME");
        Assert.False(lifetime.IsExpired);
        Assert.False(lifetime.IsExpiringSoon);
    }

    [Fact]
    public async Task ProfessionalWritesRespectScopeAndArchivedReadOnly()
    {
        var resolver = new FixedScopeResolver(EmployeeReadScope.None);
        var (db, employees, profiles) = await CreateAsync(resolver);
        await using var _ = db;

        var own = await employees.SaveAsync(null, Input("PROF-P8-SCOPE-A"), default);
        resolver.Scope = EmployeeReadScope.Global;
        await profiles.CreateEducationAsync(own.Id, Education(), false, default);

        resolver.Scope = EmployeeReadScope.None;
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.GetAsync(own.Id, false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.CreateSkillAsync(own.Id,
            Skill(), false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => profiles.CreateWorkExperienceAsync(own.Id,
            Work(), false, default));

        resolver.Scope = EmployeeReadScope.Global;
        var beforeArchive = await profiles.GetAsync(own.Id, false, default);
        var current = await db.Employees.AsNoTracking().SingleAsync(e => e.Id == own.Id);
        await employees.ArchiveAsync(own.Id, current.RowVersion, Guid.NewGuid(), default);

        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateEducationAsync(own.Id,
            Education(), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateTrainingAsync(own.Id,
            Training(), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.CreateReferenceAsync(own.Id,
            Reference(), false, default));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.DeleteEducationAsync(own.Id,
            beforeArchive.Education.Single().Id,
            new EmployeeProfileDeleteRequest { RowVersion = beforeArchive.Education.Single().RowVersion },
            false, default));

        var archived = await profiles.GetAsync(own.Id, false, default);
        Assert.True(archived.IsArchived);
        Assert.Single(archived.Education);
    }
}

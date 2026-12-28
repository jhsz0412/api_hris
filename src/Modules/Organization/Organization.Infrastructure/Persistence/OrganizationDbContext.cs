using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Application.Interfaces;

namespace Organization.Infrastructure.Persistence;

public sealed partial class OrganizationDbContext(DbContextOptions<OrganizationDbContext> options, IHttpContextAccessor? http = null, ICompanyContext? context = null)
    : AuditedDbContext(options, http)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Person> Persons => Set<Person>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeAssignment> EmployeeAssignments => Set<EmployeeAssignment>();
    public DbSet<EmployeeBiometricIdAssignment> EmployeeBiometricIdAssignments => Set<EmployeeBiometricIdAssignment>();
    public DbSet<EmployeeEmploymentHistory> EmployeeEmploymentHistories => Set<EmployeeEmploymentHistory>();
    public DbSet<EmployeePersonalInformation> EmployeePersonalInformations => Set<EmployeePersonalInformation>();
    public DbSet<EmployeeContactInformation> EmployeeContactInformations => Set<EmployeeContactInformation>();
    public DbSet<EmployeeAddress> EmployeeAddresses => Set<EmployeeAddress>();
    public DbSet<EmployeeEmergencyContact> EmployeeEmergencyContacts => Set<EmployeeEmergencyContact>();
    public DbSet<EmployeeFamilyMember> EmployeeFamilyMembers => Set<EmployeeFamilyMember>();
    public DbSet<EmployeeGovernmentIdentification> EmployeeGovernmentIdentifications => Set<EmployeeGovernmentIdentification>();
    public DbSet<EmployeeEducation> EmployeeEducations => Set<EmployeeEducation>();
    public DbSet<EmployeeWorkExperience> EmployeeWorkExperiences => Set<EmployeeWorkExperience>();
    public DbSet<EmployeeEligibility> EmployeeEligibilities => Set<EmployeeEligibility>();
    public DbSet<EmployeeLicense> EmployeeLicenses => Set<EmployeeLicense>();
    public DbSet<EmployeeTraining> EmployeeTrainings => Set<EmployeeTraining>();
    public DbSet<EmployeeSkill> EmployeeSkills => Set<EmployeeSkill>();
    public DbSet<EmployeeReference> EmployeeReferences => Set<EmployeeReference>();
    public DbSet<EmployeeDocumentType> EmployeeDocumentTypes => Set<EmployeeDocumentType>();
    public DbSet<EmployeeDocument> EmployeeDocuments => Set<EmployeeDocument>();
    public DbSet<EmployeeDocumentVersion> EmployeeDocumentVersions => Set<EmployeeDocumentVersion>();
    public DbSet<EmployeeDocumentVerificationHistory> EmployeeDocumentVerificationHistories =>
        Set<EmployeeDocumentVerificationHistory>();
    public DbSet<EmployeeDocumentRequirementExemption> EmployeeDocumentRequirementExemptions =>
        Set<EmployeeDocumentRequirementExemption>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Position> Positions => Set<Position>();
    public DbSet<DepartmentPosition> DepartmentPositions => Set<DepartmentPosition>();
    public DbSet<EmploymentType> EmploymentTypes => Set<EmploymentType>();
    public DbSet<EmploymentStatus> EmploymentStatuses => Set<EmploymentStatus>();
    public DbSet<EmploymentStatusTransition> EmploymentStatusTransitions => Set<EmploymentStatusTransition>();
    public DbSet<WorkLocation> WorkLocations => Set<WorkLocation>();
    public DbSet<SeparationReason> SeparationReasons => Set<SeparationReason>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("Organization");
        model.ApplyConfigurationsFromAssembly(typeof(OrganizationDbContext).Assembly);
        ConfigureDirectory<WorkLocation>(model);
        ConfigureDirectory<SeparationReason>(model);
        ConfigureCompanies(model);
    }

    private static void ConfigureDirectory<T>(ModelBuilder model) where T : class
    {
        var entity = model.Entity<T>();
        entity.Property<string>("Name").HasMaxLength(100);
        entity.HasIndex("Name").IsUnique();
        entity.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

namespace HrisSys.ArchitectureTests;

public sealed class PersonnelBoundaryTests
{
    [Fact]
    public void PersonnelInnerLayersAndControllersDoNotDependOnPersistence()
    {
        var domain = typeof(PersonnelManagement.Domain.EmploymentContract).Assembly;
        var application = typeof(PersonnelManagement.Application.EmploymentContractService).Assembly;
        var presentation = typeof(PersonnelManagement.Presentation.Controllers.EmploymentContractsController).Assembly;
        foreach (var assembly in new[] { domain, application, presentation })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
                reference.Name!.EndsWith(".Infrastructure") || reference.Name == "HrisSys.Api" ||
                reference.Name.StartsWith("Microsoft.EntityFrameworkCore"));
        }
        Assert.DoesNotContain(domain.GetReferencedAssemblies(), reference =>
            reference.Name!.EndsWith(".Application") || reference.Name.EndsWith(".Presentation") ||
            reference.Name.StartsWith("Microsoft.AspNetCore"));
        Assert.DoesNotContain(application.GetReferencedAssemblies(), reference =>
            reference.Name!.EndsWith(".Presentation") || reference.Name.StartsWith("Microsoft.AspNetCore"));
        Assert.DoesNotContain(
            typeof(PersonnelManagement.Infrastructure.Persistence.PersonnelManagementDbContext).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.EndsWith(".Infrastructure") &&
                reference.Name != "BuildingBlocks.Infrastructure");
    }
}

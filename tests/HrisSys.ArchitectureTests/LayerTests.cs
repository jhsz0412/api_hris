using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Presentation.Controllers;

namespace HrisSys.ArchitectureTests;

public sealed class LayerTests
{
    [Fact]
    public void InnerLayersStayIndependentOfPersistenceAndHttp()
    {
        foreach (var assembly in new[] { typeof(User).Assembly, typeof(AccountService).Assembly,
            typeof(Organization.Domain.Entities.Employee).Assembly, typeof(Organization.Application.Services.EmployeeService).Assembly })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), r =>
                r.Name!.StartsWith("Microsoft.EntityFrameworkCore") || r.Name.StartsWith("Microsoft.AspNetCore") ||
                r.Name is "Identity.Infrastructure" or "Identity.Presentation" or "Organization.Infrastructure" or "Organization.Presentation" or "HrisSys.Api");
        }
        Assert.DoesNotContain(typeof(Organization.Infrastructure.Persistence.OrganizationDbContext).Assembly.GetReferencedAssemblies(),
            r => r.Name!.StartsWith("Identity."));
        Assert.DoesNotContain(typeof(IdentityDbContext).Assembly.GetReferencedAssemblies(),
            r => r.Name!.StartsWith("Organization."));
        Assert.DoesNotContain(typeof(User).Assembly.GetReferencedAssemblies(), r => r.Name == "Identity.Application");
        Assert.DoesNotContain(typeof(UsersController).Assembly.GetReferencedAssemblies(), r => r.Name == "Identity.Infrastructure");
        Assert.DoesNotContain(typeof(UsersController).Assembly.GetReferencedAssemblies(), r => r.Name!.StartsWith("Organization."));
        Assert.DoesNotContain(typeof(AccountService).Assembly.GetReferencedAssemblies(), r => r.Name!.StartsWith("Organization."));
        Assert.DoesNotContain(typeof(User).Assembly.GetReferencedAssemblies(), r => r.Name!.StartsWith("Organization."));
    }
}

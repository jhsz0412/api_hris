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
            typeof(Organization.Domain.Entities.Employee).Assembly, typeof(Organization.Application.Services.EmployeeService).Assembly,
            typeof(Navigation.Domain.Entities.MenuItem).Assembly, typeof(Navigation.Application.Services.NavigationService).Assembly })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), r =>
                r.Name!.StartsWith("Microsoft.EntityFrameworkCore") || r.Name.StartsWith("Microsoft.AspNetCore") ||
                r.Name is "Identity.Infrastructure" or "Identity.Presentation" or "Organization.Infrastructure" or
                    "Organization.Presentation" or "Navigation.Infrastructure" or "Navigation.Presentation" or
                    "Identity.Application" or "Organization.Application" or "HrisSys.Api");
        }
        Assert.DoesNotContain(typeof(Organization.Infrastructure.Persistence.OrganizationDbContext).Assembly.GetReferencedAssemblies(),
            r => r.Name!.StartsWith("Identity.") || r.Name!.StartsWith("Navigation."));
        Assert.DoesNotContain(typeof(IdentityDbContext).Assembly.GetReferencedAssemblies(),
            r => r.Name!.StartsWith("Organization.") || r.Name!.StartsWith("Navigation."));
        Assert.DoesNotContain(typeof(Navigation.Infrastructure.Persistence.NavigationDbContext).Assembly.GetReferencedAssemblies(),
            r => r.Name!.StartsWith("Organization.") || r.Name!.StartsWith("Identity."));
        Assert.DoesNotContain(typeof(User).Assembly.GetReferencedAssemblies(), r => r.Name == "Identity.Application");
        Assert.DoesNotContain(typeof(UsersController).Assembly.GetReferencedAssemblies(), r => r.Name == "Identity.Infrastructure");
        Assert.DoesNotContain(typeof(UsersController).Assembly.GetReferencedAssemblies(), r => r.Name!.StartsWith("Organization.") ||
            r.Name!.StartsWith("Navigation."));
        Assert.DoesNotContain(typeof(AccountService).Assembly.GetReferencedAssemblies(), r => r.Name!.StartsWith("Organization.") ||
            r.Name!.StartsWith("Navigation."));
        Assert.DoesNotContain(typeof(User).Assembly.GetReferencedAssemblies(), r => r.Name!.StartsWith("Organization.") ||
            r.Name!.StartsWith("Navigation."));
        Assert.DoesNotContain(typeof(Navigation.Presentation.Controllers.NavigationController).Assembly.GetReferencedAssemblies(),
            r => r.Name == "Navigation.Infrastructure" || r.Name!.StartsWith("Identity.") || r.Name!.StartsWith("Organization."));
        Assert.DoesNotContain(typeof(Navigation.Application.Services.NavigationService).Assembly.GetReferencedAssemblies(),
            r => r.Name!.StartsWith("Identity.") || r.Name!.StartsWith("Organization.") || r.Name == "Navigation.Presentation");
    }
}

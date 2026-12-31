using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Identity.Application.DTOs;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Scheduling.Infrastructure;
using Timekeeping.Application;
using Timekeeping.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class ExpectedWorkApiTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString() + Guid.NewGuid().ToString("N"));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "-identity"));
            services.RemoveAll<IDbContextOptionsConfiguration<SchedulingDbContext>>();
            services.AddDbContext<SchedulingDbContext>(o => o.UseInMemoryDatabase(database + "-scheduling"));
            services.RemoveAll<IDbContextOptionsConfiguration<TimekeepingDbContext>>();
            services.AddDbContext<TimekeepingDbContext>(o => o.UseInMemoryDatabase(database + "-timekeeping"));
        });
    }

    private HttpClient BrowserClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        client.DefaultRequestHeaders.Add("X-Company-Id", Company.DefaultId.ToString());
        return client;
    }

    private async Task<HttpClient> StartAdminAsync()
    {
        using var scope = Services.CreateScope();
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        var client = BrowserClient();
        var login = await client.PostAsJsonAsync("/api/users/login", new { username = "administrator", password });
        login.EnsureSuccessStatusCode();
        var session = (await login.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    [Fact]
    public async Task ExpectedWorkEndpointReturnsPublishedShiftContractsAndRejectsInvalidRequests()
    {
        using var admin = await StartAdminAsync();
        var employee = OrganizationSeeder.DefaultEmployeeId;

        var shiftResponse = await admin.PostAsJsonAsync("/api/scheduling/shifts", new
        {
            code = "NIGHT", name = "Night operation", startTime = "22:00:00", endTime = "06:00:00",
            endDayOffset = 1, isActive = true, shiftType = 3, schedulingMode = 1,
            breaks = new[] { new { startMinute = 120, endMinute = 150, isPaid = false } },
            gracePeriod = new { enabled = true, minutes = 15, startFromGrace = true, preCaptureMinutes = 10, postCaptureMinutes = 20 },
            nightDifferential = new[]
            {
                new { kind = 1, enabled = true, startDayOffset = 0, startTime = "22:00:00", endDayOffset = 1, endTime = "06:00:00" }
            }
        });
        if (!shiftResponse.IsSuccessStatusCode) Assert.Fail(await shiftResponse.Content.ReadAsStringAsync());
        var shift = (await shiftResponse.Content.ReadFromJsonAsync<JsonShift>())!;

        var patternResponse = await admin.PostAsJsonAsync("/api/scheduling/patterns", new
        {
            code = "NIGHTROT", name = "Night rotation", kind = 2, cycleLength = 2, isActive = true,
            days = new[]
            {
                new { dayNumber = 1, shiftRevisionId = (Guid?)shift.RevisionId, isRest = false },
                new { dayNumber = 2, shiftRevisionId = (Guid?)null, isRest = true }
            }
        });
        if (!patternResponse.IsSuccessStatusCode) Assert.Fail(await patternResponse.Content.ReadAsStringAsync());
        var pattern = (await patternResponse.Content.ReadFromJsonAsync<JsonPattern>())!;

        var date = new DateOnly(2027, 1, 4);
        var assignmentResponse = await admin.PostAsJsonAsync("/api/scheduling/schedules/assignments", new
        {
            employeeIds = new[] { employee }, patternVersionId = pattern.RevisionId,
            cycleAnchorDate = date, effectiveFrom = date, effectiveTo = date.AddDays(1),
            name = "Night coverage", assignmentType = 2
        });
        if (!assignmentResponse.IsSuccessStatusCode) Assert.Fail(await assignmentResponse.Content.ReadAsStringAsync());
        var publishResponse = await admin.PostAsJsonAsync("/api/scheduling/schedules/publish", new
        {
            employeeIds = new[] { employee }, from = date, to = date.AddDays(1)
        });
        if (!publishResponse.IsSuccessStatusCode) Assert.Fail(await publishResponse.Content.ReadAsStringAsync());

        var route = $"/api/timekeeping/expected-work?employeeId={employee}&fromDate={date:yyyy-MM-dd}&toDate={date.AddDays(1):yyyy-MM-dd}";
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(route)).StatusCode);
        var response = await admin.GetAsync(route);
        if (!response.IsSuccessStatusCode) Assert.Fail(await response.Content.ReadAsStringAsync());
        var result = (await response.Content.ReadFromJsonAsync<ExpectedWorkResponse>())!;
        Assert.Equal(Company.DefaultId, result.CompanyId);
        Assert.Equal("Asia/Manila", result.TimeZoneId);
        Assert.Equal(2, result.Days.Length);
        var working = result.Days.Single(day => day.WorkDate == date);
        Assert.Equal(ExpectedWorkStatus.Working, working.Status);
        Assert.Equal("NIGHT", working.ShiftCode);
        Assert.Equal("Night", working.ShiftType);
        Assert.Equal("Fixed", working.SchedulingMode);
        Assert.True(working.IsOvernight);
        Assert.Equal(450, working.ExpectedMinutes);
        Assert.Single(working.Breaks, item => !item.IsPaid && !item.IsSegmentGap);
        Assert.Equal(2, working.WorkingIntervals.Length);
        Assert.NotNull(working.CaptureWindow);
        Assert.True(working.CaptureWindow.GraceEnabled);
        Assert.Equal(15, working.CaptureWindow.GraceMinutes);
        Assert.NotNull(working.CaptureWindow.GraceUntil);
        Assert.Single(working.NightDifferentialWindows, item => item.Kind == "Early");
        var rest = result.Days.Single(day => day.WorkDate == date.AddDays(1));
        Assert.Equal(ExpectedWorkStatus.Rest, rest.Status);
        Assert.Null(rest.ShiftCode);
        Assert.Empty(rest.WorkingIntervals);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(
            $"/api/timekeeping/expected-work?fromDate={date:yyyy-MM-dd}&toDate={date.AddDays(-1):yyyy-MM-dd}")).StatusCode);
    }

    private sealed record JsonShift(Guid Id, Guid RevisionId, int Version);
    private sealed record JsonPattern(Guid Id, Guid RevisionId, int Version);
}

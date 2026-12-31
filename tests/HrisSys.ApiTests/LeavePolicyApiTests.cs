using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure.Persistence;
using Identity.Application.DTOs;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Leave.Application;
using Leave.Domain;
using Leave.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Overtime.Infrastructure;
using Scheduling.Application;
using Scheduling.Domain;
using Scheduling.Infrastructure;

namespace HrisSys.ApiTests;

public sealed class LeavePolicyApiTests : WebApplicationFactory<Program>
{
    private const string Types = "/api/leave/types";
    private const string CalendarRoute = "/api/leave/calendar";
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();
    private static readonly DateTime Now = new(2026, 12, 28, 2, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 28);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString());
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "-identity"));
            services.RemoveAll<IDbContextOptionsConfiguration<LeaveDbContext>>();
            services.AddDbContext<LeaveDbContext>(o => o.UseInMemoryDatabase(database + "-leave"));
            services.RemoveAll<IDbContextOptionsConfiguration<SchedulingDbContext>>();
            services.AddDbContext<SchedulingDbContext>(o => o.UseInMemoryDatabase(database + "-scheduling"));
            services.RemoveAll<IDbContextOptionsConfiguration<ApprovalsDbContext>>();
            services.AddDbContext<ApprovalsDbContext>(o => o.UseInMemoryDatabase(database + "-approvals"));
            services.RemoveAll<IDbContextOptionsConfiguration<OvertimeDbContext>>();
            services.AddDbContext<OvertimeDbContext>(o => o.UseInMemoryDatabase(database + "-overtime"));
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(new FixedClock());
            // Keep session issuance on the same clock as JWT issuance and validation.
            services.Replace(ServiceDescriptor.Scoped(sp => ActivatorUtilities.CreateInstance<AccountService>(sp, TimeProvider.System)));
        });
    }

    [Fact]
    public async Task PolicyTypesAreValidatedAuditedAndCompanyScoped()
    {
        var (admin, otherCompany, otherEmploymentType) = await StartAsync();
        using var client = admin;
        Assert.Empty((await client.GetFromJsonAsync<LeaveTypeResponse[]>(Types))!);
        var options = await client.GetFromJsonAsync<LeavePolicyOptions>(Types + "/options");
        Assert.NotNull(options);
        Assert.Equal(Today, options.LocalToday);
        Assert.Equal("Asia/Manila", options.TimeZoneId);
        Assert.Equal(6, options.EmploymentTypes.Length);

        var input = TypeInput("vac", "Vacation Leave", minimumNoticeDays: 2, maximumDays: 5m,
            eligibility: [new LeaveTypeEligibilityInput(OrganizationSeeder.PermanentTypeId, false)]);
        var created = await ReadAsync<LeaveTypeResponse>(await client.PostAsJsonAsync(Types, input));
        Assert.Equal("vac", created.Code);
        var eligibility = Assert.Single(created.Eligibility);
        Assert.Equal(OrganizationSeeder.PermanentTypeId, eligibility.EmploymentTypeId);
        Assert.False(eligibility.IsEligible);

        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync(Types, TypeInput("VAC", "Duplicate"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Types,
            TypeInput("bad code", "Bad"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Types,
            TypeInput("BADMAX", "Bad max", maximumDays: 1.234m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Types,
            new { code = "NO-DEFAULT", name = "No eligibility default" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Types,
            TypeInput("BADTYPE", "Bad type", eligibility:
                [new LeaveTypeEligibilityInput(otherEmploymentType, true)]))).StatusCode);

        var listed = Assert.Single((await client.GetFromJsonAsync<LeaveTypeResponse[]>(Types))!);
        Assert.Equal(created.Id, listed.Id);

        var staleUpdate = await client.PutAsJsonAsync(Types + "/" + created.Id,
            input with { Name = "Stale", RowVersion = [1] });
        Assert.Equal(HttpStatusCode.Conflict, staleUpdate.StatusCode);
        var updated = await ReadAsync<LeaveTypeResponse>(await client.PutAsJsonAsync(Types + "/" + created.Id,
            input with { Name = "Annual Leave", RequiresAttachment = true, RowVersion = listed.RowVersion,
                Eligibility = [new LeaveTypeEligibilityInput(OrganizationSeeder.ContractualTypeId, true)] }));
        Assert.Equal("Annual Leave", updated.Name);
        Assert.True(updated.RequiresAttachment);
        Assert.Equal(OrganizationSeeder.ContractualTypeId, Assert.Single(updated.Eligibility).EmploymentTypeId);

        var staleStatus = await client.PutAsJsonAsync(Types + "/" + created.Id + "/status",
            new LeaveTypeStatusInput(false, [1]));
        Assert.Equal(HttpStatusCode.Conflict, staleStatus.StatusCode);
        var disabled = await ReadAsync<LeaveTypeResponse>(await client.PutAsJsonAsync(
            Types + "/" + created.Id + "/status", new LeaveTypeStatusInput(false, updated.RowVersion)));
        Assert.False(disabled.IsActive);

        Select(client, otherCompany);
        Assert.Empty((await client.GetFromJsonAsync<LeaveTypeResponse[]>(Types))!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Types + "/" + created.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(Types + "/" + created.Id,
            input with { DefaultEligible = false, Eligibility = null })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(Types + "/" + created.Id + "/status",
            new LeaveTypeStatusInput(true, disabled.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync(Types + "/" + created.Id + "/preview",
                new LeavePreviewInput(Today.AddDays(7), Today.AddDays(8), null, null))).StatusCode);

        var companyBType = await ReadAsync<LeaveTypeResponse>(await client.PostAsJsonAsync(Types,
            TypeInput("vac", "Company B Vacation",
                eligibility: [new LeaveTypeEligibilityInput(otherEmploymentType, true)])));
        Assert.Equal("Company B Vacation", companyBType.Name);
        var companyBList = Assert.Single((await client.GetFromJsonAsync<LeaveTypeResponse[]>(Types))!);
        Assert.Equal(companyBType.Id, companyBList.Id);

        Select(client, Company.DefaultId);
        var companyAList = Assert.Single((await client.GetFromJsonAsync<LeaveTypeResponse[]>(Types))!);
        Assert.Equal(created.Id, companyAList.Id);

        await using var inspect = Services.CreateAsyncScope();
        var leaveDb = inspect.ServiceProvider.GetRequiredService<LeaveDbContext>();
        Assert.Equal(2, await leaveDb.LeaveTypes.CountAsync());
        Assert.True(await leaveDb.AuditLogs.AnyAsync());
    }

    [Fact]
    public async Task CalendarAndPreviewEnforceWorkingDaysHolidaysHalfDaysAndEligibility()
    {
        var (admin, otherCompany, otherEmploymentType) = await StartAsync();
        using var client = admin;
        var type = await ReadAsync<LeaveTypeResponse>(await client.PostAsJsonAsync(Types,
            TypeInput("ANNUAL", "Annual Leave", minimumNoticeDays: 2, maximumDays: 5m,
                eligibility: [new LeaveTypeEligibilityInput(OrganizationSeeder.PermanentTypeId, false)])));

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Types + "/" + type.Id + "/preview",
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 4), null, null))).StatusCode);

        var emptyCalendar = await client.GetFromJsonAsync<LeaveCalendarResponse>(CalendarRoute);
        Assert.NotNull(emptyCalendar);
        Assert.Null(emptyCalendar.Workweek);
        Assert.Equal(Today, emptyCalendar.LocalToday);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(CalendarRoute + "/workweek",
            new LeaveWorkweekInput(false, false, false, false, false, false, false, null))).StatusCode);
        var workweek = await ReadAsync<LeaveWorkweekResponse>(await client.PutAsJsonAsync(
            CalendarRoute + "/workweek",
            new LeaveWorkweekInput(true, true, true, true, true, false, false, null)));
        Assert.True(workweek.Friday);
        Assert.False(workweek.Sunday);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(CalendarRoute + "/workweek",
            new LeaveWorkweekInput(true, true, true, true, true, false, false, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(CalendarRoute + "/workweek",
            new LeaveWorkweekInput(true, true, true, true, true, false, false, [1]))).StatusCode);
        var updatedWeek = await ReadAsync<LeaveWorkweekResponse>(await client.PutAsJsonAsync(
            CalendarRoute + "/workweek",
            new LeaveWorkweekInput(true, true, true, true, true, true, false, workweek.RowVersion)));
        Assert.True(updatedWeek.Saturday);

        var holiday = await ReadAsync<LeaveHolidayResponse>(await client.PostAsJsonAsync(
            CalendarRoute + "/holidays", new LeaveHolidayInput(new DateOnly(2027, 1, 6), " Holiday ", null)));
        Assert.Equal("Holiday", holiday.Name);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(CalendarRoute + "/holidays",
            new LeaveHolidayInput(new DateOnly(2027, 1, 6), "Duplicate", null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(CalendarRoute + "/holidays",
            new LeaveHolidayInput(new DateOnly(2027, 1, 7), " ", null))).StatusCode);

        var previewRoute = Types + "/" + type.Id + "/preview";
        var fullWeek = await ReadAsync<LeavePreviewResult>(await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 10), null, null)));
        Assert.Equal(5m, fullWeek.TotalDays);
        Assert.Equal(new[] { new DateOnly(2027, 1, 6) }, fullWeek.HolidaysInRange);
        Assert.Equal(5, fullWeek.WorkingDaysInRange);
        Assert.Equal(Today.AddDays(2), fullWeek.EarliestStartDate);
        Assert.Null(fullWeek.IsEligibleForEmploymentType);

        var split = await ReadAsync<LeavePreviewResult>(await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 5),
                [new(new DateOnly(2027, 1, 4), LeaveDayPortion.Full),
                    new(new DateOnly(2027, 1, 5), LeaveDayPortion.Half)], null)));
        Assert.Equal(1.5m, split.TotalDays);
        Assert.Equal(new[] { 1m, 0.5m }, split.Days.Select(day => day.Days));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 10),
                [new(new DateOnly(2027, 1, 10), LeaveDayPortion.Half)], null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(Today.AddDays(1), Today.AddDays(2), null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 11), null, null))).StatusCode);

        var blocked = await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 4), null,
                OrganizationSeeder.PermanentTypeId));
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        var allowed = await ReadAsync<LeavePreviewResult>(await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 4), null,
                OrganizationSeeder.ContractualTypeId)));
        Assert.True(allowed.IsEligibleForEmploymentType);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(previewRoute,
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 4), null,
                otherEmploymentType))).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(
            CalendarRoute + "/holidays/" + holiday.Id,
            new LeaveHolidayInput(new DateOnly(2027, 1, 7), "Renamed", [1]))).StatusCode);
        var renamed = await ReadAsync<LeaveHolidayResponse>(await client.PutAsJsonAsync(
            CalendarRoute + "/holidays/" + holiday.Id,
            new LeaveHolidayInput(new DateOnly(2027, 1, 7), "Renamed", holiday.RowVersion)));
        Assert.Equal(new DateOnly(2027, 1, 7), renamed.Date);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync(
            CalendarRoute + "/holidays/" + holiday.Id + "?rowVersion=AQ%3D%3D")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync(
            CalendarRoute + "/holidays/" + holiday.Id)).StatusCode);
        byte[] version = [1, 2, 3, 4, 5, 6, 7, 8];
        await using (var stamp = Services.CreateAsyncScope())
        {
            var stampDb = stamp.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            var storedHoliday = await stampDb.Holidays.SingleAsync(x => x.Id == holiday.Id);
            stampDb.Entry(storedHoliday).Property(x => x.RowVersion).CurrentValue = version;
            await stampDb.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(
            CalendarRoute + "/holidays/" + holiday.Id + "?rowVersion=" +
            Uri.EscapeDataString(Convert.ToBase64String(version)))).StatusCode);
        var calendar = await client.GetFromJsonAsync<LeaveCalendarResponse>(CalendarRoute);
        Assert.Empty(calendar!.Holidays);
        Assert.True(calendar.Workweek!.Saturday);

        Select(client, otherCompany);
        var otherCalendar = await client.GetFromJsonAsync<LeaveCalendarResponse>(CalendarRoute);
        Assert.Null(otherCalendar!.Workweek);
        Assert.Empty(otherCalendar.Holidays);

        await using var inspect = Services.CreateAsyncScope();
        var leaveDb = inspect.ServiceProvider.GetRequiredService<LeaveDbContext>();
        Assert.Empty(await leaveDb.CompanyWorkweeks.ToArrayAsync());
        Assert.Equal(0, await leaveDb.LeaveHolidays.CountAsync());
    }

    [Fact]
    public async Task LeaveEndpointsRequireScopedPermissionsAndSingleCompany()
    {
        var (admin, otherCompany, _) = await StartAsync();
        using var adminClient = admin;
        var type = await ReadAsync<LeaveTypeResponse>(await adminClient.PostAsJsonAsync(Types,
            TypeInput("VAC", "Vacation")));
        await ReadAsync<LeaveWorkweekResponse>(await adminClient.PutAsJsonAsync(CalendarRoute + "/workweek",
            new LeaveWorkweekInput(true, true, true, true, true, false, false, null)));

        using var anonymous = CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Types)).StatusCode);

        adminClient.DefaultRequestHeaders.Remove("X-Company-Id");
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync(Types)).StatusCode);
        adminClient.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{otherCompany}");
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.GetAsync(Types)).StatusCode);
        adminClient.DefaultRequestHeaders.Remove("X-Company-Ids");
        Select(adminClient, Company.DefaultId);

        await ReplaceAdministratorPermissionsAsync(LeavePermissions.PoliciesRead, LeavePermissions.CalendarRead);
        using var reader = await LoginAsync();
        Select(reader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Types)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.PostAsJsonAsync(Types + "/" + type.Id + "/preview",
            new LeavePreviewInput(new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 4), null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(CalendarRoute)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(Types, TypeInput("NEW", "New"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync(Types + "/" + type.Id,
            TypeInput("VAC", "Changed", rowVersion: type.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync(Types + "/" + type.Id + "/status",
            new LeaveTypeStatusInput(false, type.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync(CalendarRoute + "/workweek",
            new LeaveWorkweekInput(true, true, true, true, true, false, false, [1]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(CalendarRoute + "/holidays",
            new LeaveHolidayInput(new DateOnly(2027, 1, 6), "Holiday", null))).StatusCode);

        await ReplaceAdministratorPermissionsAsync(LeavePermissions.PoliciesRead);
        using var policyReader = await LoginAsync();
        Select(policyReader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await policyReader.GetAsync(Types)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await policyReader.GetAsync(CalendarRoute)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await policyReader.PostAsJsonAsync(CalendarRoute + "/holidays",
            new LeaveHolidayInput(new DateOnly(2027, 1, 6), "Holiday", null))).StatusCode);

        await ReplaceAdministratorPermissionsAsync(LeavePermissions.CalendarRead);
        using var calendarReader = await LoginAsync();
        Select(calendarReader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await calendarReader.GetAsync(CalendarRoute)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await calendarReader.GetAsync(Types)).StatusCode);
    }

    [Fact]
    public async Task ConcurrentCompanyEmploymentsHaveSeparateApplicationsApprovalsAndBalances()
    {
        const string route = "/api/leave/applications";
        const string balances = "/api/leave/balances";
        const string workflows = "/api/approvals/workflows";
        var (admin, companyB, employmentTypeB) = await StartAsync(linkEmployee: true);
        admin.Dispose();
        var employeeA = OrganizationSeeder.DefaultEmployeeId;
        var employeeB = await LinkSecondEmploymentAsync(companyB, employmentTypeB);
        using var clientA = await LoginAsync();
        Select(clientA, Company.DefaultId);
        using var clientB = await LoginAsync();
        Select(clientB, companyB);
        var date = new DateOnly(2027, 1, 4);
        var setupA = await PrepareAsync(clientA, employeeA, ApprovalMode.Sequential, 1, 1m);
        var setupB = await PrepareAsync(clientB, employeeB, ApprovalMode.Parallel, 2, 2m);
        var submitted = await Task.WhenAll(SubmitAsync(clientA, setupA), SubmitAsync(clientB, setupB));
        Assert.All(submitted, app => Assert.Equal("Pending", app.Application.Status));
        Assert.Equal(employeeA, submitted[0].Application.EmployeeId);
        Assert.Equal(employeeB, submitted[1].Application.EmployeeId);
        Assert.Equal(22, submitted[0].Days.Single().CoveredIntervals!.First().Start.Hour);
        Assert.Equal(9, submitted[1].Days.Single().CoveredIntervals!.First().Start.Hour);
        var calendarRoute = "/api/scheduling/schedules/mine?from=2027-01-04&to=2027-01-04";
        Assert.Equal(employeeA, Assert.Single((await clientA.GetFromJsonAsync<ScheduleDayView[]>(calendarRoute))!).EmployeeId);
        Assert.Equal(employeeB, Assert.Single((await clientB.GetFromJsonAsync<ScheduleDayView[]>(calendarRoute))!).EmployeeId);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"{route}/{setupA.Application.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"{route}/{setupA.Application.Id}/approval")).StatusCode);
        Assert.Equal(setupB.Application.Id, Assert.Single((await clientB.GetFromJsonAsync<LeaveApplicationSummary[]>(route))!).Id);
        var availableA = Assert.Single((await clientA.GetFromJsonAsync<LeaveBalanceResponse[]>(balances + "/me"))!);
        var availableB = Assert.Single((await clientB.GetFromJsonAsync<LeaveBalanceResponse[]>(balances + "/me"))!);
        Assert.Equal(0m, availableA.AvailableDays);
        Assert.Equal(1m, availableB.AvailableDays);
        var progressA = (await clientA.GetFromJsonAsync<LeaveApprovalProgress>($"{route}/{setupA.Application.Id}/approval"))!;
        var progressB = (await clientB.GetFromJsonAsync<LeaveApprovalProgress>($"{route}/{setupB.Application.Id}/approval"))!;
        Assert.Single(progressA.Levels);
        Assert.Equal(2, progressB.Levels.Length);
        Assert.All(progressB.Levels, level => Assert.Equal("Active", level.Status));
        Assert.NotEqual(progressA.RequestId, progressB.RequestId);

        var inbox = (await clientB.GetFromJsonAsync<ApprovalInboxPage>("/api/approvals/inbox"))!;
        Assert.Equal(2, inbox.Items.Length);
        Assert.All(inbox.Items, task => Assert.Equal(companyB, task.CompanyId));
        foreach (var task in inbox.Items)
        {
            var decision = $"/api/approvals/inbox/{companyB}/{task.RequestId}/tasks/{task.Id}/decision";
            await ReadAsync<ApprovalDecisionResult>(await clientB.PostAsJsonAsync(decision, new { decision = ApprovalDecision.Approve }));
        }

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        var approved = await db.Requests.SingleAsync(x => x.Id == progressB.RequestId);
        var outbox = await db.OutboxMessages.SingleAsync(x => x.RequestId == approved.Id);
        await scope.ServiceProvider.GetServices<IApprovalOutcomeHandler>().Single(handler => handler.ApplicationTypeCode == "LEAVE")
            .ApplyAsync(new(outbox.Id, approved.CompanyId, "LEAVE", approved.SourceRecordId, approved.ApplicantEmployeeId,
                approved.Id, approved.SubmissionKey, ApprovalOutcome.Approved, outbox.OccurredAtUtc), default);
        Assert.Equal("Approved", (await clientB.GetFromJsonAsync<LeaveApplicationDetails>($"{route}/{setupB.Application.Id}"))!.Application.Status);
        Assert.Equal("Pending", (await clientA.GetFromJsonAsync<LeaveApplicationDetails>($"{route}/{setupA.Application.Id}"))!.Application.Status);
        Assert.Equal(1m, Assert.Single((await clientB.GetFromJsonAsync<LeaveBalanceResponse[]>(balances + "/me"))!).ConsumedDays);
        const string calendar = "/api/leave/administration/calendar?from=2027-01-04&to=2027-01-04";
        var department = Assert.Single((await clientB.GetFromJsonAsync<LeaveAdminOptions>("/api/leave/administration/options"))!.Departments!);
        var calendarRows = await clientB.GetFromJsonAsync<LeaveCalendarRow[]>(calendar + "&departmentId=" + department.Id);
        Assert.Equal(employeeB, Assert.Single(calendarRows!).EmployeeId);
        Assert.Empty((await clientA.GetFromJsonAsync<LeaveCalendarRow[]>(calendar))!);
        Assert.Equal(HttpStatusCode.NotFound, (await clientA.GetAsync(calendar + "&departmentId=" + department.Id)).StatusCode);
        var overview = await clientB.GetFromJsonAsync<LeaveOverview>("/api/leave/administration/overview");
        Assert.Equal(new LeaveApplicationCounts(0, 1, 1), overview!.Applications);
        var mine = $"{balances}/me/history?leaveTypeId={setupB.Application.LeaveTypeId}&leavePeriodId={setupB.PeriodId}";
        Assert.Contains((await clientB.GetFromJsonAsync<LeaveLedgerEntryResponse[]>(mine))!, entry => entry.EntryType == "Consumption");
        Assert.Empty((await clientA.GetFromJsonAsync<LeaveLedgerEntryResponse[]>(mine))!);

        async Task<LeaveApplicationDetails> PrepareAsync(HttpClient client, Guid employee, ApprovalMode mode, int levels, decimal grant)
        {
            var type = await ReadAsync<LeaveTypeResponse>(await client.PostAsJsonAsync(Types, TypeInput("VAC", "Vacation")));
            await ReadAsync<LeaveWorkweekResponse>(await client.PutAsJsonAsync(CalendarRoute + "/workweek",
                new LeaveWorkweekInput(true, true, true, true, true, false, false, null)));
            var period = await ReadAsync<LeavePeriodResponse>(await client.PostAsJsonAsync(balances + "/periods",
                new LeavePeriodInput(type.Id, "January", date, date.AddDays(10), null)));
            await ReadAsync<LeaveBalanceMutationResponse>(await client.PostAsJsonAsync(balances + "/grants",
                new LeaveGrantInput(employee, type.Id, period.Id, grant, "Opening", "opening")));
            var overnight = employee == employeeA;
            var shift = await ReadAsync<ShiftDetails>(await client.PostAsJsonAsync("/api/scheduling/shifts",
                new ShiftInput("STD", "Standard shift", overnight ? new TimeOnly(22, 0) : new TimeOnly(9, 0),
                    overnight ? new TimeOnly(6, 0) : new TimeOnly(17, 0), overnight ? 1 : 0, true, [new(120, 150, false)], null)));
            var pattern = await ReadAsync<PatternDetails>(await client.PostAsJsonAsync("/api/scheduling/patterns",
                new PatternInput("STD", "Standard pattern", SchedulePatternKind.Rotating, 1, true, [new(1, shift.RevisionId, false)], null)));
            await ReadAsync<AssignmentDetails[]>(await client.PostAsJsonAsync("/api/scheduling/schedules/assignments",
                new ScheduleAssignmentInput([employee], pattern.RevisionId, date, date, date, null)));
            await ReadAsync<SchedulePublication>(await client.PostAsJsonAsync("/api/scheduling/schedules/publish",
                new SchedulePublishInput([employee], date, date)));
            var workflow = await ReadAsync<ApprovalWorkflowDetails>(await client.PostAsJsonAsync(workflows,
                new ApprovalWorkflowInput("LEAVE", "VAC", "Vacation review", mode, levels, ApprovalCoverageMode.AllEmployees, Today, Today,
                    Enumerable.Range(1, levels).Select(n => new ApprovalLevelInput(n, $"Level {n}", ApprovalCompletionRule.AllRequired, [employee], true)).ToArray(), [], null)));
            await ReadAsync<ApprovalWorkflowDetails>(await client.PutAsJsonAsync($"{workflows}/{workflow.Workflow.Id}/status",
                new ApprovalWorkflowStatusInput(true, workflow.RowVersion)));
            return await ReadAsync<LeaveApplicationDetails>(await client.PostAsJsonAsync(route,
                new LeaveDraftInput(type.Id, null, date, date, null, "Vacation", null)));
        }

        async Task<LeaveApplicationDetails> SubmitAsync(HttpClient client, LeaveApplicationDetails draft) =>
            await ReadAsync<LeaveApplicationDetails>(await client.PostAsJsonAsync($"{route}/{draft.Application.Id}/submit", new LeaveRowVersionInput(draft.RowVersion)));
    }

    private async Task<Guid> LinkSecondEmploymentAsync(Guid companyId, Guid employmentTypeId)
    {
        await using var scope = Services.CreateAsyncScope();
        var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        using var setup = org.BeginSetupScope();
        var first = await org.Employees.SingleAsync(employee => employee.Id == OrganizationSeeder.DefaultEmployeeId);
        var department = new Department { CompanyId = companyId, Code = "OPS", Name = "Operations" };
        var position = new Position { CompanyId = companyId, Code = "EMP", Title = "Employee" };
        var status = new EmploymentStatus { CompanyId = companyId, Code = "ACTIVE", Name = "Active", AllowsAccess = true };
        department.Validate();
        position.Validate();
        status.Validate();
        var second = new Employee
        {
            CompanyId = companyId, PersonId = first.PersonId, EmployeeNumber = "B-002", FirstName = first.FirstName, LastName = first.LastName,
            DepartmentId = department.Id, PositionId = position.Id, EmploymentTypeId = employmentTypeId, EmploymentStatusId = status.Id,
            OriginalHireDate = first.OriginalHireDate, CurrentEmploymentStartDate = first.CurrentEmploymentStartDate
        };
        second.Validate();
        org.AddRange(department, position, status, second);
        await org.SaveChangesAsync();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = new Role { CompanyId = companyId, Name = "Own leave and approvals" };
        var codes = new[] { LeavePermissions.BalancesRead, LeavePermissions.ApplicationsManage, LeavePermissions.ApplicationsRead,
            ApprovalPermissions.Decide, ApprovalPermissions.InboxRead, SchedulingPermissions.MyScheduleRead };
        role.ReplacePermissions(await identity.Permissions.Where(permission => codes.Contains(permission.Code)).ToArrayAsync());
        var assignment = new UserRole { CompanyId = companyId, UserId = AdministrationService.AdministratorId, Role = role, RoleId = role.Id };
        assignment.Scopes.Add(new UserRoleScope { UserRoleId = assignment.Id, ScopeType = ScopeType.Own });
        identity.AddRange(role, assignment, new CompanyMembership
        {
            CompanyId = companyId, PrincipalId = AdministrationService.AdministratorId, EmployeeId = second.Id
        });
        await identity.SaveChangesAsync();
        return second.Id;
    }

    [Fact]
    public async Task DraftsValidateCalendarPortionsAndHideAttachmentsAcrossCompanies()
    {
        const string applications = "/api/leave/applications";
        var (admin, otherCompany, _) = await StartAsync(linkEmployee: true);
        using var client = admin;
        var first = new DateOnly(2027, 1, 4);
        var type = await ReadAsync<LeaveTypeResponse>(await client.PostAsJsonAsync(Types,
            TypeInput("PERS", "Personal", requiresBalance: false, requiresAttachment: true)));
        await ReadAsync<LeaveWorkweekResponse>(await client.PutAsJsonAsync(CalendarRoute + "/workweek",
            new LeaveWorkweekInput(true, true, true, true, true, false, false, null)));
        var period = await ReadAsync<LeavePeriodResponse>(await client.PostAsJsonAsync("/api/leave/balances/periods",
            new LeavePeriodInput(type.Id, "January", first, first.AddDays(20), null)));
        var form = new LeaveDraftInput(type.Id, null, first, first, [new(first, LeaveDayPortion.Morning)], "Personal reason", null);
        var result = await ReadAsync<LeaveApplicationPreview>(await client.PostAsJsonAsync(applications + "/preview", form));
        Assert.Equal(0.5m, result.TotalDays);
        Assert.Equal(period.Id, result.PeriodId);
        Assert.True(result.RequiresAttachment);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(applications + "/preview",
            form with { EndDate = first.AddDays(21) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(applications + "/preview",
            form with { Days = [new(first, LeaveDayPortion.Half)] })).StatusCode);
        var draft = await ReadAsync<LeaveApplicationDetails>(await client.PostAsJsonAsync(applications, form));
        var id = draft.Application.Id;
        Assert.Equal(OrganizationSeeder.DefaultEmployeeId, draft.Application.EmployeeId);
        Assert.Equal(LeaveDayPortion.Morning, Assert.Single(draft.Days).Portion);
        Assert.Equal("Personal reason", draft.Reason);
        var version = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LeaveDbContext>();
            var app = await db.Applications.SingleAsync();
            db.Entry(app).Property(item => item.RowVersion).CurrentValue = version;
            await db.SaveChangesAsync();
        }
        using var invalid = Upload("evidence.pdf", [1, 2, 3]);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"{applications}/{id}/attachments", invalid)).StatusCode);
        var bytes = "%PDF-1.7\nTest attachment"u8.ToArray();
        using var valid = Upload("evidence.pdf", bytes);
        var attached = await ReadAsync<LeaveApplicationDetails>(await client.PostAsync($"{applications}/{id}/attachments", valid));
        var file = Assert.Single(attached.Attachments);
        var downloadPath = $"{applications}/{id}/attachments/{file.Id}";
        var download = await client.GetAsync(downloadPath);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.True(download.Headers.CacheControl?.NoStore);
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());

        Select(client, otherCompany);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{applications}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(downloadPath)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<LeaveApplicationSummary[]>(applications))!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/leave/administration/{id}")).StatusCode);
        Select(client, Company.DefaultId);

        var adminPath = $"/api/leave/administration/{id}";
        Assert.Equal("Personal reason", (await client.GetFromJsonAsync<LeaveAdminDetails>(adminPath))!.PrivateDetails!.Reason);
        Assert.Equal(bytes, await client.GetByteArrayAsync($"{adminPath}/attachments/{file.Id}"));

        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LeaveDbContext>();
            var app = await db.Applications.SingleAsync();
            db.Entry(app).Property(item => item.Status).CurrentValue = LeaveApplicationStatus.Pending;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(applications + "/preview", form)).StatusCode);
        var opposite = await ReadAsync<LeaveApplicationPreview>(await client.PostAsJsonAsync(applications + "/preview",
            form with { Days = [new(first, LeaveDayPortion.Afternoon)] }));
        Assert.Equal(0.5m, opposite.TotalDays);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"{applications}/{id}", form with { RowVersion = version })).StatusCode);

        await ReplaceAdministratorPermissionsAsync(LeavePermissions.ApplicationsRead, LeavePermissions.ApplicationsManage,
            LeavePermissions.AdministrationRead);
        using var own = await LoginAsync();
        Select(own, Company.DefaultId);
        Assert.Equal(HttpStatusCode.Forbidden, (await own.PostAsJsonAsync(applications,
            form with { EmployeeId = Guid.NewGuid() })).StatusCode);
        var restricted = (await own.GetFromJsonAsync<LeaveAdminDetails>(adminPath))!;
        Assert.Null(restricted.PrivateDetails);
        Assert.NotEmpty(restricted.History);
        Assert.All(restricted.History, item => Assert.Null(item.Reason));
        Assert.Equal(HttpStatusCode.Forbidden, (await own.GetAsync($"{adminPath}/attachments/{file.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await own.PostAsJsonAsync($"{adminPath}/cancel-approved",
            new ApprovedLeaveCancellationInput(version, "Correction"))).StatusCode);

        MultipartFormDataContent Upload(string name, byte[] content)
        {
            var data = new MultipartFormDataContent();
            data.Add(new ByteArrayContent(content), "file", name);
            data.Add(new StringContent(Convert.ToBase64String(version)), "rowVersion");
            return data;
        }
    }

    [Fact]
    public async Task BalancesEnforcePeriodBoundariesIdempotencyAndConcurrentDebits()
    {
        const string balances = "/api/leave/balances";
        var (admin, otherCompany, _) = await StartAsync(linkEmployee: true);
        using var client = admin;
        var type = await ReadAsync<LeaveTypeResponse>(await client.PostAsJsonAsync(Types, TypeInput("VAC", "Vacation")));
        var input = new LeavePeriodInput(type.Id, "2027", new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), null);
        var period = await ReadAsync<LeavePeriodResponse>(await client.PostAsJsonAsync(balances + "/periods", input));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(balances + "/periods",
            input with { StartDate = input.EndDate })).StatusCode);

        var employee = OrganizationSeeder.DefaultEmployeeId;
        var grant = new LeaveGrantInput(employee, type.Id, period.Id, 3.5m, "Opening grant", "grant-2027");
        var initial = await ReadAsync<LeaveBalanceMutationResponse>(await client.PostAsJsonAsync(balances + "/grants", grant));
        var replay = await ReadAsync<LeaveBalanceMutationResponse>(await client.PostAsJsonAsync(balances + "/grants", grant));
        Assert.True(replay.Replayed);
        Assert.Equal(initial.Entry.Id, replay.Entry.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(balances + "/grants", grant with { Days = 4m })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(balances + "/grants", grant with { IdempotencyKey = "another-grant" })).StatusCode);

        var debit = new LeaveAdjustmentInput(employee, type.Id, period.Id, -2m, "Correction", "debit-1");
        var results = await Task.WhenAll(client.PostAsJsonAsync(balances + "/adjustments", debit),
            client.PostAsJsonAsync(balances + "/adjustments", debit with { IdempotencyKey = "debit-2" }));
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        var own = Assert.Single((await client.GetFromJsonAsync<LeaveBalanceResponse[]>(balances + "/me"))!);
        Assert.Equal(1.5m, own.AvailableDays);
        Assert.Equal(2, (await client.GetFromJsonAsync<LeaveLedgerEntryResponse[]>(balances + "/history"))!.Length);

        Select(client, otherCompany);
        Assert.Empty((await client.GetFromJsonAsync<LeaveBalanceResponse[]>(balances))!);
        Assert.Empty((await client.GetFromJsonAsync<LeaveLedgerEntryResponse[]>(balances + "/history"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(balances + "/grants", grant)).StatusCode);

        await ReplaceAdministratorPermissionsAsync(LeavePermissions.BalancesRead);
        using var reader = await LoginAsync();
        Select(reader, Company.DefaultId);
        Assert.Single((await reader.GetFromJsonAsync<LeaveBalanceResponse[]>(balances + "/me"))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(balances + "/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/leave/administration/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(balances + "/adjustments", debit)).StatusCode);
    }

    private static LeaveTypeInput TypeInput(string code, string name, bool isPaid = true,
        bool requiresBalance = true, bool requiresAttachment = false, int minimumNoticeDays = 0,
        decimal? maximumDays = null, bool defaultEligible = true, bool isActive = true,
        LeaveTypeEligibilityInput[]? eligibility = null, byte[]? rowVersion = null) =>
        new(code, name, null, isPaid, requiresBalance, requiresAttachment, minimumNoticeDays, maximumDays,
            defaultEligible, isActive, eligibility, rowVersion);

    private async Task<(HttpClient Admin, Guid OtherCompany, Guid OtherEmploymentType)> StartAsync(bool linkEmployee = false)
    {
        await using var scope = Services.CreateAsyncScope();
        var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        await OrganizationTestSeeder.SeedAsync(organization);
        var other = new Company { Code = "B", LegalName = "Company B", DisplayName = "Company B" };
        var otherType = new EmploymentType
        {
            CompanyId = other.Id, Code = "PERM", Name = "Permanent B", Description = "Company B permanent employment."
        };
        other.Validate();
        otherType.Validate();
        using (organization.BeginSetupScope())
        {
            organization.Companies.Add(other);
            organization.EmploymentTypes.Add(otherType);
            await organization.SaveChangesAsync();
        }

        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var seeder = new IdentitySeeder(identity, new PasswordService());
        await seeder.SeedAsync(password);
        await seeder.SeedGrantsAsync();
        if (linkEmployee) await seeder.LinkAdministratorEmployeeAsync(OrganizationSeeder.DefaultEmployeeId);
        Assert.Equal(13, await identity.Permissions.CountAsync(x => x.Code.StartsWith("leave.")));
        await scope.ServiceProvider.GetRequiredService<LeaveDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>().Database.EnsureCreatedAsync();
        var client = await LoginAsync();
        Select(client, Company.DefaultId);
        return (client, other.Id, otherType.Id);
    }

    private async Task ReplaceAdministratorPermissionsAsync(params string[] codes)
    {
        await using var scope = Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await identity.Roles.Include(x => x.Permissions)
            .SingleAsync(x => x.Id == AdministrationService.AdministratorRoleId);
        var permissions = await identity.Permissions.Where(x => codes.Contains(x.Code)).ToArrayAsync();
        role.ReplacePermissions(permissions);
        await identity.SaveChangesAsync();
        await using var verify = Services.CreateAsyncScope();
        var check = await verify.ServiceProvider.GetRequiredService<IdentityDbContext>().Roles
            .Include(x => x.Permissions).SingleAsync(x => x.Id == AdministrationService.AdministratorRoleId);
        Assert.Equal(codes.Order().ToArray(), check.Permissions.Select(x => x.Code).Order().ToArray());
    }

    private async Task<HttpClient> LoginAsync()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        var session = await ReadAsync<LoginResponse>(await client.PostAsJsonAsync("/api/users/login",
            new { username = "administrator", password }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private static void Select(HttpClient client, Guid company)
    {
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        client.DefaultRequestHeaders.Add("X-Company-Id", company.ToString());
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(Now);
    }
}

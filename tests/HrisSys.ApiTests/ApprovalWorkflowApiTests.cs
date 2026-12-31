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
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Offboarding.Application;
using Offboarding.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class ApprovalWorkflowApiTests : WebApplicationFactory<Program>
{
    private const string Route = "/api/approvals/workflows";
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();
    private static readonly Guid ApplicantId = OrganizationSeeder.DefaultEmployeeId;
    private static readonly DateTime Now = new(2026, 12, 26, 16, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 27);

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
            services.RemoveAll<IDbContextOptionsConfiguration<ApprovalsDbContext>>();
            services.AddDbContext<ApprovalsDbContext>(o => o.UseInMemoryDatabase(database + "-approvals"));
            services.RemoveAll<IDbContextOptionsConfiguration<OffboardingDbContext>>();
            services.AddDbContext<OffboardingDbContext>(o => o.UseInMemoryDatabase(database + "-offboarding"));
            services.AddScoped(sp => new ApprovalWorkflowService(sp.GetRequiredService<IApprovalAccess>(),
                sp.GetRequiredService<IApprovalWorkflowRepository>(), sp.GetRequiredService<IApprovalOrganizationDirectory>(),
                new FixedClock(), sp.GetServices<IApprovalConsumerRegistration>()));
        });
    }

    [Fact]
    public async Task SeparationUsesApprovalCyclesAndSeparateAuthorization()
    {
        const string requests = "/api/offboarding/requests";
        var (admin, other) = await StartAsync();
        using var client = admin;
        var options = (await client.GetFromJsonAsync<SeparationOptions>(requests + "/options"))!;
        var reason = options.Reasons.Single(x => x.Name == "Retirement");
        var input = new SeparationInput(ApplicantId, reason.Id, "Retirement notice", null,
            options.Today.AddDays(7), options.Today.AddDays(8), null, null);
        var draft = await ReadAsync<SeparationView>(await client.PostAsJsonAsync(requests, input));
        var first = await ActAsync(draft, "submit", null);
        Assert.Equal("Returned", first.Status);
        Assert.False(first.DulyAuthorized);

        await ActivateAsync(client, await CreateAsync(client, Input("SEPARATE", ApprovalCoverageMode.AllEmployees, [], Today)
            with { ApplicationTypeCode = SeparationApprovalSource.Code }));
        var second = await ActAsync(first, "submit", null);
        Assert.Equal("UnderApproval", second.Status);
        Assert.NotNull(second.ApprovalId);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(requests + "/" + draft.Id + "/commands",
            new SeparationCommand("confirm", "Employer authorization", second.RowVersion))).StatusCode);

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        var approval = await db.Requests.AsNoTracking().SingleAsync(x => x.Id == second.ApprovalId);
        var handler = scope.ServiceProvider.GetServices<IApprovalOutcomeHandler>()
            .Single(x => x.ApplicationTypeCode == SeparationApprovalSource.Code);
        var outcome = new ApprovalOutcomeV1(Guid.NewGuid(), Company.DefaultId, SeparationApprovalSource.Code, draft.Id,
            ApplicantId, approval.Id, approval.SubmissionKey, ApprovalOutcome.Approved, DateTime.UtcNow);
        await handler.ApplyAsync(outcome, default);
        await handler.ApplyAsync(outcome, default);
        var approved = (await client.GetFromJsonAsync<SeparationView>(requests + "/" + draft.Id))!;
        Assert.Equal("Approved", approved.Status);
        Assert.False(approved.DulyAuthorized);
        Assert.Single(approved.History, x => x.Action == "Approved");
        var confirmed = await ActAsync(approved, "confirm", "Authority recorded after review");
        Assert.True(confirmed.DulyAuthorized);
        Select(client, other);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(requests + "/" + draft.Id)).StatusCode);

        async Task<SeparationView> ActAsync(SeparationView item, string action, string? note) =>
            await ReadAsync<SeparationView>(await client.PostAsJsonAsync(requests + "/" + item.Id + "/commands",
                new SeparationCommand(action, note, item.RowVersion)));
    }

    [Fact]
    public async Task PreviewUsesWinningCoverageInclusiveCompanyDatesAndSavedRevisions()
    {
        var (admin, _) = await StartAsync();
        using var client = admin;
        var options = await client.GetFromJsonAsync<ApprovalWorkflowOptions>(Route + "/options");
        Assert.NotNull(options);
        Assert.Equal(Today, options.BusinessDate);
        Assert.Contains(options.Employees, x => x.Id == ApplicantId);
        Assert.Equal(new[] { "ATTENDANCE_APPLICATION", "BENEFIT_REQUEST", "CHANGE_SCHEDULE", "EMPLOYEE_MOVEMENT", "EMPLOYMENT_CONTRACT", "EMPLOYMENT_SEPARATION", "FINAL_CANDIDATE_SELECTION",
                "LEAVE", "MANPOWER_REQUEST", "NOTICE_OF_DECISION", "NOTICE_TO_EXPLAIN", "OFFICIAL_BUSINESS", "OVERTIME", "PERFORMANCE_EVALUATION", "RECRUITMENT_JOB_OFFER" },
            options.ApplicationTypes.Where(x => x.IsConsumerAvailable).Select(x => x.Code).Order().ToArray());

        var all = await CreateAsync(client, Input("ALL", ApprovalCoverageMode.AllEmployees, [], Today));
        var departments = await CreateAsync(client, Input("DEPT", ApprovalCoverageMode.Departments,
            [OrganizationSeeder.AdminDepartmentId], Today, Today.AddDays(2)));
        var manualInput = Input("MANUAL", ApprovalCoverageMode.Employees, [ApplicantId], Today, Today);
        var manual = await CreateAsync(client, manualInput);
        Assert.False(manual.Workflow.IsActive);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync(Preview())).StatusCode);
        await ActivateAsync(client, all);
        await ActivateAsync(client, departments);
        manual = await ActivateAsync(client, manual);

        var result = await client.GetFromJsonAsync<ApprovalRoutePreview>(Preview());
        Assert.NotNull(result);
        Assert.Equal("MANUAL", result.Workflow.Code);
        Assert.Equal(ApplicantId, Assert.Single(Assert.Single(result.Levels).Approvers).Id);
        Assert.Equal("DEPT", (await client.GetFromJsonAsync<ApprovalRoutePreview>(Preview(Today.AddDays(1))))!.Workflow.Code);
        Assert.Equal("ALL", (await client.GetFromJsonAsync<ApprovalRoutePreview>(Preview(Today.AddDays(3))))!.Workflow.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync(Preview(Today.AddDays(-1)))).StatusCode);

        var overlap = await CreateAsync(client, Input("OVERLAP", ApprovalCoverageMode.Departments,
            [OrganizationSeeder.AdminDepartmentId], Today.AddDays(2), Today.AddDays(4)));
        Assert.Equal(HttpStatusCode.Conflict, (await StatusAsync(client, overlap, true)).StatusCode);
        var next = await CreateAsync(client, Input("NEXT", ApprovalCoverageMode.Departments,
            [OrganizationSeeder.AdminDepartmentId], Today.AddDays(3), Today.AddDays(4)));
        await ActivateAsync(client, next);

        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
            var type = await db.ApplicationTypes.SingleAsync(x => x.Code == "OVERTIME");
            var previous = await db.Workflows.Include(x => x.Coverage).Include(x => x.Levels).ThenInclude(x => x.Approvers)
                .SingleAsync(x => x.Id == result.WorkflowRevisionId);
            var employment = new ApprovalEmployment(Company.DefaultId, ApplicantId, Guid.NewGuid(),
                OrganizationSeeder.AdminDepartmentId, true);
            db.Requests.Add(ApprovalRequest.SnapshotSubmission(type, [previous], Guid.NewGuid(), Guid.NewGuid(), employment,
                new Dictionary<Guid, ApprovalEmployment> { [ApplicantId] = employment }, Now, TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila")));
            await db.SaveChangesAsync();
        }

        var stale = await client.PutAsJsonAsync(Route + "/" + manual.Workflow.Id, manualInput with { RowVersion = [1] });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var staleArchive = await client.DeleteAsync(Route + "/" + manual.Workflow.Id + "?rowVersion=AQ%3D%3D");
        Assert.Equal(HttpStatusCode.Conflict, staleArchive.StatusCode);
        var revised = await ReadAsync<ApprovalWorkflowDetails>(await client.PutAsJsonAsync(Route + "/" + manual.Workflow.Id,
            manualInput with { Name = "Revised", Levels = [manualInput.Levels[0] with { Name = "Revised review" }], RowVersion = manual.RowVersion }));
        Assert.Equal(manual.Workflow.Id, revised.Workflow.Id);
        Assert.Equal(2, revised.Workflow.Version);
        Assert.True(revised.Workflow.IsActive);
        var after = (await client.GetFromJsonAsync<ApprovalRoutePreview>(Preview()))!;
        Assert.NotEqual(result.WorkflowRevisionId, after.WorkflowRevisionId);
        Assert.Equal("Revised review", Assert.Single(after.Levels).Name);
        await ReadAsync<ApprovalWorkflowDetails>(await StatusAsync(client, revised, false));
        Assert.Equal("DEPT", (await client.GetFromJsonAsync<ApprovalRoutePreview>(Preview()))!.Workflow.Code);

        var hr = await CreateAsync(client, Input("HR", ApprovalCoverageMode.Departments,
            [OrganizationSeeder.HrDepartmentId], Today));
        await ActivateAsync(client, hr);
        await using (var movement = Services.CreateAsyncScope())
        {
            var organization = movement.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = organization.BeginSetupScope();
            var assignment = await organization.EmployeeAssignments.SingleAsync(x => x.EmployeeId == ApplicantId && x.IsPrimary);
            assignment.Close(Today);
            await organization.SaveChangesAsync();
            organization.EmployeeAssignments.Add(new EmployeeAssignment
            {
                CompanyId = Company.DefaultId, EmployeeId = ApplicantId, EmploymentTypeId = assignment.EmploymentTypeId,
                DepartmentId = OrganizationSeeder.HrDepartmentId, PositionId = OrganizationSeeder.HrOfficerPositionId,
                EffectiveFrom = Today.AddDays(1), Reason = "Department change"
            });
            await organization.SaveChangesAsync();
        }
        Assert.Equal("DEPT", (await client.GetFromJsonAsync<ApprovalRoutePreview>(Preview()))!.Workflow.Code);
        Assert.Equal("HR", (await client.GetFromJsonAsync<ApprovalRoutePreview>(Preview(Today.AddDays(1))))!.Workflow.Code);

        await using var verify = Services.CreateAsyncScope();
        var stored = verify.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        var snapshot = await stored.Requests.Include(x => x.Levels).SingleAsync();
        Assert.Equal(result.WorkflowRevisionId, snapshot.WorkflowId);
        Assert.Equal(1, snapshot.WorkflowVersion);
        Assert.Equal("Review", Assert.Single(snapshot.Levels).NameSnapshot);
        Assert.Equal(5, await stored.AuditEvents.CountAsync(x => x.EventType == ApprovalEventType.WorkflowActivated));
    }

    [Fact]
    public async Task WorkflowEndpointsAndOptionsAreScopedToOneAuthorizedCompany()
    {
        var (admin, otherCompany) = await StartAsync();
        using var client = admin;
        var draft = await CreateAsync(client, Input("A", ApprovalCoverageMode.AllEmployees, [], Today));
        Select(client, otherCompany);
        Assert.Empty((await client.GetFromJsonAsync<ApprovalWorkflowSummary[]>(Route))!);
        Assert.Empty((await client.GetFromJsonAsync<ApprovalWorkflowOptions>(Route + "/options"))!.Employees);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Route + "/" + draft.Workflow.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await StatusAsync(client, draft, true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Preview())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync(Route, Input("B", ApprovalCoverageMode.AllEmployees, [], Today))).StatusCode);
        Select(client, Company.DefaultId);
        client.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{otherCompany}");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Route)).StatusCode);
        client.DefaultRequestHeaders.Remove("X-Company-Ids");

        await using var scope = Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await identity.Roles.Include(x => x.Permissions)
            .SingleAsync(x => x.Id == AdministrationService.AdministratorRoleId);
        var read = role.Permissions.Single(x => x.Code == ApprovalPermissions.Read);
        role.ReplacePermissions([read]);
        var assignment = await identity.UserRoles.Include(x => x.Scopes)
            .SingleAsync(x => x.RoleId == role.Id && x.UserId == AdministrationService.AdministratorId);
        await identity.SaveChangesAsync();

        using var reader = await LoginAsync();
        Select(reader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Route)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await StatusAsync(reader, draft, true)).StatusCode);
        Select(reader, otherCompany);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(Preview())).StatusCode);

        assignment.Scopes.Clear();
        assignment.Scopes.Add(new UserRoleScope { UserRoleId = assignment.Id, ScopeType = ScopeType.Own });
        await identity.SaveChangesAsync();
        using var own = await LoginAsync();
        Select(own, Company.DefaultId);
        Assert.Equal(HttpStatusCode.Forbidden, (await own.GetAsync(Route)).StatusCode);
    }

    [Fact]
    public async Task ActivationRevalidatesReferencesAndRuntimeRoutingFailsClosed()
    {
        var (admin, _) = await StartAsync();
        using var client = admin;
        var input = Input("FIRST", ApprovalCoverageMode.AllEmployees, [], Today);
        var workflow = await CreateAsync(client, input);
        var typeId = ApprovalApplicationType.Registered.Single(x => x.Code == "OVERTIME").Id;
        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
            var seeded = await db.Workflows.Include(x => x.Levels).ThenInclude(x => x.Approvers)
                .SingleAsync(x => x.WorkflowKey == workflow.Workflow.Id);
            var type = await db.ApplicationTypes.SingleAsync(x => x.Id == typeId);
            var legacy = ApprovalWorkflow.Create(Company.DefaultId, type, "LEGACY", "Legacy", 1, ApprovalMode.Sequential, 1,
                ApprovalCoverageMode.AllEmployees, true, Today, null,
                [new(1, "Review", ApprovalCompletionRule.AnyOne, [ApplicantId], true)], [], Now);
            db.Workflows.Add(legacy);
            seeded.Activate(Now);
            await db.SaveChangesAsync();
        }

        var ambiguous = await client.GetAsync(Preview());
        Assert.Equal(HttpStatusCode.Conflict, ambiguous.StatusCode);
        Assert.Contains("same coverage priority", await ambiguous.Content.ReadAsStringAsync());

        var department = await CreateAsync(client, Input("DEPT", ApprovalCoverageMode.Departments,
            [OrganizationSeeder.HrDepartmentId], Today));
        await using (var scope = Services.CreateAsyncScope())
        {
            var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = organization.BeginSetupScope();
            var hr = await organization.Departments.SingleAsync(x => x.Id == OrganizationSeeder.HrDepartmentId);
            hr.IsActive = false;
            await organization.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await StatusAsync(client, department, true)).StatusCode);
    }

    [Fact]
    public async Task InboxOwnScopeShowsAssignedWorkAndMinimalApplicantData()
    {
        var (admin, otherCompany) = await StartAsync();
        using var adminClient = admin;
        var otherEmployment = new Employee
        {
            CompanyId = Company.DefaultId, EmployeeNumber = "SOURCE", FirstName = "Source", LastName = "Applicant",
            DepartmentId = OrganizationSeeder.AdminDepartmentId, PositionId = OrganizationSeeder.ManagerPositionId,
            EmploymentTypeId = OrganizationSeeder.PermanentTypeId, EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
            OriginalHireDate = new DateOnly(2020, 1, 1), CurrentEmploymentStartDate = new DateOnly(2020, 1, 1),
            DateOfBirth = new DateOnly(1990, 7, 4), WorkEmail = "private@example.test"
        };
        ApprovalRequest assigned;
        ApprovalRequest unrelated;
        ApprovalRequest secondCompanyRequest;
        await using (var scope = Services.CreateAsyncScope())
        {
            var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = org.BeginSetupScope();
            var reviewer = await org.Employees.SingleAsync(employee => employee.Id == ApplicantId);
            org.Employees.Add(otherEmployment);
            var department = new Department { CompanyId = otherCompany, Code = "OPS", Name = "Operations" };
            var position = new Position { CompanyId = otherCompany, Code = "REVIEW", Title = "Reviewer" };
            var employmentType = new EmploymentType { CompanyId = otherCompany, Code = "PERM", Name = "Permanent" };
            var employmentStatus = new EmploymentStatus { CompanyId = otherCompany, Code = "ACTIVE", Name = "Active", AllowsAccess = true };
            department.Validate();
            position.Validate();
            employmentType.Validate();
            employmentStatus.Validate();
            var secondReviewer = SecondEmployment("B-REVIEWER", reviewer.PersonId);
            var secondApplicant = SecondEmployment("B-APPLICANT", Guid.Empty);
            org.AddRange(department, position, employmentType, employmentStatus, secondReviewer, secondApplicant);
            await org.SaveChangesAsync();

            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            await new IdentitySeeder(identity, new PasswordService()).LinkAdministratorEmployeeAsync(ApplicantId);
            var role = await identity.Roles.Include(item => item.Permissions)
                .SingleAsync(item => item.Id == AdministrationService.AdministratorRoleId);
            role.ReplacePermissions(role.Permissions.Where(item => item.Code is ApprovalPermissions.InboxRead or ApprovalPermissions.Decide).ToArray());
            var membership = await identity.UserRoles.Include(item => item.Scopes).SingleAsync(item => item.RoleId == role.Id);
            membership.Scopes.Clear();
            membership.Scopes.Add(new UserRoleScope { UserRoleId = membership.Id, ScopeType = ScopeType.Own });
            var secondRole = new Role { CompanyId = otherCompany, Name = "Own approval tasks" };
            secondRole.ReplacePermissions(role.Permissions);
            var secondAssignment = new UserRole
            {
                CompanyId = otherCompany, UserId = membership.UserId, RoleId = secondRole.Id, Role = secondRole
            };
            secondAssignment.Scopes.Add(new UserRoleScope { UserRoleId = secondAssignment.Id, ScopeType = ScopeType.Own });
            identity.Roles.Add(secondRole);
            identity.UserRoles.Add(secondAssignment);
            identity.CompanyMemberships.Add(new CompanyMembership
            {
                CompanyId = otherCompany, PrincipalId = membership.UserId, EmployeeId = secondReviewer.Id
            });
            await identity.SaveChangesAsync();

            var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
            var type = await db.ApplicationTypes.SingleAsync(item => item.Code == "OVERTIME");
            assigned = Seed("ASSIGNED", otherEmployment, reviewer);
            unrelated = Seed("UNRELATED", reviewer, otherEmployment);
            secondCompanyRequest = Seed("SECOND", secondApplicant, secondReviewer);
            Seed("SECOND-UNRELATED", secondReviewer, secondApplicant);
            await db.SaveChangesAsync();

            Employee SecondEmployment(string number, Guid personId)
            {
                var employment = new Employee
                {
                    CompanyId = otherCompany, PersonId = personId, EmployeeNumber = number, FirstName = number, LastName = "Test",
                    DepartmentId = department.Id, PositionId = position.Id, EmploymentTypeId = employmentType.Id,
                    EmploymentStatusId = employmentStatus.Id, OriginalHireDate = new DateOnly(2020, 1, 1),
                    CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
                };
                employment.Validate();
                return employment;
            }

            ApprovalRequest Seed(string code, Employee source, Employee approver)
            {
                var workflow = ApprovalWorkflow.Create(source.CompanyId, type, code, code, 1, ApprovalMode.Sequential,
                    1, ApprovalCoverageMode.AllEmployees, true, Today, null,
                    [new(1, "Review", ApprovalCompletionRule.AnyOne, [approver.Id])], [], Now);
                db.Workflows.Add(workflow);
                ApprovalEmployment Facts(Employee employee) => new(employee.CompanyId, employee.Id, employee.PersonId, employee.DepartmentId, true);
                var request = ApprovalRequest.SnapshotSubmission(type, [workflow], Guid.NewGuid(), Guid.NewGuid(), Facts(source),
                    new Dictionary<Guid, ApprovalEmployment> { [approver.Id] = Facts(approver) }, Now, TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila"));
                db.Requests.Add(request);
                db.AuditEvents.Add(new ApprovalAuditEvent(request.CompanyId, ApprovalEventType.RequestSubmitted,
                    Guid.NewGuid(), Now, workflow.Id, request.Id));
                db.AuditEvents.Add(new ApprovalAuditEvent(request.CompanyId, ApprovalEventType.LevelActivated,
                    Guid.NewGuid(), Now, workflow.Id, request.Id, levelNumber: 1));
                return request;
            }
        }

        using var reader = await LoginAsync();
        Select(reader, Company.DefaultId);
        const string inbox = "/api/approvals/inbox";
        var row = Assert.Single((await reader.GetFromJsonAsync<ApprovalInboxPage>(inbox))!.Items);
        Assert.Equal(assigned.Id, row.RequestId);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/organization/employees/" + otherEmployment.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"{inbox}/{Company.DefaultId}/{unrelated.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"{inbox}/{otherCompany}/{assigned.Id}")).StatusCode);

        var route = $"{inbox}/{Company.DefaultId}/{assigned.Id}";
        var json = await reader.GetStringAsync(route);
        Assert.Contains("Source Applicant", json);
        Assert.Contains("RequestSubmitted", json);
        var ordered = (await reader.GetFromJsonAsync<ApprovalInboxRequest>(route))!.Timeline;
        Assert.Equal(new[] { "RequestSubmitted", "LevelActivated" }, ordered.Select(item => item.EventType));
        Assert.DoesNotContain("private@example.test", json);
        Assert.DoesNotContain("dateOfBirth", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("personId", json, StringComparison.OrdinalIgnoreCase);

        var decision = route + $"/tasks/{row.Id}/decision";
        Assert.Equal(HttpStatusCode.BadRequest,
            (await reader.PostAsJsonAsync(decision, new ApprovalInboxDecision(ApprovalDecision.Reject, " "))).StatusCode);
        var result = await ReadAsync<ApprovalDecisionResult>(await reader.PostAsJsonAsync(decision,
            new ApprovalInboxDecision(ApprovalDecision.Approve, "Reviewed")));
        Assert.Equal(ApprovalRequestStatus.Approved, result.Request.Status);
        Assert.Empty((await reader.GetFromJsonAsync<ApprovalInboxPage>(inbox))!.Items);
        Assert.Equal(row.Id, Assert.Single((await reader.GetFromJsonAsync<ApprovalInboxPage>(inbox + "?history=true"))!.Items).Id);

        reader.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{otherCompany}");
        var second = Assert.Single((await reader.GetFromJsonAsync<ApprovalInboxPage>(inbox))!.Items);
        Assert.Equal(otherCompany, second.CompanyId);
        Assert.Equal(secondCompanyRequest.Id, second.RequestId);
        Assert.Equal(row.Id, Assert.Single((await reader.GetFromJsonAsync<ApprovalInboxPage>(inbox + "?history=true"))!.Items).Id);
        var secondPath = $"{inbox}/{otherCompany}/{second.RequestId}";
        var secondDecision = secondPath + $"/tasks/{second.Id}/decision";
        var approve = new ApprovalInboxDecision(ApprovalDecision.Approve, null);
        Assert.Equal(HttpStatusCode.BadRequest, (await reader.GetAsync(secondPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(secondDecision, approve)).StatusCode);
        reader.DefaultRequestHeaders.Remove("X-Company-Ids");
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(secondDecision, approve)).StatusCode);
        Select(reader, otherCompany);
        Assert.Equal("B-APPLICANT", (await reader.GetFromJsonAsync<ApprovalInboxRequest>(secondPath))!.Applicant.Code);
        Assert.Equal(ApprovalRequestStatus.Approved,
            (await ReadAsync<ApprovalDecisionResult>(await reader.PostAsJsonAsync(secondDecision, approve))).Request.Status);
        Assert.Equal(second.Id, Assert.Single((await reader.GetFromJsonAsync<ApprovalInboxPage>(inbox + "?history=true"))!.Items).Id);
    }

    private static ApprovalWorkflowInput Input(string code, ApprovalCoverageMode coverage, Guid[] ids, DateOnly start, DateOnly? end = null) =>
        new("OVERTIME", code, code, ApprovalMode.Sequential, 3, coverage, start, end,
            [new(1, "Review", ApprovalCompletionRule.AnyOne, [ApplicantId], true)], ids, null);

    private async Task<(HttpClient Admin, Guid OtherCompany)> StartAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        await OrganizationTestSeeder.SeedAsync(organization);
        var other = new Company { Code = "B", LegalName = "Company B", DisplayName = "Company B" };
        using (organization.BeginSetupScope())
        {
            organization.Companies.Add(other);
            await organization.SaveChangesAsync();
        }

        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var seeder = new IdentitySeeder(identity, new PasswordService());
        await seeder.SeedAsync(password);
        await seeder.SeedGrantsAsync();
        Assert.Equal(2, await identity.Permissions.CountAsync(x => x.Code.StartsWith("approvals.workflows.")));
        await scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>().Database.EnsureCreatedAsync();
        var client = await LoginAsync();
        Select(client, Company.DefaultId);
        return (client, other.Id);
    }

    private async Task<HttpClient> LoginAsync()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        var session = await ReadAsync<LoginResponse>(await client.PostAsJsonAsync("/api/users/login", new { username = "administrator", password }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private static void Select(HttpClient client, Guid company)
    {
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        client.DefaultRequestHeaders.Add("X-Company-Id", company.ToString());
    }

    private static string Preview(DateOnly? date = null) =>
        Route + $"/route-preview?applicationTypeCode=OVERTIME&applicantEmployeeId={ApplicantId}" +
        (date.HasValue ? $"&businessDate={date:yyyy-MM-dd}" : "");

    private static async Task<ApprovalWorkflowDetails> CreateAsync(HttpClient client, ApprovalWorkflowInput input) =>
        await ReadAsync<ApprovalWorkflowDetails>(await client.PostAsJsonAsync(Route, input));

    private static Task<HttpResponseMessage> StatusAsync(HttpClient client, ApprovalWorkflowDetails details, bool active) =>
        client.PutAsJsonAsync(Route + "/" + details.Workflow.Id + "/status", new ApprovalWorkflowStatusInput(active, details.RowVersion));

    private static async Task<ApprovalWorkflowDetails> ActivateAsync(HttpClient client, ApprovalWorkflowDetails details) =>
        await ReadAsync<ApprovalWorkflowDetails>(await StatusAsync(client, details, true));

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

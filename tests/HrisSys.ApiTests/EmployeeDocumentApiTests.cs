using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Identity.Application.DTOs;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Organization.Application.DTOs;
using Organization.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class EmployeeDocumentApiTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();
    private readonly string storagePath =
        Path.Combine(Path.GetTempPath(), "hris-docs-api-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString() + Guid.NewGuid().ToString("N"));
        builder.UseSetting("Documents:StoragePath", storagePath);
        builder.UseSetting("Documents:MaxFileSizeBytes", "1048576");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
        });
    }

    private HttpClient CreateBrowserClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        client.DefaultRequestHeaders.Add("X-Company-Id", "11111111-1111-1111-1111-111111111111");
        return client;
    }

    private async Task<HttpClient> StartAsync()
    {
        var client = CreateBrowserClient();
        using var scope = Services.CreateScope();
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        await LoginAsync(client, "administrator", password);
        return client;
    }

    private static async Task LoginAsync(HttpClient client, string username, string password)
    {
        var login = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
    }

    private static async Task<EmployeeResponse> CreateEmployeeAsync(HttpClient admin, string number, Guid departmentId)
    {
        var response = await admin.PostAsJsonAsync("/api/organization/employees", new
        {
            employeeNumber = number,
            firstName = number,
            lastName = "Documents",
            departmentId,
            positionId = OrganizationSeeder.HrOfficerPositionId,
            employmentTypeId = OrganizationSeeder.PermanentTypeId,
            employmentStatusId = OrganizationSeeder.ActiveStatusId,
            originalHireDate = "2020-01-01",
            currentEmploymentStartDate = "2020-01-01"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<UserResponse> CreateUserAsync(HttpClient admin, string username, Guid employeeId)
    {
        var response = await admin.PostAsJsonAsync("/api/users", new { username, password, employeeId });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    private static async Task<RoleResponse> CreateRoleAsync(HttpClient admin, string name, params Guid[] permissionIds)
    {
        var create = await admin.PostAsJsonAsync("/api/roles", new { name });
        create.EnsureSuccessStatusCode();
        var role = (await create.Content.ReadFromJsonAsync<RoleResponse>())!;
        var permissions = await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids = permissionIds, rowVersion = role.RowVersion });
        permissions.EnsureSuccessStatusCode();
        return role;
    }

    private static async Task AssignRoleAsync(HttpClient admin, UserResponse user, Guid roleId)
    {
        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles",
            new { assignments = new[] { new { roleId, scopes = new[] { new { scopeType = ScopeType.Organization } } } },
                rowVersion = user.RowVersion });
        response.EnsureSuccessStatusCode();
    }

    private static async Task AssignOwnRoleAsync(HttpClient admin, UserResponse user, Guid roleId)
    {
        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles",
            new
            {
                assignments = new[] { new { roleId, scopes = new[] { new { scopeType = ScopeType.Own } } } },
                rowVersion = user.RowVersion
            });
        response.EnsureSuccessStatusCode();
    }

    private static byte[] Pdf(string marker) =>
        Encoding.ASCII.GetBytes($"%PDF-1.4\n% {marker}\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF\n");

    private static MultipartFormDataContent Form(byte[] content, string fileName, string contentType,
        Guid? documentTypeId = null, string? expirationDate = null, byte[]? rowVersion = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        if (documentTypeId is Guid typeId) form.Add(new StringContent(typeId.ToString()), "documentTypeId");
        if (expirationDate is not null) form.Add(new StringContent(expirationDate), "expirationDate");
        if (rowVersion is not null) form.Add(new StringContent(Convert.ToBase64String(rowVersion)), "rowVersion");
        return form;
    }

    private static string Day(int offsetFromToday) =>
        DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offsetFromToday).ToString("yyyy-MM-dd");

    [Fact]
    public async Task DocumentManagementEndpointsSupportUploadVersioningPreviewStatusAndDelete()
    {
        try
        {
            using var admin = await StartAsync();
            var target = await CreateEmployeeAsync(admin, "DOC-P9-API-01", OrganizationSeeder.HrDepartmentId);
            var baseUrl = $"/api/organization/employees/{target.Id}/documents";
            var pdsId = OrganizationSeeder.PersonalDataSheetTypeId;

            // Seeded document types are exposed and anonymous access is rejected.
            var types = (await admin.GetFromJsonAsync<EmployeeDocumentTypeResponse[]>(
                "/api/organization/document-types"))!;
            Assert.Equal(10, types.Length);
            Assert.Contains(types, t => t.Code == "PDS" && t.IsRequired);
            using var anonymous = CreateBrowserClient();
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await anonymous.GetAsync($"/api/organization/document-types")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(baseUrl)).StatusCode);

            // Document type management validates duplicates and voice/status updates.
            var createType = await admin.PostAsJsonAsync("/api/organization/document-types", new
            {
                code = "MEDICAL",
                name = "Medical Record",
                description = "Annual medical examination",
                isRequired = false,
                isActive = true,
                sortOrder = 11
            });
            createType.EnsureSuccessStatusCode();
            var createdType = (await createType.Content.ReadFromJsonAsync<EmployeeDocumentTypeResponse>())!;
            Assert.Equal("MEDICAL", createdType.Code);
            Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/organization/document-types",
                new { code = "MEDICAL", name = "Duplicate code" })).StatusCode);
            var archiveType = await admin.PutAsJsonAsync($"/api/organization/document-types/{createdType.Id}/status",
                new { isActive = false, rowVersion = createdType.RowVersion });
            archiveType.EnsureSuccessStatusCode();
            Assert.False((await archiveType.Content.ReadFromJsonAsync<EmployeeDocumentTypeResponse>())!.IsActive);

            // Invalid uploads are rejected before storage.
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(baseUrl, Form(Pdf("bad"), "bad.exe",
                "application/pdf", pdsId))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(baseUrl, Form(Pdf("bad"), "fake.png",
                "image/png", pdsId))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(baseUrl, Form(
                Encoding.ASCII.GetBytes("X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*"),
                "eicar.pdf", "application/pdf", pdsId))).StatusCode);

            // A valid PDF uploads as version 1.
            var upload = await admin.PostAsync(baseUrl,
                Form(Pdf("v1"), "pds 2026.pdf", "application/pdf", pdsId, Day(10)));
            upload.EnsureSuccessStatusCode();
            var document = (await upload.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("pds 2026.pdf", document.OriginalFileName);
            Assert.Equal("application/pdf", document.ContentType);
            Assert.Equal("PDS", document.DocumentTypeCode);
            Assert.Equal(1, document.VersionCount);
            Assert.True(document.IsExpiringSoon);
            var firstVersionId = document.CurrentVersionId;

            // Authorized inline preview and attachment download stream the private file with safe headers.
            var preview = await admin.GetAsync(
                $"{baseUrl}/{document.Id}/versions/{firstVersionId}/content?disposition=inline");
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            Assert.Equal("application/pdf", preview.Content.Headers.ContentType?.MediaType);
            Assert.Equal("nosniff", preview.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Contains("no-store", preview.Headers.CacheControl?.ToString());
            Assert.Equal("inline", preview.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal(Encoding.ASCII.GetString(Pdf("v1")), await preview.Content.ReadAsStringAsync());
            var download = await admin.GetAsync(
                $"{baseUrl}/{document.Id}/versions/{firstVersionId}/content?disposition=attachment");
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);

            // Replacement creates version 2 and keeps version 1 available.
            var replace = await admin.PostAsync($"{baseUrl}/{document.Id}/replace",
                Form(Pdf("v2"), "pds v2.pdf", "application/pdf", null, Day(-1), document.RowVersion));
            replace.EnsureSuccessStatusCode();
            var replaced = (await replace.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal(2, replaced.VersionCount);
            Assert.Equal("pds v2.pdf", replaced.OriginalFileName);
            Assert.True(replaced.IsExpired);
            var oldVersion = await admin.GetAsync(
                $"{baseUrl}/{document.Id}/versions/{firstVersionId}/content?disposition=inline");
            oldVersion.EnsureSuccessStatusCode();
            Assert.Equal(Encoding.ASCII.GetString(Pdf("v1")), await oldVersion.Content.ReadAsStringAsync());

            // Metadata update and archive/restore transitions.
            var update = await admin.PutAsJsonAsync($"{baseUrl}/{document.Id}", new
            {
                documentTypeId = OrganizationSeeder.EmploymentContractTypeId,
                expirationDate = (string?)null,
                rowVersion = replaced.RowVersion
            });
            update.EnsureSuccessStatusCode();
            var updated = (await update.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("EMPLOYMENT-CONTRACT", updated.DocumentTypeCode);
            Assert.False(updated.IsExpired);
            var archive = await admin.PutAsJsonAsync($"{baseUrl}/{document.Id}/status",
                new { status = "Archived", rowVersion = updated.RowVersion });
            archive.EnsureSuccessStatusCode();
            var archived = (await archive.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("Archived", archived.Status);
            Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"{baseUrl}/{document.Id}/replace",
                Form(Pdf("v3"), "pds v3.pdf", "application/pdf", null, null, archived.RowVersion))).StatusCode);
            var restore = await admin.PutAsJsonAsync($"{baseUrl}/{document.Id}/status",
                new { status = "Active", rowVersion = archived.RowVersion });
            restore.EnsureSuccessStatusCode();
            var restored = (await restore.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("Active", restored.Status);

            // The legacy DELETE endpoint archives the document and retains its history and private file.
            var list = (await admin.GetFromJsonAsync<EmployeeDocumentResponse[]>(baseUrl))!;
            Assert.Single(list);
            var delete = await admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"{baseUrl}/{document.Id}")
            {
                Content = JsonContent.Create(new { rowVersion = restored.RowVersion })
            });
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
            var retained = (await admin.GetFromJsonAsync<EmployeeDocumentResponse>($"{baseUrl}/{document.Id}"))!;
            Assert.Equal("Archived", retained.Status);
            Assert.Equal(2, retained.VersionCount);
            var retainedContent = await admin.GetAsync(
                $"{baseUrl}/{document.Id}/versions/{retained.CurrentVersionId}/content?disposition=inline");
            retainedContent.EnsureSuccessStatusCode();
            Assert.Equal(Encoding.ASCII.GetString(Pdf("v2")), await retainedContent.Content.ReadAsStringAsync());
            var retainedList = await admin.GetFromJsonAsync<EmployeeDocumentResponse[]>(baseUrl);
            Assert.Single(retainedList!);
        }
        finally
        {
            try
            {
                if (Directory.Exists(storagePath)) Directory.Delete(storagePath, true);
            }
            catch
            {
                // Temp cleanup is best-effort on locked files.
            }
        }
    }

    [Fact]
    public async Task VerificationRequiresIndependentAuthorizedReviewerAndPreservesCorrectionHistory()
    {
        try
        {
            using var admin = await StartAsync();
            var employee = await CreateEmployeeAsync(admin, "DOC-VERIFY-API-01", OrganizationSeeder.HrDepartmentId);
            var baseUrl = $"/api/organization/employees/{employee.Id}/documents";
            var upload = await admin.PostAsync(baseUrl,
                Form(Pdf("verify-v1"), "verification.pdf", "application/pdf",
                    OrganizationSeeder.PersonalDataSheetTypeId));
            upload.EnsureSuccessStatusCode();
            var submitted = (await upload.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("Pending", submitted.VerificationStatus);
            Assert.Equal("Submitted", Assert.Single(submitted.VerificationHistory).Action);

            var selfReview = await admin.PostAsJsonAsync($"{baseUrl}/{submitted.Id}/verification",
                new { decision = "Verified", rowVersion = submitted.RowVersion });
            Assert.Equal(HttpStatusCode.Forbidden, selfReview.StatusCode);

            var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
            var role = await CreateRoleAsync(admin, "DocumentVerifier",
                permissions.Single(p => p.Code == "employees.read").Id,
                permissions.Single(p => p.Code == "employees.documents.read").Id,
                permissions.Single(p => p.Code == "employees.documents.verify").Id);
            var subjectUser = await CreateUserAsync(admin, "document.subject", employee.Id);
            await AssignRoleAsync(admin, subjectUser, role.Id);
            using var subjectClient = CreateBrowserClient();
            await LoginAsync(subjectClient, "document.subject", password);
            Assert.Equal(HttpStatusCode.Forbidden, (await subjectClient.PostAsJsonAsync(
                $"{baseUrl}/{submitted.Id}/verification",
                new { decision = "Verified", rowVersion = submitted.RowVersion })).StatusCode);

            var reviewerEmployee = await CreateEmployeeAsync(admin, "DOC-VERIFY-API-02",
                OrganizationSeeder.HrDepartmentId);
            var reviewerUser = await CreateUserAsync(admin, "document.verifier", reviewerEmployee.Id);
            await AssignRoleAsync(admin, reviewerUser, role.Id);
            using var reviewer = CreateBrowserClient();
            await LoginAsync(reviewer, "document.verifier", password);

            var missingReason = await reviewer.PostAsJsonAsync($"{baseUrl}/{submitted.Id}/verification",
                new { decision = "NeedsCorrection", reason = " ", rowVersion = submitted.RowVersion });
            Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
            var correction = await reviewer.PostAsJsonAsync($"{baseUrl}/{submitted.Id}/verification",
                new { decision = "NeedsCorrection", reason = "Upload a readable copy.", rowVersion = submitted.RowVersion });
            correction.EnsureSuccessStatusCode();
            var returned = (await correction.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("NeedsCorrection", returned.VerificationStatus);
            Assert.Equal("Upload a readable copy.", returned.VerificationHistory.Last().Reason);

            var replacement = await admin.PostAsync($"{baseUrl}/{submitted.Id}/replace",
                Form(Pdf("verify-v2"), "verification-v2.pdf", "application/pdf", null, null, returned.RowVersion));
            replacement.EnsureSuccessStatusCode();
            var resubmitted = (await replacement.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("Pending", resubmitted.VerificationStatus);
            Assert.Equal("Resubmitted", resubmitted.VerificationHistory.Last().Action);

            var verify = await reviewer.PostAsJsonAsync($"{baseUrl}/{submitted.Id}/verification",
                new { decision = "Verified", rowVersion = resubmitted.RowVersion });
            verify.EnsureSuccessStatusCode();
            var verified = (await verify.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("Verified", verified.VerificationStatus);
            Assert.Equal(4, verified.VerificationHistory.Length);
            var repeated = await reviewer.PostAsJsonAsync($"{baseUrl}/{submitted.Id}/verification",
                new { decision = "Verified", rowVersion = resubmitted.RowVersion });
            Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);

            var readOnlyRole = await CreateRoleAsync(admin, "DocumentReadOnly",
                permissions.Single(p => p.Code == "employees.read").Id,
                permissions.Single(p => p.Code == "employees.documents.read").Id);
            var readOnlyUser = await CreateUserAsync(admin, "document.readonly", reviewerEmployee.Id);
            await AssignRoleAsync(admin, readOnlyUser, readOnlyRole.Id);
            using var noVerify = CreateBrowserClient();
            await LoginAsync(noVerify, "document.readonly", password);
            var readerView = (await noVerify.GetFromJsonAsync<EmployeeDocumentResponse[]>(baseUrl))!;
            Assert.All(readerView.Single().VerificationHistory, entry => Assert.Null(entry.Reason));
            Assert.Equal(HttpStatusCode.Forbidden, (await noVerify.PostAsJsonAsync(
                $"{baseUrl}/{submitted.Id}/verification",
                new { decision = "Verified", rowVersion = verified.RowVersion })).StatusCode);
        }
        finally
        {
            try
            {
                if (Directory.Exists(storagePath)) Directory.Delete(storagePath, true);
            }
            catch
            {
                // Temp cleanup is best-effort on locked files.
            }
        }
    }

    [Fact]
    public async Task DocumentRequirementsResolveScopeDeadlinesAndAuthorizedExemptions()
    {
        using var admin = await StartAsync();
        var employee = await CreateEmployeeAsync(admin, "DOC-REQ-API-01", OrganizationSeeder.HrDepartmentId);
        var typeResponse = await admin.PostAsJsonAsync("/api/organization/document-types", new
        {
            code = "HR-REQUIREMENT",
            name = "HR Department Certificate",
            isRequired = true,
            requiredDepartmentId = OrganizationSeeder.HrDepartmentId,
            dueWithinDays = 0,
            gracePeriodDays = 0,
            allowsExemption = true,
            requiresExpiration = false,
            allowedExtensions = ".pdf",
            isActive = true,
            sortOrder = 40
        });
        typeResponse.EnsureSuccessStatusCode();
        var type = (await typeResponse.Content.ReadFromJsonAsync<EmployeeDocumentTypeResponse>())!;
        Assert.Equal(OrganizationSeeder.HrDepartmentId, type.RequiredDepartmentId);

        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var readOnlyRole = await CreateRoleAsync(admin, "RequirementReadOnly",
            permissions.Single(p => p.Code == "employees.read").Id,
            permissions.Single(p => p.Code == "employees.documents.read").Id);
        var readOnlyUser = await CreateUserAsync(admin, "requirement.readonly", employee.Id);
        await AssignRoleAsync(admin, readOnlyUser, readOnlyRole.Id);
        using var readOnlyClient = CreateBrowserClient();
        await LoginAsync(readOnlyClient, "requirement.readonly", password);
        Assert.Equal(HttpStatusCode.Forbidden, (await readOnlyClient.PutAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/documents/requirements/{type.Id}/exemption",
            new { reason = "Unauthorized exemption", expiresOn = (string?)null })).StatusCode);

        var outOfScopeType = await admin.PostAsJsonAsync("/api/organization/document-types", new
        {
            code = "ADMIN-REQUIREMENT",
            name = "Administration Certificate",
            isRequired = true,
            requiredDepartmentId = OrganizationSeeder.AdminDepartmentId,
            allowsExemption = true,
            requiresExpiration = false,
            allowedExtensions = ".pdf",
            isActive = true,
            sortOrder = 41
        });
        outOfScopeType.EnsureSuccessStatusCode();

        var baseUrl = $"/api/organization/employees/{employee.Id}/documents";
        var completenessUrl = $"/api/organization/employees/{employee.Id}/completeness";
        var initial = (await admin.GetFromJsonAsync<EmployeeCompletenessResponse>(completenessUrl))!;
        var requirement = Assert.Single(initial.DocumentRequirements!, x => x.DocumentTypeId == type.Id);
        Assert.Equal("Overdue", requirement.Status);
        Assert.DoesNotContain(initial.DocumentRequirements!, x =>
            x.DocumentTypeName == "Administration Certificate");

        var exemptionResponse = await admin.PutAsJsonAsync(
            $"{baseUrl}/requirements/{type.Id}/exemption",
            new { reason = "Employee is assigned temporarily", expiresOn = (string?)null });
        exemptionResponse.EnsureSuccessStatusCode();
        var exemption = (await exemptionResponse.Content.ReadFromJsonAsync<
            EmployeeDocumentRequirementExemptionResponse>())!;
        Assert.Equal("Active", exemption.Status);

        var duplicate = await admin.PutAsJsonAsync($"{baseUrl}/requirements/{type.Id}/exemption",
            new { reason = "Duplicate waiver", expiresOn = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var exempted = (await admin.GetFromJsonAsync<EmployeeCompletenessResponse>(completenessUrl))!;
        Assert.Equal("Exempt", Assert.Single(exempted.DocumentRequirements!, x =>
            x.DocumentTypeId == type.Id).Status);

        var revoke = await admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete,
            $"{baseUrl}/requirements/exemptions/{exemption.Id}")
        {
            Content = JsonContent.Create(new { rowVersion = exemption.RowVersion })
        });
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        var afterRevoke = (await admin.GetFromJsonAsync<EmployeeCompletenessResponse>(completenessUrl))!;
        Assert.Equal("Overdue", Assert.Single(afterRevoke.DocumentRequirements!, x =>
            x.DocumentTypeId == type.Id).Status);

        var renewedExemption = await admin.PutAsJsonAsync(
            $"{baseUrl}/requirements/{type.Id}/exemption",
            new { reason = "Renewed temporary assignment", expiresOn = (string?)null });
        renewedExemption.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task DocumentExpirationUsesConfiguredReminderAndCompanyBusinessDate()
    {
        using var admin = await StartAsync();
        var employee = await CreateEmployeeAsync(admin, "DOC-EXPIRY-API-01", OrganizationSeeder.HrDepartmentId);
        var typeResponse = await admin.PostAsJsonAsync("/api/organization/document-types", new
        {
            code = "EXPIRING-CERT",
            name = "Expiring Certificate",
            category = "GOVERNMENT",
            isRequired = false,
            requiresExpiration = true,
            expirationReminderDays = 7,
            allowedExtensions = ".pdf",
            isActive = true,
            sortOrder = 42
        });
        typeResponse.EnsureSuccessStatusCode();
        var type = (await typeResponse.Content.ReadFromJsonAsync<EmployeeDocumentTypeResponse>())!;
        Assert.Equal(7, type.ExpirationReminderDays);

        var companyZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, companyZone));
        var baseUrl = $"/api/organization/employees/{employee.Id}/documents";
        foreach (var (offset, expectedExpiring) in new[] { (7, true), (8, false) })
        {
            var upload = await admin.PostAsync(baseUrl, Form(Pdf($"expiry-{offset}"),
                $"expiry-{offset}.pdf", "application/pdf", type.Id, today.AddDays(offset).ToString("yyyy-MM-dd")));
            upload.EnsureSuccessStatusCode();
            var document = (await upload.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal(expectedExpiring, document.IsExpiringSoon);
            Assert.False(document.IsExpired);
        }
    }

    [Fact]
    public async Task EmployeeSelfServiceIsOwnScopedAndOnlyExposesConfiguredDocumentTypes()
    {
        try
        {
            using var admin = await StartAsync();
            var employee = await CreateEmployeeAsync(admin, "DOC-SELF-API-01", OrganizationSeeder.HrDepartmentId);
            var otherEmployee = await CreateEmployeeAsync(admin, "DOC-SELF-API-02", OrganizationSeeder.HrDepartmentId);
            var types = (await admin.GetFromJsonAsync<EmployeeDocumentTypeResponse[]>(
                "/api/organization/document-types"))!;
            var pdsType = Assert.Single(types, type => type.Id == OrganizationSeeder.PersonalDataSheetTypeId);
            var enableSelfService = await admin.PutAsJsonAsync($"/api/organization/document-types/{pdsType.Id}",
                new
                {
                    code = pdsType.Code,
                    name = pdsType.Name,
                    description = pdsType.Description,
                    category = pdsType.Category,
                    isRequired = pdsType.IsRequired,
                    allowsEmployeeSelfService = true,
                    requiredDepartmentId = pdsType.RequiredDepartmentId,
                    requiredPositionId = pdsType.RequiredPositionId,
                    requiredEmploymentTypeId = pdsType.RequiredEmploymentTypeId,
                    requiredEmploymentStatusId = pdsType.RequiredEmploymentStatusId,
                    dueWithinDays = pdsType.DueWithinDays,
                    gracePeriodDays = pdsType.GracePeriodDays,
                    allowsExemption = pdsType.AllowsExemption,
                    requiresExpiration = pdsType.RequiresExpiration,
                    expirationReminderDays = pdsType.ExpirationReminderDays,
                    validityPeriodDays = pdsType.ValidityPeriodDays,
                    maxFileSizeBytes = pdsType.MaxFileSizeBytes,
                    allowedExtensions = pdsType.AllowedExtensions,
                    isActive = pdsType.IsActive,
                    sortOrder = pdsType.SortOrder,
                    rowVersion = pdsType.RowVersion
                });
            enableSelfService.EnsureSuccessStatusCode();

            var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
            var role = await CreateRoleAsync(admin, "EmployeeDocumentSelfService",
                permissions.Single(permission => permission.Code == "employees.documents.self.read").Id,
                permissions.Single(permission => permission.Code == "employees.documents.self.manage").Id);
            var user = await CreateUserAsync(admin, "document.self", employee.Id);
            await AssignOwnRoleAsync(admin, user, role.Id);
            using var self = CreateBrowserClient();
            await LoginAsync(self, "document.self", password);

            var allowedTypes = await self.GetFromJsonAsync<EmployeeDocumentTypeResponse[]>(
                "/api/organization/me/document-types");
            Assert.Equal(new[] { OrganizationSeeder.PersonalDataSheetTypeId },
                allowedTypes!.Select(type => type.Id).ToArray());
            Assert.Equal(HttpStatusCode.Forbidden,
                (await self.GetAsync($"/api/organization/employees/{employee.Id}/documents")).StatusCode);

            var otherDocumentResponse = await admin.PostAsync(
                $"/api/organization/employees/{employee.Id}/documents",
                Form(Pdf("hr-only-contract"), "contract.pdf", "application/pdf",
                    OrganizationSeeder.EmploymentContractTypeId));
            otherDocumentResponse.EnsureSuccessStatusCode();
            var otherDocument = (await otherDocumentResponse.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            var otherEmployeeDocument = await admin.PostAsync(
                $"/api/organization/employees/{otherEmployee.Id}/documents",
                Form(Pdf("other-employee"), "other.pdf", "application/pdf",
                    OrganizationSeeder.PersonalDataSheetTypeId));
            otherEmployeeDocument.EnsureSuccessStatusCode();
            var otherEmployeeRecord = (await otherEmployeeDocument.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;

            var uploadResponse = await self.PostAsync("/api/organization/me/documents",
                Form(Pdf("self-v1"), "pds.pdf", "application/pdf", OrganizationSeeder.PersonalDataSheetTypeId));
            uploadResponse.EnsureSuccessStatusCode();
            var submitted = (await uploadResponse.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal(employee.Id, submitted.EmployeeId);
            Assert.Equal("Pending", submitted.VerificationStatus);

            var duplicate = await self.PostAsync("/api/organization/me/documents",
                Form(Pdf("self-v1"), "pds-copy.pdf", "application/pdf", OrganizationSeeder.PersonalDataSheetTypeId));
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
            var disallowedType = await self.PostAsync("/api/organization/me/documents",
                Form(Pdf("self-contract"), "contract.pdf", "application/pdf",
                    OrganizationSeeder.EmploymentContractTypeId));
            Assert.Equal(HttpStatusCode.Forbidden, disallowedType.StatusCode);

            var selfDocuments = (await self.GetFromJsonAsync<EmployeeDocumentResponse[]>(
                "/api/organization/me/documents"))!;
            Assert.Equal(new[] { submitted.Id }, selfDocuments.Select(document => document.Id).ToArray());
            Assert.DoesNotContain(selfDocuments, document => document.Id == otherDocument.Id);
            Assert.DoesNotContain(selfDocuments, document => document.Id == otherEmployeeRecord.Id);
            var completeness = (await self.GetFromJsonAsync<EmployeeCompletenessResponse>(
                "/api/organization/me/completeness"))!;
            Assert.True(completeness.DocumentsAccess);
            Assert.Equal(new[] { OrganizationSeeder.PersonalDataSheetTypeId },
                completeness.DocumentRequirements!.Select(item => item.DocumentTypeId).ToArray());
            var requirement = Assert.Single(completeness.DocumentRequirements!);
            Assert.Equal("PendingVerification", requirement.Status);

            Assert.Equal(HttpStatusCode.NotFound, (await self.GetAsync(
                $"/api/organization/me/documents/{otherDocument.Id}/versions/{otherDocument.CurrentVersionId}/content")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await self.GetAsync(
                $"/api/organization/me/documents/{otherEmployeeRecord.Id}/versions/{otherEmployeeRecord.CurrentVersionId}/content")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await self.PostAsync(
                $"/api/organization/me/documents/{submitted.Id}/replace",
                Form(Pdf("premature-replace"), "replacement.pdf", "application/pdf",
                    null, null, submitted.RowVersion))).StatusCode);

            var correction = await admin.PostAsJsonAsync(
                $"/api/organization/employees/{employee.Id}/documents/{submitted.Id}/verification",
                new { decision = "NeedsCorrection", reason = "Please upload a readable copy.", rowVersion = submitted.RowVersion });
            correction.EnsureSuccessStatusCode();
            var needsCorrection = (await correction.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            var replaceResponse = await self.PostAsync(
                $"/api/organization/me/documents/{submitted.Id}/replace",
                Form(Pdf("self-v2"), "pds-corrected.pdf", "application/pdf",
                    null, null, needsCorrection.RowVersion));
            replaceResponse.EnsureSuccessStatusCode();
            var resubmitted = (await replaceResponse.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
            Assert.Equal("Pending", resubmitted.VerificationStatus);
            Assert.Equal(2, resubmitted.VersionCount);
            Assert.Null(resubmitted.VerificationHistory.Last().Reason);
        }
        finally
        {
            try
            {
                if (Directory.Exists(storagePath)) Directory.Delete(storagePath, true);
            }
            catch
            {
                // Temp cleanup is best-effort on locked files.
            }
        }
    }
}

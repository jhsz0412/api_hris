using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Identity.Application.DTOs;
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
}

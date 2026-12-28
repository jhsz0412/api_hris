using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;
using Organization.Infrastructure.Storage;

namespace HrisSys.IntegrationTests;

public sealed class EmployeeDocumentTests : IDisposable
{
    private readonly string storagePath =
        Path.Combine(Path.GetTempPath(), "hris-docs-it-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(storagePath)) Directory.Delete(storagePath, true);
        }
        catch
        {
            // Test cleanup is best-effort on locked temp files.
        }
    }

    private sealed class FixedScopeResolver(EmployeeReadScope scope) : IEmployeeReadScopeResolver
    {
        public EmployeeReadScope Scope { get; set; } = scope;
        public EmployeeReadScope Resolve(string permission = "employees.read") => Scope;
    }

    private async Task<(OrganizationDbContext Db, EmployeeService Employees, EmployeeDocumentService Documents,
        EmployeeDocumentTypeService Types)> CreateAsync(IEmployeeReadScopeResolver? scopeResolver = null)
    {
        var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await OrganizationTestSeeder.SeedAsync(db);
        var repository = new OrganizationRepository(db);
        var documentRepository = new EmployeeDocumentRepository(db);
        var settings = new DocumentStorageSettings
        {
            StoragePath = storagePath,
            MaxFileSizeBytes = 1024 * 1024,
            MaxVersionsPerDocument = 2
        };
        var storage = new LocalFileStorage(settings, AppContext.BaseDirectory);
        return (db, new EmployeeService(repository, scopeResolver),
            new EmployeeDocumentService(repository, documentRepository, storage,
                new SignatureMalwareScanner(), settings, scopeResolver),
            new EmployeeDocumentTypeService(documentRepository));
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

    private static byte[] Pdf(string marker) =>
        System.Text.Encoding.ASCII.GetBytes($"%PDF-1.4\n% {marker}\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF\n");

    private static EmployeeDocumentFileInput File(byte[] content, string name, string contentType = "application/pdf") =>
        new(new MemoryStream(content, writable: false), name, contentType, content.Length);

    [Fact]
    public async Task DocumentTypesSeedAndSupportCrudValidation()
    {
        var (db, _, _, types) = await CreateAsync();
        await using var _ = db;

        var seeded = await types.ListAsync(default);
        Assert.Equal(10, seeded.Count);
        Assert.Contains(seeded, t => t.Code == "PDS" && t.IsRequired && t.Category == "PERSONAL");
        Assert.Contains(seeded, t => t.Code == "EMPLOYMENT-CONTRACT" && t.Category == "EMPLOYMENT");
        Assert.Contains(seeded, t => t.Code == "BIRTH-CERT" && t.Category == "GOVERNMENT");
        Assert.Contains(seeded, t => t.Code == "APPOINTMENT" && t.Category == "PERSONNEL-ACTIONS");
        Assert.Contains(seeded, t => t.Code == "OTHER");

        var created = await types.SaveAsync(null, new EmployeeDocumentTypeRequest
        {
            Code = "medical",
            Name = "Medical Record",
            Description = "Annual medical examination",
            SortOrder = 11
        }, default);
        Assert.Equal("MEDICAL", created.Code);
        Assert.True(created.IsActive);

        var configured = await types.SaveAsync(null, new EmployeeDocumentTypeRequest
        {
            Code = "MED-EXPIRING",
            Name = "Expiring Medical Record",
            Category = "MEDICAL",
            RequiresExpiration = true,
            ValidityPeriodDays = 365,
            MaxFileSizeBytes = 2 * 1024 * 1024,
            AllowedExtensions = ".pdf,.jpg",
            SortOrder = 13
        }, default);
        Assert.Equal("MEDICAL", configured.Category);
        Assert.True(configured.RequiresExpiration);
        Assert.Equal(365, configured.ValidityPeriodDays);
        Assert.Equal(2 * 1024 * 1024, configured.MaxFileSizeBytes);
        Assert.Equal(".pdf,.jpg", configured.AllowedExtensions);
        await Assert.ThrowsAsync<ArgumentException>(() => types.SaveAsync(null, new EmployeeDocumentTypeRequest
        {
            Code = "MED-DUP",
            Name = "Duplicate extensions",
            AllowedExtensions = ".pdf, .PDF"
        }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => types.SaveAsync(null, new EmployeeDocumentTypeRequest
        {
            Code = "MED-BAD-CATEGORY",
            Name = "Unsupported category",
            Category = "UNSUPPORTED"
        }, default));

        await Assert.ThrowsAsync<InvalidOperationException>(() => types.SaveAsync(null,
            new EmployeeDocumentTypeRequest { Code = "MEDICAL", Name = "Other Name" }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => types.SaveAsync(null,
            new EmployeeDocumentTypeRequest { Code = "MED-2", Name = " medical record " }, default));

        var updated = await types.SaveAsync(created.Id, new EmployeeDocumentTypeRequest
        {
            Code = "MEDICAL",
            Name = "Medical Record",
            Description = "Updated description",
            IsRequired = true,
            IsActive = true,
            SortOrder = 12,
            RowVersion = created.RowVersion
        }, default);
        Assert.Equal("Updated description", updated.Description);
        Assert.True(updated.IsRequired);

        var archived = await types.SetStatusAsync(created.Id,
            new EmployeeDocumentTypeStatusRequest(false, updated.RowVersion), default);
        Assert.False(archived.IsActive);

        await types.DeleteAsync(created.Id, default);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => types.GetAsync(created.Id, default));
    }

    [Fact]
    public async Task DocumentTypeUploadPolicyEnforcesExpirationExtensionAndSize()
    {
        var (db, employees, documents, types) = await CreateAsync();
        await using var _ = db;
        var employee = await employees.SaveAsync(null, Input("DOC-IT-POLICY"), default);
        var type = await types.SaveAsync(null, new EmployeeDocumentTypeRequest
        {
            Code = "POLICY",
            Name = "Policy Document",
            Category = "MEDICAL",
            RequiresExpiration = true,
            ValidityPeriodDays = 365,
            MaxFileSizeBytes = 1024 * 1024,
            AllowedExtensions = ".pdf",
            SortOrder = 11
        }, default);
        var actor = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(Pdf("missing-expiration"), "record.pdf"), type.Id, null, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(Pdf("unsupported-extension"), "record.jpg"), type.Id, today.AddDays(10), actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(new byte[1024 * 1024 + 1], "record.pdf"), type.Id, today.AddDays(10), actor, default));

        var uploaded = await documents.UploadAsync(employee.Id,
            File(Pdf("valid"), "record.pdf"), type.Id, null, actor, default, issueDate: today);
        Assert.Equal(today.AddDays(365), uploaded.ExpirationDate);
        Assert.Equal(today, uploaded.IssueDate);
        var storedFiles = Directory.GetFiles(storagePath, "*", SearchOption.AllDirectories).Length;
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(Pdf("valid"), "record.pdf"), type.Id, null, actor, default, issueDate: today));
        Assert.Equal(storedFiles, Directory.GetFiles(storagePath, "*", SearchOption.AllDirectories).Length);
        var intentionalCopy = await documents.UploadAsync(employee.Id,
            File(Pdf("valid"), "record.pdf"), type.Id, null, actor, default, issueDate: today,
            allowDuplicate: true);
        Assert.NotEqual(uploaded.Id, intentionalCopy.Id);
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UpdateMetadataAsync(employee.Id, uploaded.Id,
            new EmployeeDocumentUpdateRequest
            {
                DocumentTypeId = type.Id,
                IssueDate = today,
                ExpirationDate = today.AddDays(-1),
                RowVersion = uploaded.RowVersion
            }, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UpdateMetadataAsync(employee.Id, uploaded.Id,
            new EmployeeDocumentUpdateRequest
            {
                DocumentTypeId = type.Id,
                ExpirationDate = null,
                RowVersion = uploaded.RowVersion
            }, actor, default));
    }

    [Fact]
    public async Task DocumentsUploadReplaceArchiveUpdateDeleteAndAudit()
    {
        var (db, employees, documents, types) = await CreateAsync();
        await using var _ = db;
        var actor = Guid.NewGuid();
        var employee = await employees.SaveAsync(null, Input("DOC-IT-01"), default);

        var pds = OrganizationSeeder.PersonalDataSheetTypeId;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var uploaded = await documents.UploadAsync(employee.Id, File(Pdf("v1"), "  pds 2026.pdf "),
            pds, today.AddDays(10), actor, default);
        Assert.Equal("pds 2026.pdf", uploaded.OriginalFileName);
        Assert.Equal("PDS", uploaded.DocumentTypeCode);
        Assert.Equal("application/pdf", uploaded.ContentType);
        Assert.Equal(1, uploaded.VersionCount);
        Assert.Equal("Active", uploaded.Status);
        Assert.True(uploaded.IsExpiringSoon);
        Assert.False(uploaded.IsExpired);
        Assert.NotEmpty(Directory.GetFiles(storagePath, "*", SearchOption.AllDirectories));
        Assert.Equal(actor, uploaded.UploadedByUserId);

        var firstVersionId = uploaded.CurrentVersionId;
        var firstContent = await documents.GetContentAsync(employee.Id, uploaded.Id, firstVersionId, default);
        using (var reader = new StreamReader(firstContent.Content))
            Assert.Contains("% v1", await reader.ReadToEndAsync());

        // Replace updates the current version and keeps the previous version readable.
        var replaced = await documents.ReplaceAsync(employee.Id, uploaded.Id, File(Pdf("v2"), "pds v2.pdf"),
            today.AddDays(-1), uploaded.RowVersion, actor, default);
        Assert.Equal(2, replaced.VersionCount);
        Assert.Equal("pds v2.pdf", replaced.OriginalFileName);
        Assert.True(replaced.IsExpired);
        Assert.False(replaced.IsExpiringSoon);
        var versions = replaced.Versions.OrderByDescending(v => v.VersionNumber).ToArray();
        Assert.Equal(2, versions[0].VersionNumber);
        Assert.Equal(1, versions[1].VersionNumber);
        Assert.NotEqual(firstVersionId, replaced.CurrentVersionId);
        var oldContent = await documents.GetContentAsync(employee.Id, uploaded.Id, firstVersionId, default);
        using (var reader = new StreamReader(oldContent.Content))
            Assert.Contains("% v1", await reader.ReadToEndAsync());

        // The configured version limit is enforced.
        await Assert.ThrowsAsync<InvalidOperationException>(() => documents.ReplaceAsync(employee.Id, uploaded.Id,
            File(Pdf("v3"), "pds v3.pdf"), null, replaced.RowVersion, actor, default));

        // Validation rejects bad names, unsupported extensions, mismatched signatures and malware samples.
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(Pdf("bad"), "bad.exe"), pds, null, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(Pdf("mismatch"), "fake.png", "image/png"), pds, null, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(System.Text.Encoding.ASCII.GetBytes("MZ fake executable"), "fake.pdf"), pds, null, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File(Pdf("X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*"), "eicar.pdf"),
            pds, null, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.UploadAsync(employee.Id,
            File([], "empty.pdf"), pds, null, actor, default));

        // Stale row versions and invalid statuses are rejected.
        await Assert.ThrowsAsync<StaleRecordException>(() => documents.UpdateMetadataAsync(employee.Id, uploaded.Id,
            new EmployeeDocumentUpdateRequest
            {
                DocumentTypeId = OrganizationSeeder.EmploymentContractTypeId,
                ExpirationDate = null,
                RowVersion = [1, 2, 3]
            }, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => documents.SetStatusAsync(employee.Id, uploaded.Id,
            "Deleted", replaced.RowVersion, actor, default));

        var updated = await documents.UpdateMetadataAsync(employee.Id, uploaded.Id,
            new EmployeeDocumentUpdateRequest
            {
                DocumentTypeId = OrganizationSeeder.EmploymentContractTypeId,
                IssueDate = new DateOnly(2026, 1, 1),
                IssuingAuthority = " HR Office ",
                ExpirationDate = null,
                Remarks = " Reviewed ",
                RowVersion = replaced.RowVersion
            }, actor, default);
        Assert.Equal("Employment Contract", updated.DocumentTypeName);
        Assert.Equal(new DateOnly(2026, 1, 1), updated.IssueDate);
        Assert.Equal("HR Office", updated.IssuingAuthority);
        Assert.Equal("Reviewed", updated.Remarks);
        Assert.Null(updated.ExpirationDate);
        Assert.False(updated.IsExpired);

        var archived = await documents.SetStatusAsync(employee.Id, uploaded.Id, "Archived", updated.RowVersion,
            actor, default);
        Assert.Equal("Archived", archived.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => documents.ReplaceAsync(employee.Id, uploaded.Id,
            File(Pdf("v3"), "pds v3.pdf"), null, archived.RowVersion, actor, default));
        var restored = await documents.SetStatusAsync(employee.Id, uploaded.Id, "active", archived.RowVersion,
            actor, default);
        Assert.Equal("Active", restored.Status);

        // Linked document type cannot be deleted and the type count reports usage.
        await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteReferencedTypeAsync(types));

        // Employee scope applies to document reads and writes.
        var resolver = new FixedScopeResolver(EmployeeReadScope.Global);
        var (db2, employees2, scopedDocuments, _) = await CreateAsync(resolver);
        await using var __ = db2;
        var hidden = await employees2.SaveAsync(null, Input("DOC-IT-02"), default);
        resolver.Scope = EmployeeReadScope.None;
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scopedDocuments.ListAsync(hidden.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scopedDocuments.UploadAsync(hidden.Id,
            File(Pdf("hidden"), "hidden.pdf"), pds, null, actor, default));

        await documents.ArchiveAsync(employee.Id, uploaded.Id, restored.RowVersion, actor, default);
        var retained = await documents.GetAsync(employee.Id, uploaded.Id, default);
        Assert.Equal("Archived", retained.Status);
        Assert.Single(await documents.ListAsync(employee.Id, default));
        var retainedContent = await documents.GetContentAsync(employee.Id, uploaded.Id,
            restored.CurrentVersionId, default);
        await using (retainedContent.Content)
        using (var reader = new StreamReader(retainedContent.Content))
            Assert.Contains("% v2", await reader.ReadToEndAsync());
    }

    private static async Task DeleteReferencedTypeAsync(EmployeeDocumentTypeService types)
    {
        var type = (await types.ListAsync(default)).Single(t => t.Code == "EMPLOYMENT-CONTRACT");
        await types.DeleteAsync(type.Id, default);
    }
}

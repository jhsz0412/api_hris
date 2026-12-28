using System.Globalization;
using System.Security.Cryptography;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class EmployeeDocumentTypeService(IEmployeeDocumentRepository repository)
{
    public async Task<List<EmployeeDocumentTypeResponse>> ListAsync(CancellationToken ct)
    {
        var types = await repository.DocumentTypesAsync(ct);
        var counts = await repository.DocumentCountsByTypeAsync(ct);
        return types.OrderBy(t => t.SortOrder).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => Map(t, counts.GetValueOrDefault(t.Id))).ToList();
    }

    public async Task<EmployeeDocumentTypeResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var type = await repository.GetDocumentTypeEntityAsync(id, ct);
        var counts = await repository.DocumentCountsByTypeAsync(ct);
        return Map(type, counts.GetValueOrDefault(id));
    }

    public async Task<EmployeeDocumentTypeResponse> SaveAsync(Guid? id, EmployeeDocumentTypeRequest request,
        CancellationToken ct)
    {
        var saved = await repository.WriteDocumentTypeAsync(async () =>
        {
            var candidate = request.ToCandidate(id ?? Guid.NewGuid());
            candidate.Validate();
            await repository.ValidateRequirementScopeAsync(candidate, ct);
            EmployeeDocumentType? existing = null;
            if (id.HasValue)
            {
                existing = await repository.GetDocumentTypeEntityAsync(id.Value, ct);
                CheckVersion(existing.RowVersion, request.RowVersion);
            }
            if (await repository.DocumentTypeCodeExistsAsync(candidate.NormalizedCode, id, ct))
                throw new InvalidOperationException("A document type with this code already exists.");
            if (await repository.DocumentTypeNameExistsAsync(candidate.Name.ToUpperInvariant(), id, ct))
                throw new InvalidOperationException("A document type with this name already exists.");
            if (existing is null)
            {
                repository.AddDocumentType(candidate);
                return candidate;
            }
            existing.Code = candidate.Code;
            existing.Name = candidate.Name;
            existing.Description = candidate.Description;
            existing.Category = candidate.Category;
            existing.IsRequired = candidate.IsRequired;
            existing.AllowsEmployeeSelfService = candidate.AllowsEmployeeSelfService;
            existing.RequiredDepartmentId = candidate.RequiredDepartmentId;
            existing.RequiredPositionId = candidate.RequiredPositionId;
            existing.RequiredEmploymentTypeId = candidate.RequiredEmploymentTypeId;
            existing.RequiredEmploymentStatusId = candidate.RequiredEmploymentStatusId;
            existing.DueWithinDays = candidate.DueWithinDays;
            existing.GracePeriodDays = candidate.GracePeriodDays;
            existing.AllowsExemption = candidate.AllowsExemption;
            existing.RequiresExpiration = candidate.RequiresExpiration;
            existing.ExpirationReminderDays = candidate.ExpirationReminderDays;
            existing.ValidityPeriodDays = candidate.ValidityPeriodDays;
            existing.MaxFileSizeBytes = candidate.MaxFileSizeBytes;
            existing.AllowedExtensions = candidate.AllowedExtensions;
            existing.IsActive = candidate.IsActive;
            existing.SortOrder = candidate.SortOrder;
            existing.Validate();
            return existing;
        }, ct);
        var counts = await repository.DocumentCountsByTypeAsync(ct);
        return Map(saved, counts.GetValueOrDefault(saved.Id));
    }

    public async Task<EmployeeDocumentTypeResponse> SetStatusAsync(Guid id, EmployeeDocumentTypeStatusRequest request,
        CancellationToken ct)
    {
        var saved = await repository.WriteDocumentTypeAsync(async () =>
        {
            var type = await repository.GetDocumentTypeEntityAsync(id, ct);
            CheckVersion(type.RowVersion, request.RowVersion);
            type.IsActive = request.IsActive!.Value;
            type.Validate();
            return type;
        }, ct);
        var counts = await repository.DocumentCountsByTypeAsync(ct);
        return Map(saved, counts.GetValueOrDefault(saved.Id));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var type = await repository.GetDocumentTypeEntityAsync(id, ct);
        if (await repository.DocumentTypeReferencedAsync(id, ct))
            throw new InvalidOperationException("Document types referenced by employee documents cannot be deleted. Deactivate it instead.");
        await repository.DeleteDocumentTypeAsync(type, ct);
    }

    private static void CheckVersion(byte[] current, byte[]? expected)
    {
        if (expected is null || !current.SequenceEqual(expected)) throw new StaleRecordException();
    }

    internal static EmployeeDocumentTypeResponse Map(EmployeeDocumentType type, int documentCount) =>
        new(type.Id, type.Code, type.Name, type.Description, type.Category, type.IsRequired,
            type.AllowsEmployeeSelfService,
            type.RequiredDepartmentId, type.RequiredPositionId, type.RequiredEmploymentTypeId,
            type.RequiredEmploymentStatusId, type.DueWithinDays, type.GracePeriodDays, type.AllowsExemption,
            type.RequiresExpiration, type.ExpirationReminderDays,
            type.ValidityPeriodDays, type.MaxFileSizeBytes, type.AllowedExtensions, type.IsActive, type.SortOrder,
            documentCount, type.CreatedAtUtc, type.UpdatedAtUtc, type.RowVersion);
}

public sealed class EmployeeDocumentService(
    IOrganizationRepository organization,
    IEmployeeDocumentRepository documents,
    IFileStorage storage,
    IFileMalwareScanner scanner,
    DocumentStorageSettings settings,
    IEmployeeReadScopeResolver? scopeResolver = null)
{
    public const string DuplicateFileMessage =
        "An identical file already exists for this employee and document type. Confirm to add another copy.";

    private EmployeeReadScope ReadScope(string permission = "employees.documents.read") =>
        scopeResolver?.Resolve(permission) ?? EmployeeReadScope.Global;
    private Task<DateOnly> BusinessDateAsync(Guid employeeId, CancellationToken ct,
        string permission = "employees.read") =>
        organization.BusinessDateAsync(employeeId, ReadScope(permission), ct);

    public async Task<EmployeeDocumentResponse[]> ListSelfAsync(CancellationToken ct)
    {
        var employeeId = await LoadSelfEmployeeAsync("employees.documents.self.read", ct);
        await LoadVisibleEmployeeAsync(employeeId, ct, "employees.documents.self.read",
            "employees.documents.self.read");
        var today = await BusinessDateAsync(employeeId, ct, "employees.documents.self.read");
        var documentsForEmployee = await documents.ReadEmployeeDocumentsAsync(employeeId, ct);
        return documentsForEmployee.Where(document =>
                document.Status != EmployeeDocumentStatus.Archived &&
                document.DocumentType.AllowsEmployeeSelfService)
            .OrderByDescending(document => document.UploadedAtUtc)
            .ThenBy(document => document.OriginalFileName, StringComparer.OrdinalIgnoreCase)
            .Select(document => EmployeeDocumentResponse.From(document, today)).ToArray();
    }

    public async Task<EmployeeDocumentTypeResponse[]> ListSelfServiceTypesAsync(CancellationToken ct)
    {
        await LoadSelfEmployeeAsync("employees.documents.self.read", ct);
        var types = await documents.DocumentTypesAsync(ct);
        return types.Where(type => type.IsActive && type.AllowsEmployeeSelfService)
            .OrderBy(type => type.SortOrder).ThenBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
            .Select(type => EmployeeDocumentTypeService.Map(type, 0)).ToArray();
    }

    public async Task<EmployeeCompletenessResponse> GetSelfCompletenessAsync(CancellationToken ct)
    {
        var employeeId = await LoadSelfEmployeeAsync("employees.documents.self.read", ct);
        var scope = ReadScope("employees.documents.self.read");
        var completeness = await organization.EmployeeCompletenessReadAsync(
            employeeId, scope, EmployeeReadScope.None, scope, EmployeeReadScope.None, ct)
            ?? throw new KeyNotFoundException();
        var selfServiceTypeIds = (await documents.DocumentTypesAsync(ct))
            .Where(type => type.AllowsEmployeeSelfService)
            .Select(type => type.Id)
            .ToHashSet();
        var requirements = (completeness.DocumentRequirements ?? [])
            .Where(requirement => selfServiceTypeIds.Contains(requirement.DocumentTypeId))
            .ToArray();
        var sections = completeness.Sections.Where(section => section.Key != "documents").ToList();
        if (completeness.DocumentsAccess)
        {
            var missing = requirements
                .Where(item => item.Status is not ("Compliant" or "Expiring" or "Exempt"))
                .Select(item => $"{item.DocumentTypeName} ({item.Status})")
                .ToArray();
            sections.Add(new EmployeeCompletenessSectionResponse(
                "documents", "Supporting documents", missing.Length == 0,
                requirements.Length - missing.Length, requirements.Length, missing));
        }
        var required = sections.Sum(section => section.RequiredCount);
        var completed = sections.Sum(section => section.CompletedCount);
        var percentage = required == 0 ? 100 :
            (int)Math.Round(completed * 100.0 / required, MidpointRounding.AwayFromZero);
        return completeness with
        {
            Percentage = percentage,
            Sections = sections.ToArray(),
            DocumentRequirements = requirements
        };
    }

    public async Task<EmployeeDocumentResponse[]> ListAsync(Guid employeeId, CancellationToken ct,
        string readPermission = "employees.documents.read", bool selfService = false)
    {
        await LoadVisibleEmployeeAsync(employeeId, ct, readPermission, readPermission);
        var list = await documents.ReadEmployeeDocumentsAsync(employeeId, ct);
        var today = await BusinessDateAsync(employeeId, ct,
            selfService ? "employees.documents.self.read" : "employees.read");
        var includeVerificationReasons = !selfService && await HasVerificationAccessAsync(employeeId, ct);
        return list.Where(document => !selfService || document.Status != EmployeeDocumentStatus.Archived)
            .OrderByDescending(d => d.UploadedAtUtc)
            .ThenBy(d => d.OriginalFileName, StringComparer.OrdinalIgnoreCase)
            .Select(d => EmployeeDocumentResponse.From(d, today, includeVerificationReasons)).ToArray();
    }

    public async Task EnsureEmployeeDocumentAccessAsync(Guid employeeId, CancellationToken ct)
    {
        await LoadVisibleEmployeeAsync(employeeId, ct);
        await organization.RecordAccessAuditAsync("EmployeeDocumentSources", employeeId.ToString(),
            "Accessed", "Recruitment source documents", ct);
    }

    public async Task<EmployeeDocumentResponse> GetSelfAsync(Guid documentId, CancellationToken ct)
    {
        var employeeId = await LoadSelfEmployeeAsync("employees.documents.self.read", ct);
        return await GetAsync(employeeId, documentId, ct, "employees.documents.self.read", true);
    }

    public async Task<EmployeeDocumentResponse> GetAsync(Guid employeeId, Guid documentId, CancellationToken ct,
        string readPermission = "employees.documents.read", bool selfService = false)
    {
        await LoadVisibleEmployeeAsync(employeeId, ct, readPermission, readPermission);
        var document = await documents.ReadDocumentAsync(employeeId, documentId, ct)
            ?? throw new KeyNotFoundException();
        if (selfService && (document.Status == EmployeeDocumentStatus.Archived ||
                            !document.DocumentType.AllowsEmployeeSelfService))
            throw new KeyNotFoundException();
        var includeVerificationReasons = !selfService && await HasVerificationAccessAsync(employeeId, ct);
        return EmployeeDocumentResponse.From(document, await BusinessDateAsync(employeeId, ct,
                selfService ? "employees.documents.self.read" : "employees.read"),
            includeVerificationReasons);
    }

    public async Task<EmployeeDocumentResponse> UploadAsync(Guid employeeId, EmployeeDocumentFileInput file,
        Guid documentTypeId, DateOnly? expirationDate, Guid? actor, CancellationToken ct,
        DateOnly? issueDate = null, string? issuingAuthority = null, string? remarks = null,
        bool allowDuplicate = false, string writePermission = "employees.documents.manage",
        string readPermission = "employees.documents.read", bool selfService = false)
    {
        await LoadWritableEmployeeAsync(employeeId, ct, writePermission, readPermission);
        var actorId = RequireActor(actor);
        var type = await documents.GetDocumentTypeEntityAsync(documentTypeId, ct);
        if (!type.IsActive) throw new ArgumentException("Select an active document type.");
        if (selfService && !type.AllowsEmployeeSelfService)
            throw new UnauthorizedAccessException("This document type is not available for employee self-service.");
        ValidateDocumentMetadata(issueDate, issuingAuthority, remarks);
        expirationDate = ResolveExpiration(type, issueDate, expirationDate);
        ValidateExpirationRequirement(type, expirationDate);
        EmployeeDocumentRules.ValidateExpiration(expirationDate);
        var validated = await ReadAndValidateFileAsync(file, type, ct);
        var now = DateTime.UtcNow;
        var documentId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var storageKey = BuildStorageKey(employeeId, documentId, versionId, validated.Extension);
        await storage.SaveAsync(storageKey, new MemoryStream(validated.Content, writable: false), ct);
        try
        {
            await documents.WriteAsync(async () =>
            {
                if (!allowDuplicate && await documents.HasFileHashAsync(employeeId, type.Id,
                        validated.ContentSha256, null, ct))
                    throw new ArgumentException(DuplicateFileMessage);
                var document = new EmployeeDocument
                {
                    Id = documentId,
                    EmployeeId = employeeId,
                    DocumentTypeId = type.Id,
                    OriginalFileName = validated.FileName,
                    StorageKey = storageKey,
                    ContentType = validated.ContentType,
                    FileSize = validated.Content.Length,
                    UploadedByUserId = actorId,
                    UploadedAtUtc = now,
                    IssueDate = issueDate,
                    IssuingAuthority = issuingAuthority,
                    ExpirationDate = expirationDate,
                    Remarks = remarks,
                    Status = EmployeeDocumentStatus.Active
                };
                document.SubmitForVerification();
                document.Validate();
                var version = new EmployeeDocumentVersion
                {
                    Id = versionId,
                    DocumentId = documentId,
                    VersionNumber = 1,
                    OriginalFileName = validated.FileName,
                    StorageKey = storageKey,
                    ContentType = validated.ContentType,
                    FileSize = validated.Content.Length,
                    UploadedByUserId = actorId,
                    UploadedAtUtc = now,
                    ContentSha256 = validated.ContentSha256
                };
                version.Validate();
                var submitted = new EmployeeDocumentVerificationHistory
                {
                    DocumentId = documentId,
                    Status = EmployeeDocumentVerificationStatus.Pending,
                    Action = EmployeeDocumentVerificationAction.Submitted,
                    ActorUserId = actorId,
                    OccurredAtUtc = now
                };
                submitted.Validate();
                documents.AddDocument(document);
                documents.AddDocumentVersion(version);
                documents.AddVerificationHistory(submitted);
                return document;
            }, ct);
        }
        catch
        {
            await TryDeleteAsync(storageKey, ct);
            throw;
        }
        return await GetAsync(employeeId, documentId, ct, readPermission, selfService);
    }

    public async Task<EmployeeDocumentResponse> UploadSelfAsync(EmployeeDocumentFileInput file,
        Guid documentTypeId, DateOnly? expirationDate, Guid? actor, CancellationToken ct,
        DateOnly? issueDate = null, string? issuingAuthority = null, string? remarks = null,
        bool allowDuplicate = false)
    {
        var employeeId = await LoadSelfEmployeeAsync("employees.documents.self.manage", ct);
        return await UploadAsync(employeeId, file, documentTypeId, expirationDate, actor, ct,
            issueDate, issuingAuthority, remarks, allowDuplicate, "employees.documents.self.manage",
            "employees.documents.self.read", true);
    }

    public async Task<EmployeeDocumentResponse> ReplaceAsync(Guid employeeId, Guid documentId,
        EmployeeDocumentFileInput file, DateOnly? expirationDate, byte[]? rowVersion, Guid? actor,
        CancellationToken ct, DateOnly? issueDate = null, string? issuingAuthority = null, string? remarks = null,
        bool allowDuplicate = false, string writePermission = "employees.documents.manage",
        string readPermission = "employees.documents.read", bool selfService = false)
    {
        await LoadWritableEmployeeAsync(employeeId, ct, writePermission, readPermission);
        var actorId = RequireActor(actor);
        var existingDocument = await documents.ReadDocumentAsync(employeeId, documentId, ct)
            ?? throw new KeyNotFoundException();
        var type = await documents.GetDocumentTypeEntityAsync(existingDocument.DocumentTypeId, ct);
        var selfServiceDate = selfService
            ? await BusinessDateAsync(employeeId, ct, "employees.documents.self.read")
            : default;
        if (selfService && (!type.AllowsEmployeeSelfService ||
                !CanEmployeeReplace(existingDocument, type, selfServiceDate)))
            throw new UnauthorizedAccessException("Only submitted corrections or expired/expiring self-service documents can be replaced.");
        issueDate ??= existingDocument.IssueDate;
        issuingAuthority ??= existingDocument.IssuingAuthority;
        remarks ??= existingDocument.Remarks;
        ValidateDocumentMetadata(issueDate, issuingAuthority, remarks);
        expirationDate = ResolveExpiration(type, issueDate, expirationDate);
        ValidateExpirationRequirement(type, expirationDate);
        EmployeeDocumentRules.ValidateExpiration(expirationDate);
        var validated = await ReadAndValidateFileAsync(file, type, ct);
        var now = DateTime.UtcNow;
        var versionId = Guid.NewGuid();
        var storageKey = BuildStorageKey(employeeId, documentId, versionId, validated.Extension);
        await storage.SaveAsync(storageKey, new MemoryStream(validated.Content, writable: false), ct);
        try
        {
            await documents.WriteAsync(async () =>
            {
                var document = await documents.FindDocumentForUpdateAsync(employeeId, documentId, ct)
                    ?? throw new KeyNotFoundException();
                CheckVersion(document.RowVersion, rowVersion);
                if (document.Status == EmployeeDocumentStatus.Archived)
                    throw new InvalidOperationException("Archived documents cannot be replaced. Restore the document first.");
                if (selfService && (!type.AllowsEmployeeSelfService ||
                        !CanEmployeeReplace(document, type, selfServiceDate)))
                    throw new UnauthorizedAccessException("Only submitted corrections or expired/expiring self-service documents can be replaced.");
                if (document.Versions.Count >= settings.MaxVersionsPerDocument)
                    throw new InvalidOperationException("This document reached the maximum number of versions.");
                if (!allowDuplicate && await documents.HasFileHashAsync(employeeId, document.DocumentTypeId,
                        validated.ContentSha256, null, ct))
                    throw new ArgumentException(DuplicateFileMessage);
                var nextVersion = document.Versions.Count == 0 ? 1 : document.Versions.Max(v => v.VersionNumber) + 1;
                var version = new EmployeeDocumentVersion
                {
                    Id = versionId,
                    DocumentId = documentId,
                    VersionNumber = nextVersion,
                    OriginalFileName = validated.FileName,
                    StorageKey = storageKey,
                    ContentType = validated.ContentType,
                    FileSize = validated.Content.Length,
                    UploadedByUserId = actorId,
                    UploadedAtUtc = now,
                    ContentSha256 = validated.ContentSha256
                };
                version.Validate();
                document.Replace(validated.FileName, storageKey, validated.ContentType, validated.Content.Length,
                    expirationDate, actorId, now, issueDate, issuingAuthority, remarks);
                var resubmitted = new EmployeeDocumentVerificationHistory
                {
                    DocumentId = documentId,
                    Status = EmployeeDocumentVerificationStatus.Pending,
                    Action = EmployeeDocumentVerificationAction.Resubmitted,
                    ActorUserId = actorId,
                    OccurredAtUtc = now
                };
                resubmitted.Validate();
                documents.AddDocumentVersion(version);
                documents.AddVerificationHistory(resubmitted);
                return document;
            }, ct);
        }
        catch
        {
            await TryDeleteAsync(storageKey, ct);
            throw;
        }
        return await GetAsync(employeeId, documentId, ct, readPermission, selfService);
    }

    public async Task<EmployeeDocumentResponse> ReplaceSelfAsync(Guid documentId, EmployeeDocumentFileInput file,
        DateOnly? expirationDate, byte[]? rowVersion, Guid? actor, CancellationToken ct,
        DateOnly? issueDate = null, string? issuingAuthority = null, string? remarks = null,
        bool allowDuplicate = false)
    {
        var employeeId = await LoadSelfEmployeeAsync("employees.documents.self.manage", ct);
        return await ReplaceAsync(employeeId, documentId, file, expirationDate, rowVersion, actor, ct,
            issueDate, issuingAuthority, remarks, allowDuplicate, "employees.documents.self.manage",
            "employees.documents.self.read", true);
    }

    public async Task<EmployeeDocumentResponse> UpdateMetadataAsync(Guid employeeId, Guid documentId,
        EmployeeDocumentUpdateRequest request, Guid? actor, CancellationToken ct)
    {
        await LoadWritableEmployeeAsync(employeeId, ct);
        var actorId = RequireActor(actor);
        ValidateDocumentMetadata(request.IssueDate, request.IssuingAuthority, request.Remarks);
        await documents.WriteAsync(async () =>
        {
            var document = await documents.FindDocumentForUpdateAsync(employeeId, documentId, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(document.RowVersion, request.RowVersion);
            var type = await documents.GetDocumentTypeEntityAsync(request.DocumentTypeId, ct);
            if (request.DocumentTypeId != document.DocumentTypeId && !type.IsActive)
                throw new ArgumentException("Select an active document type.");
            var expirationDate = ResolveExpiration(type, request.IssueDate, request.ExpirationDate);
            ValidateExpirationRequirement(type, expirationDate);
            EmployeeDocumentRules.ValidateExpiration(expirationDate);
            ValidateFilePolicy(type, document.OriginalFileName, document.FileSize);
            document.UpdateMetadata(type.Id, expirationDate, actorId, DateTime.UtcNow,
                request.IssueDate, request.IssuingAuthority, request.Remarks);
            return document;
        }, ct);
        return await GetAsync(employeeId, documentId, ct);
    }

    public async Task<EmployeeDocumentResponse> SetStatusAsync(Guid employeeId, Guid documentId, string status,
        byte[]? rowVersion, Guid? actor, CancellationToken ct)
    {
        await LoadWritableEmployeeAsync(employeeId, ct);
        var actorId = RequireActor(actor);
        if (!Enum.TryParse<EmployeeDocumentStatus>(status?.Trim(), ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed) || int.TryParse(status, out _))
            throw new ArgumentException("Document status must be Active or Archived.");
        await documents.WriteAsync(async () =>
        {
            var document = await documents.FindDocumentForUpdateAsync(employeeId, documentId, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(document.RowVersion, rowVersion);
            document.SetStatus(parsed, actorId, DateTime.UtcNow);
            return document;
        }, ct);
        return await GetAsync(employeeId, documentId, ct);
    }

    public async Task<EmployeeDocumentResponse> ReviewAsync(Guid employeeId, Guid documentId,
        EmployeeDocumentVerificationRequest request, Guid? actor, CancellationToken ct)
    {
        if (!await organization.IsInScopeAsync(employeeId, ReadScope("employees.read"), ct))
            throw new KeyNotFoundException();
        await organization.GetScopedAsync(employeeId, ReadScope("employees.documents.verify"), ct);
        var actorId = RequireActor(actor);
        if (!Enum.TryParse<EmployeeDocumentVerificationStatus>(request.Decision?.Trim(), true, out var status) ||
            !Enum.IsDefined(status) || status == EmployeeDocumentVerificationStatus.Pending ||
            int.TryParse(request.Decision, out _))
            throw new ArgumentException("Decision must be Verified, Rejected or NeedsCorrection.");
        var action = status switch
        {
            EmployeeDocumentVerificationStatus.Verified => EmployeeDocumentVerificationAction.Verified,
            EmployeeDocumentVerificationStatus.Rejected => EmployeeDocumentVerificationAction.Rejected,
            EmployeeDocumentVerificationStatus.NeedsCorrection => EmployeeDocumentVerificationAction.CorrectionRequested,
            _ => throw new ArgumentException("Document verification decision is not valid.")
        };
        var history = new EmployeeDocumentVerificationHistory
        {
            DocumentId = documentId,
            Status = status,
            Action = action,
            Reason = request.Reason,
            ActorUserId = actorId,
            OccurredAtUtc = DateTime.UtcNow
        };
        history.Validate();
        await documents.WriteAsync(async () =>
        {
            var document = await documents.FindDocumentForUpdateAsync(employeeId, documentId, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(document.RowVersion, request.RowVersion);
            if (document.Status != EmployeeDocumentStatus.Active)
                throw new InvalidOperationException("Archived documents cannot be reviewed.");
            if (document.VerificationStatus != EmployeeDocumentVerificationStatus.Pending)
                throw new InvalidOperationException("Only pending documents can be reviewed.");
            if (document.UploadedByUserId == actorId || scopeResolver?.CallerEmployeeId == employeeId)
                throw new UnauthorizedAccessException("An employee or document uploader cannot verify their own submission.");
            document.SetVerificationStatus(status);
            documents.AddVerificationHistory(history);
            return document;
        }, ct);
        return await GetAsync(employeeId, documentId, ct);
    }

    public async Task<EmployeeDocumentRequirementExemptionResponse> CreateRequirementExemptionAsync(
        Guid employeeId, Guid documentTypeId, EmployeeDocumentRequirementExemptionRequest request,
        Guid? actor, CancellationToken ct)
    {
        if (!await organization.IsInScopeAsync(employeeId, ReadScope("employees.read"), ct))
            throw new KeyNotFoundException();
        var employee = await organization.GetScopedAsync(employeeId,
            ReadScope("employees.documents.requirements.manage"), ct);
        var actorId = RequireActor(actor);
        var type = await documents.GetDocumentTypeEntityAsync(documentTypeId, ct);
        if (!type.IsActive || !type.IsRequired || !type.AllowsExemption)
            throw new InvalidOperationException("This document requirement does not allow exemptions.");
        if (!RequirementApplies(type, employee))
            throw new InvalidOperationException("This document requirement does not apply to the employee.");
        var businessDate = await BusinessDateAsync(employeeId, ct);
        if (request.ExpiresOn.HasValue && request.ExpiresOn.Value < businessDate)
            throw new ArgumentException("Exemption expiration must be today or a future business date.");
        var exemption = new EmployeeDocumentRequirementExemption
        {
            EmployeeId = employeeId,
            DocumentTypeId = documentTypeId,
            Reason = request.Reason,
            ExpiresOn = request.ExpiresOn,
            CreatedByUserId = actorId,
            CreatedAtUtc = DateTime.UtcNow
        };
        exemption.Validate();
        var saved = await documents.WriteRequirementExemptionAsync(async () =>
        {
            var today = businessDate;
            var existing = await documents.ReadRequirementExemptionsAsync(employeeId, ct);
            if (existing.Any(x => x.DocumentTypeId == documentTypeId && x.IsActive &&
                    (!x.ExpiresOn.HasValue || x.ExpiresOn.Value >= today)))
                throw new InvalidOperationException("An active exemption already exists for this requirement.");
            documents.AddRequirementExemption(exemption);
            return exemption;
        }, ct);
        return MapExemption(saved, businessDate);
    }

    public async Task RevokeRequirementExemptionAsync(Guid employeeId, Guid exemptionId,
        byte[]? rowVersion, Guid? actor, CancellationToken ct)
    {
        if (!await organization.IsInScopeAsync(employeeId, ReadScope("employees.read"), ct))
            throw new KeyNotFoundException();
        await organization.GetScopedAsync(employeeId,
            ReadScope("employees.documents.requirements.manage"), ct);
        var actorId = RequireActor(actor);
        await documents.WriteRequirementExemptionAsync(async () =>
        {
            var exemption = await documents.FindRequirementExemptionForUpdateAsync(employeeId, exemptionId, ct)
                ?? throw new KeyNotFoundException();
            CheckVersion(exemption.RowVersion, rowVersion);
            exemption.Revoke(actorId, DateTime.UtcNow);
            return exemption;
        }, ct);
    }

    public async Task ArchiveAsync(Guid employeeId, Guid documentId, byte[]? rowVersion, Guid? actor,
        CancellationToken ct)
    {
        await SetStatusAsync(employeeId, documentId, EmployeeDocumentStatus.Archived.ToString(),
            rowVersion, actor, ct);
    }

    public async Task<EmployeeDocumentContent> GetSelfContentAsync(Guid documentId, Guid versionId,
        CancellationToken ct)
    {
        var employeeId = await LoadSelfEmployeeAsync("employees.documents.self.read", ct);
        return await GetContentAsync(employeeId, documentId, versionId, ct,
            "employees.documents.self.read", true);
    }

    public async Task<EmployeeDocumentContent> GetContentAsync(Guid employeeId, Guid documentId, Guid versionId,
        CancellationToken ct, string readPermission = "employees.documents.read", bool selfService = false)
    {
        await LoadVisibleEmployeeAsync(employeeId, ct, readPermission, readPermission);
        var document = await documents.ReadDocumentAsync(employeeId, documentId, ct)
            ?? throw new KeyNotFoundException();
        if (selfService && (document.Status == EmployeeDocumentStatus.Archived ||
                            !document.DocumentType.AllowsEmployeeSelfService))
            throw new KeyNotFoundException();
        var version = document.Versions.SingleOrDefault(v => v.Id == versionId)
            ?? throw new KeyNotFoundException();
        var stream = await storage.OpenReadAsync(version.StorageKey, ct)
            ?? throw new KeyNotFoundException();
        await organization.RecordAccessAuditAsync("EmployeeDocumentContent", $"{employeeId}/{documentId}/{versionId}",
            "Accessed", $"document:{documentId},version:{version.VersionNumber}", ct);
        return new EmployeeDocumentContent(stream, version.ContentType, version.OriginalFileName, version.FileSize);
    }

    private async Task LoadVisibleEmployeeAsync(Guid employeeId, CancellationToken ct,
        string employeeReadPermission = "employees.read", string documentReadPermission = "employees.documents.read")
    {
        if (!await organization.IsInScopeAsync(employeeId, ReadScope(employeeReadPermission), ct))
            throw new KeyNotFoundException();
        await organization.GetScopedAsync(employeeId, ReadScope(documentReadPermission), ct);
    }

    private Task<bool> HasVerificationAccessAsync(Guid employeeId, CancellationToken ct) =>
        organization.IsInScopeAsync(employeeId, ReadScope("employees.documents.verify"), ct);

    private async Task<Guid> LoadSelfEmployeeAsync(string permission, CancellationToken ct)
    {
        var employeeId = scopeResolver?.CallerEmployeeId
            ?? throw new UnauthorizedAccessException("The signed-in account is not linked to an employee.");
        if (!await organization.IsInScopeAsync(employeeId, ReadScope(permission), ct))
            throw new UnauthorizedAccessException("The signed-in employee is outside the selected company scope.");
        await organization.GetScopedAsync(employeeId, ReadScope(permission), ct);
        return employeeId;
    }

    private static bool CanEmployeeReplace(EmployeeDocument document, EmployeeDocumentType type, DateOnly today)
    {
        if (document.Status != EmployeeDocumentStatus.Active) return false;
        if (document.VerificationStatus is EmployeeDocumentVerificationStatus.Rejected or
            EmployeeDocumentVerificationStatus.NeedsCorrection) return true;
        return document.VerificationStatus == EmployeeDocumentVerificationStatus.Verified &&
               document.ExpirationDate.HasValue &&
               document.ExpirationDate.Value <= today.AddDays(type.ExpirationReminderDays);
    }

    private static bool RequirementApplies(EmployeeDocumentType type, Employee employee) =>
        (!type.RequiredDepartmentId.HasValue || type.RequiredDepartmentId.Value == employee.DepartmentId) &&
        (!type.RequiredPositionId.HasValue || type.RequiredPositionId.Value == employee.PositionId) &&
        (!type.RequiredEmploymentTypeId.HasValue || type.RequiredEmploymentTypeId.Value == employee.EmploymentTypeId) &&
        (!type.RequiredEmploymentStatusId.HasValue || type.RequiredEmploymentStatusId.Value == employee.EmploymentStatusId);

    private static EmployeeDocumentRequirementExemptionResponse MapExemption(
        EmployeeDocumentRequirementExemption exemption, DateOnly today) =>
        new(exemption.Id, exemption.EmployeeId, exemption.DocumentTypeId, exemption.Reason, exemption.ExpiresOn,
            !exemption.IsActive ? "Revoked" :
            exemption.ExpiresOn.HasValue && exemption.ExpiresOn.Value < today ? "Expired" : "Active",
            exemption.CreatedAtUtc, exemption.RowVersion);

    private async Task LoadWritableEmployeeAsync(Guid employeeId, CancellationToken ct,
        string writePermission = "employees.documents.manage", string employeeReadPermission = "employees.read")
    {
        if (!await organization.IsInScopeAsync(employeeId, ReadScope(employeeReadPermission), ct))
            throw new KeyNotFoundException();
        var employee = await organization.GetScopedAsync(employeeId, ReadScope(writePermission), ct);
        if (employee.IsArchived) throw new ArgumentException("Archived employee records are read-only.");
    }

    private async Task<ValidatedUpload> ReadAndValidateFileAsync(EmployeeDocumentFileInput file,
        EmployeeDocumentType documentType, CancellationToken ct)
    {
        if (file is null) throw new ArgumentException("Select a file to upload.");
        if (file.Length <= 0) throw new ArgumentException("Select a file to upload.");
        var maxSize = Math.Min(settings.MaxFileSizeBytes,
            documentType.MaxFileSizeBytes ?? settings.MaxFileSizeBytes);
        if (file.Length > maxSize)
            throw new ArgumentException(MaxSizeMessage(maxSize));
        var fileName = DocumentFileValidation.SanitizeFileName(file.FileName);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = await file.Content.ReadAsync(chunk.AsMemory(), ct)) > 0)
        {
            total += read;
            if (total > maxSize) throw new ArgumentException(MaxSizeMessage(maxSize));
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }
        if (total == 0) throw new ArgumentException("The selected file is empty.");
        var bytes = buffer.ToArray();
        var type = DocumentFileValidation.Detect(bytes, fileName);
        ValidateFilePolicy(documentType, fileName, bytes.LongLength);
        await using var scanStream = new MemoryStream(bytes, writable: false);
        var scan = await scanner.ScanAsync(scanStream, fileName, type.ContentType, ct);
        if (scan.Verdict != FileScanVerdict.Clean)
            throw new ArgumentException("The file failed the security scan and was not accepted.");
        return new ValidatedUpload(fileName, type.ContentType, type.Extension, bytes,
            Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static void ValidateExpirationRequirement(EmployeeDocumentType type, DateOnly? expirationDate)
    {
        if (type.RequiresExpiration && !expirationDate.HasValue)
            throw new ArgumentException("An expiration date is required for this document type.");
    }

    private static DateOnly? ResolveExpiration(EmployeeDocumentType type, DateOnly? issueDate,
        DateOnly? expirationDate)
    {
        if (expirationDate.HasValue || !issueDate.HasValue || !type.ValidityPeriodDays.HasValue)
            return expirationDate;
        try
        {
            return issueDate.Value.AddDays(type.ValidityPeriodDays.Value);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ArgumentException("The configured validity period produces an invalid expiration date.");
        }
    }

    private static void ValidateDocumentMetadata(DateOnly? issueDate, string? issuingAuthority, string? remarks)
    {
        if (issueDate.HasValue && issueDate.Value == default)
            throw new ArgumentException("Issue date is not valid.");
        if (issuingAuthority?.Trim().Length > 200)
            throw new ArgumentException("Issuing authority must be at most 200 characters.");
        if (remarks?.Trim().Length > 1000)
            throw new ArgumentException("Remarks must be at most 1000 characters.");
    }

    private static void ValidateFilePolicy(EmployeeDocumentType type, string fileName, long fileSize)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var allowed = type.AllowedExtensions.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (!allowed.Contains(extension, StringComparer.Ordinal))
            throw new ArgumentException($"The {type.Name} document type does not allow {extension} files.");
        if (type.MaxFileSizeBytes.HasValue && fileSize > type.MaxFileSizeBytes.Value)
        {
            var megabytes = type.MaxFileSizeBytes.Value / (1024d * 1024d);
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"This document type allows files up to {megabytes:0.##} MB."));
        }
    }

    private static string MaxSizeMessage(long maxFileSizeBytes)
    {
        var megabytes = Math.Max(0.01, maxFileSizeBytes / (1024d * 1024d));
        return string.Create(CultureInfo.InvariantCulture,
            $"File size must be at most {megabytes:0.##} MB.");
    }

    private async Task TryDeleteAsync(string storageKey, CancellationToken ct)
    {
        try
        {
            await storage.DeleteAsync(storageKey, ct);
        }
        catch
        {
            // The database write already failed or finished; a leftover private file is not exposed publicly.
        }
    }

    private static Guid RequireActor(Guid? actor) =>
        actor is Guid id && id != Guid.Empty ? id : throw new UnauthorizedAccessException();

    private static string BuildStorageKey(Guid employeeId, Guid documentId, Guid versionId, string extension) =>
        $"{employeeId:N}/{documentId:N}/{versionId:N}{extension}";

    private static void CheckVersion(byte[] current, byte[]? expected)
    {
        // Relational providers always return a generated rowversion; an empty current value only occurs
        // with non-relational test providers, where a missing form rowversion cannot be represented.
        if (expected is null)
        {
            if (current.Length == 0) return;
            throw new StaleRecordException();
        }
        if (!current.SequenceEqual(expected)) throw new StaleRecordException();
    }

    private sealed record ValidatedUpload(string FileName, string ContentType, string Extension, byte[] Content,
        string ContentSha256);
}

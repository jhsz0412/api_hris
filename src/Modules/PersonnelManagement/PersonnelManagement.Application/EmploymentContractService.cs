using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed class EmploymentContractService(
    IPersonnelAccess access,
    IEmploymentContractRepository contracts,
    IPersonnelReferenceRepository references,
    IPersonnelEmployeeDirectory employees,
    IContractFileStorage files, ContractSubmissionProcessor submissions,
    Approvals.Application.IApprovalConsumerService approvals)
{
    public async Task<EmploymentContractOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, write: false);
        var contractTypes = await references.ListContractTypesAsync(actor.CompanyId, ct);
        var employeeRecords = await employees.ListAsync(actor.CompanyId, includeArchived: false, ct);
        var assignments = await employees.AssignmentOptionsAsync(actor.CompanyId, ct);
        return new(
            employeeRecords.Select(employee =>
                new PersonnelEmployeeOption(employee.Id, employee.EmployeeNumber, employee.Name)).ToArray(),
            contractTypes.Where(type => type.IsActive)
                .Select(type => new EmploymentContractTypeOption(type.Id, type.Code, type.Name)).ToArray(), assignments.Departments, assignments.Positions);
    }

    public async Task<EmploymentContractResponse[]> ListAsync(CancellationToken ct, EmploymentContractFilter? filter = null)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, write: false);
        var items = await contracts.ListAsync(actor.CompanyId, ct);
        if (filter is not null)
        {
            if (filter.ExpiresFrom > filter.ExpiresTo) throw new ArgumentException("Expiration range is invalid.");
            if (filter.Status is not null && (!Enum.TryParse<EmploymentContractStatus>(filter.Status, true, out var parsed) || !Enum.IsDefined(parsed)))
                throw new ArgumentException("Contract status is invalid.");
            items = items.Where(x => (!filter.EmployeeId.HasValue || x.EmployeeId == filter.EmployeeId)
                && (filter.Status is null || x.Status.ToString().Equals(filter.Status, StringComparison.OrdinalIgnoreCase))
                && (!filter.ExpiresFrom.HasValue || x.EndDate >= filter.ExpiresFrom)
                && (!filter.ExpiresTo.HasValue || x.EndDate <= filter.ExpiresTo)).ToArray();
        }
        var employeeIds = items.Select(item => item.EmployeeId).Distinct().ToArray();
        var employeeMap = employeeIds.Length == 0
            ? new Dictionary<Guid, PersonnelEmployeeRecord>()
            : (await employees.FindAsync(actor.CompanyId, employeeIds, ct)).ToDictionary(employee => employee.Id);
        var typeMap = (await references.ListContractTypesAsync(actor.CompanyId, ct))
            .ToDictionary(type => type.Id);
        return items.Select(item => Describe(item, employeeMap.GetValueOrDefault(item.EmployeeId),
            typeMap.GetValueOrDefault(item.ContractTypeId))).ToArray();
    }

    public async Task<EmploymentContractResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, write: false);
        var item = await contracts.GetAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Employment contract not found.");
        var employee = (await employees.FindAsync(actor.CompanyId, [item.EmployeeId], ct)).SingleOrDefault();
        var contractType = await references.GetContractTypeAsync(actor.CompanyId, item.ContractTypeId, track: false, ct);
        return Describe(item, employee, contractType);
    }

    public async Task<EmploymentContractResponse> SaveAsync(Guid? id, EmploymentContractInput input,
        CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var saved = await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            EmploymentContract? existing = null;
            if (id is Guid key)
            {
                existing = await contracts.GetAsync(actor.CompanyId, key, track: true, ct)
                    ?? throw new KeyNotFoundException("Employment contract not found.");
                existing.EnsureDraft();
                PersonnelReferenceValidation.CheckVersion(existing.RowVersion, input.RowVersion);
            }

            var employee = (await employees.FindAsync(actor.CompanyId, [input.EmployeeId], ct)).SingleOrDefault();
            if (employee is null || employee.IsArchived)
                throw new ArgumentException("Select an active employee in the selected company.");
            var contractType = await references.GetContractTypeAsync(actor.CompanyId, input.ContractTypeId,
                track: false, ct)
                ?? throw new ArgumentException("Select a contract type from the selected company.");
            if (!contractType.IsActive)
                throw new ArgumentException("Inactive contract types cannot be used.");

            await employees.ValidateAssignmentAsync(actor.CompanyId, input.DepartmentId, input.PositionId, ct);
            if (!Enum.IsDefined(input.Kind)) throw new ArgumentException("Invalid contract kind.");
            if ((input.Kind == EmploymentContractKind.New) != (input.PreviousContractId is null))
                throw new ArgumentException("Renewals and amendments require a previous contract; new contracts cannot reference one.");
            if (input.SignedDate is not null) throw new ArgumentException("Use signature confirmation after approval.");
            if (input.PreviousContractId is Guid previousId)
            {
                var previous = await contracts.GetAsync(actor.CompanyId, previousId, false, ct);
                if (previous is null || previous.EmployeeId != input.EmployeeId || previous.Id == id || previous.StartDate >= input.StartDate ||
                    previous.Status is not (EmploymentContractStatus.Active or EmploymentContractStatus.Signed or EmploymentContractStatus.Expired))
                    throw new ArgumentException("Previous contract must belong to this employment and start before this contract.");
            }
            var item = existing ?? new EmploymentContract { CompanyId = actor.CompanyId };
            item.Kind = input.Kind;
            item.DepartmentId = input.DepartmentId;
            item.PositionId = input.PositionId;
            item.JobTitle = input.JobTitle;
            item.Terms = input.Terms;
            item.Remarks = input.Remarks;
            item.PreviousContractId = input.PreviousContractId;
            item.IsPrimary = input.IsPrimary;
            item.ApplyDraft(input.ContractNumber, input.EmployeeId, input.ContractTypeId, input.StartDate,
                input.EndDate, input.ProbationStartDate, input.ProbationEndDate, input.Notes);
            if (await contracts.ContractNumberExistsAsync(actor.CompanyId, item.NormalizedContractNumber, id, ct))
                throw new InvalidOperationException("An employment contract with this contract number already exists.");
            var companyContracts = await contracts.ListAsync(actor.CompanyId, ct);
            if (companyContracts.Any(other => other.PreviousContractId == item.Id &&
                (other.EmployeeId != item.EmployeeId || other.StartDate <= item.StartDate)))
                throw new ArgumentException("The employment and start date must remain compatible with successor contracts.");
            if (item.IsPrimary && companyContracts.Any(other =>
                other.Id != item.Id && other.EmployeeId == item.EmployeeId && other.IsPrimary &&
                other.Status != EmploymentContractStatus.Cancelled && other.Status != EmploymentContractStatus.Rejected &&
                other.StartDate <= (item.EndDate ?? DateOnly.MaxValue) && item.StartDate <= (other.EndDate ?? DateOnly.MaxValue) &&
                !(item.PreviousContractId == other.Id && item.Kind != EmploymentContractKind.New)))
                throw new InvalidOperationException("Primary contract periods cannot overlap for the same employment.");
            if (existing is null) contracts.Add(item);
            else item.Revise();
            return item;
        }, ct);
        var savedEmployee = (await employees.FindAsync(actor.CompanyId, [saved.EmployeeId], ct)).SingleOrDefault();
        var savedType = await references.GetContractTypeAsync(actor.CompanyId, saved.ContractTypeId, track: false, ct);
        return Describe(saved, savedEmployee, savedType);
    }

    public async Task DeleteAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, write: true);
        await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            var item = await contracts.GetAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Employment contract not found.");
            item.EnsureDraft();
            PersonnelReferenceValidation.CheckVersion(item.RowVersion, rowVersion);
            item.Cancel();
            return true;
        }, ct);
    }

    public async Task<EmploymentContractResponse> SubmitAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, true);
        var row = await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            var current = await contracts.GetAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            current.EnsureDraft();
            PersonnelReferenceValidation.CheckVersion(current.RowVersion, rowVersion);
            if (current.Kind != EmploymentContractKind.New)
            {
                var previous = await contracts.GetAsync(actor.CompanyId, current.PreviousContractId!.Value, false, ct);
                if (previous?.EmployeeId != current.EmployeeId || previous.Status is not (EmploymentContractStatus.Active or EmploymentContractStatus.Signed or EmploymentContractStatus.Expired))
                    throw new InvalidOperationException("Previous contract is no longer eligible.");
            }
            current.Submit(Guid.NewGuid(), actor.UserId);
            return current;
        }, ct);
        try { await submissions.ProcessAsync(actor.CompanyId, id, ct); }
        catch (Approvals.Application.ApprovalSubmissionRejectedException) { throw; }
        catch (Exception) when (!ct.IsCancellationRequested) { /* Durable intent is retried by recovery. */ }
        return await GetAsync(id, ct);
    }

    public async Task<Approvals.Application.ApprovalConsumerStatus?> ApprovalAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, false);
        var row = await contracts.GetAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        if (row.SubmissionKey is not Guid key) return null;
        return await approvals.GetStatusAsync(new(actor.CompanyId, ContractApprovalSource.Code, id, row.EmployeeId, key, key), ct);
    }

    public async Task<EmploymentContractResponse> ConfirmSignatureAsync(Guid id, ContractSignatureInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, true);
        await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            var row = await contracts.GetAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            PersonnelReferenceValidation.CheckVersion(row.RowVersion, input.RowVersion);
            _ = await contracts.AttachmentAsync(actor.CompanyId, id, input.SignedAttachmentId, false, ct)
                ?? throw new ArgumentException("Select an uploaded signed contract document.");
            row.ConfirmSignature(input.SignedDate, actor.UserId, input.SignedAttachmentId);
            return true;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<EmploymentContractResponse> TerminateAsync(Guid id, ContractTerminationInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, true);
        await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            var row = await contracts.GetAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            PersonnelReferenceValidation.CheckVersion(row.RowVersion, input.RowVersion);
            if (input.TerminationDate > await contracts.TodayAsync(actor.CompanyId, ct))
                throw new ArgumentException("Future termination dates are not supported.");
            row.Terminate(input.TerminationDate, input.Reason);
            return true;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<EmploymentContractResponse[]> ExpiringAsync(int withinDays, CancellationToken ct)
    {
        if (withinDays is < 0 or > 3650) throw new ArgumentException("Expiration window must be between 0 and 3650 days.");
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, false);
        var today = await contracts.TodayAsync(actor.CompanyId, ct);
        return (await ListAsync(ct)).Where(x => x.Status == nameof(EmploymentContractStatus.Active) &&
            x.EndDate >= today && x.EndDate <= today.AddDays(withinDays)).ToArray();
    }

    public async Task ProcessEffectiveDatesAsync(Guid companyId, CancellationToken ct)
    {
        var today = await contracts.TodayAsync(companyId, ct);
        await contracts.WriteAsync(companyId, PersonnelWriteResources.Contracts, async () =>
        {
            var rows = await contracts.ListAsync(companyId, ct);
            var activatedThisRun = new HashSet<Guid>();
            foreach (var row in rows.Where(x => x.Status == EmploymentContractStatus.Signed && x.EndDate < today))
            {
                var current = await contracts.GetAsync(companyId, row.Id, true, ct);
                current!.Expire(today);
            }
            foreach (var row in rows.Where(x => x.Status == EmploymentContractStatus.Active && x.EndDate < today))
            {
                var current = await contracts.GetAsync(companyId, row.Id, true, ct);
                current!.Expire(today);
            }
            foreach (var row in rows.Where(x => x.Status == EmploymentContractStatus.Signed && x.StartDate <= today &&
                         (!x.EndDate.HasValue || x.EndDate >= today))
                         .OrderBy(x => x.StartDate))
            {
                EmploymentContract? previous = null;
                if (row.PreviousContractId is Guid previousId)
                {
                    previous = await contracts.GetAsync(companyId, previousId, true, ct);
                    if (previous?.EmployeeId != row.EmployeeId || previous.Status is not (EmploymentContractStatus.Active or EmploymentContractStatus.Expired))
                        continue;
                }
                if (rows.Any(x => x.Id != row.Id && x.Id != row.PreviousContractId && x.EmployeeId == row.EmployeeId &&
                    x.IsPrimary && row.IsPrimary && x.Status == EmploymentContractStatus.Active) ||
                    row.IsPrimary && rows.Any(x => activatedThisRun.Contains(x.Id) && x.EmployeeId == row.EmployeeId && x.IsPrimary)) continue;
                var current = await contracts.GetAsync(companyId, row.Id, true, ct);
                current!.Activate(today);
                activatedThisRun.Add(row.Id);
                if (previous?.Status == EmploymentContractStatus.Active) previous.Supersede(row.Id);
            }
            return true;
        }, ct);
    }

    public async Task<ContractVersionResponse[]> VersionsAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, false);
        _ = await contracts.GetAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        return (await contracts.VersionsAsync(actor.CompanyId, id, ct))
            .Select(x => new ContractVersionResponse(x.Id, x.Version, x.SnapshotJson, x.RecordedAtUtc)).ToArray();
    }

    public async Task<ContractAttachmentResponse[]> AttachmentsAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, false);
        _ = await contracts.GetAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        return (await contracts.AttachmentsAsync(actor.CompanyId, id, ct)).Select(DescribeAttachment).ToArray();
    }

    public async Task<ContractAttachmentResponse> UploadAsync(Guid id, ContractUpload file, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, true);
        var contract = await contracts.GetAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        if (contract.Status is not (EmploymentContractStatus.Draft or EmploymentContractStatus.Approved))
            throw new InvalidOperationException("Documents can be uploaded while drafting or after approval before signing.");
        PersonnelReferenceValidation.CheckVersion(contract.RowVersion, rowVersion);
        var stored = await files.SaveAsync(actor.CompanyId, id, file, ct);
        try
        {
            return await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
            {
                var current = await contracts.GetAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
                if (current.Status is not (EmploymentContractStatus.Draft or EmploymentContractStatus.Approved))
                    throw new InvalidOperationException("Contract no longer accepts documents.");
                PersonnelReferenceValidation.CheckVersion(current.RowVersion, rowVersion);
                if (current.IsDraft) current.Revise(); else current.RecordSignedDocumentUpload();
                var attachment = new EmploymentContractAttachment
                {
                    CompanyId = actor.CompanyId, ContractId = id, FileName = stored.FileName,
                    StorageKey = stored.StorageKey, ContentType = stored.ContentType, FileSize = stored.FileSize,
                    UploadedByUserId = actor.UserId
                };
                contracts.AddAttachment(attachment);
                return DescribeAttachment(attachment);
            }, ct);
        }
        catch
        {
            // Failed DB writes must not publish the staged file. Cleanup is independent of request cancellation.
            try { await files.DeleteAsync(stored.StorageKey, CancellationToken.None); } catch { }
            throw;
        }
    }

    public async Task<(Stream Content, ContractAttachmentResponse Attachment)> DownloadAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, false);
        _ = await contracts.GetAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        var attachment = await contracts.AttachmentAsync(actor.CompanyId, id, attachmentId, false, ct) ?? throw new KeyNotFoundException();
        var stream = await files.OpenAsync(attachment.StorageKey, ct) ?? throw new KeyNotFoundException();
        return (stream, DescribeAttachment(attachment));
    }

    public async Task RemoveAttachmentAsync(Guid id, Guid attachmentId, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, true);
        await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            var contract = await contracts.GetAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            contract.EnsureDraft();
            PersonnelReferenceValidation.CheckVersion(contract.RowVersion, rowVersion);
            var attachment = await contracts.AttachmentAsync(actor.CompanyId, id, attachmentId, true, ct) ?? throw new KeyNotFoundException();
            attachment.IsRemoved = true;
            contract.Revise();
            return true;
        }, ct);
        // Retain private bytes for historical retention; removed attachments are never downloadable through this API.
    }

    private static ContractAttachmentResponse DescribeAttachment(EmploymentContractAttachment x) =>
        new(x.Id, x.FileName, x.ContentType, x.FileSize, x.UploadedAtUtc);

    private static EmploymentContractResponse Describe(EmploymentContract contract,
        PersonnelEmployeeRecord? employee, ContractType? type) =>
        new(contract.Id, contract.ContractNumber, contract.EmployeeId, employee?.Name ?? string.Empty,
            employee?.EmployeeNumber ?? string.Empty, contract.ContractTypeId, type?.Name ?? string.Empty,
            type?.Code ?? string.Empty, contract.StartDate, contract.EndDate, contract.ProbationStartDate,
            contract.ProbationEndDate, contract.Notes, contract.Status.ToString(), contract.CreatedAtUtc,
            contract.UpdatedAtUtc, contract.RowVersion, contract.SignedDate, contract.DepartmentId,
            contract.PositionId, contract.JobTitle, contract.Terms, contract.Remarks, contract.PreviousContractId,
            contract.IsPrimary, contract.Version, contract.Kind.ToString(), contract.ApprovalRequestId,
            contract.SignedByUserId, contract.SignedAttachmentId, contract.ActivatedDate,
            contract.TerminationDate, contract.TerminationReason, contract.SupersededByContractId,
            employee?.EmploymentStatusName);
}

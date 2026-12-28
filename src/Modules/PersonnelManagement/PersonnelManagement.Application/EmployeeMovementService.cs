using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed class EmployeeMovementService(
    IPersonnelAccess access,
    IEmployeeMovementRepository movements,
    IPersonnelReferenceRepository references,
    IPersonnelMovementDirectory directory,
    IContractFileStorage files,
    MovementSubmissionProcessor submissions,
    Approvals.Application.IApprovalConsumerService approvals,
    IPersonnelMovementExecutor executor)
{
    public async Task<EmployeeMovementOptions> OptionsAsync(Guid? targetCompanyId, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsRead, write: false);
        var destinationCompanyId = targetCompanyId ?? actor.CompanyId;
        if (destinationCompanyId != actor.CompanyId)
            access.RequireTargetCompany(destinationCompanyId, PersonnelManagementPermissions.MovementsRead, write: false);

        var employees = await directory.ListMovementEmployeesAsync(actor.CompanyId, includeArchived: false, ct);
        var movementTypes = (await references.ListMovementTypesAsync(actor.CompanyId, ct))
            .Where(type => type.IsActive)
            .Select(type => new EmployeeMovementTypeOption(type.Id, type.Code, type.Name))
            .ToArray();

        var authorizedIds = access.AuthorizedCompanyIds(PersonnelManagementPermissions.MovementsRead, write: false)
            .Concat([actor.CompanyId])
            .Distinct()
            .ToArray();
        var companies = await directory.ListCompaniesAsync(authorizedIds, ct);
        var targets = await directory.TargetOptionsAsync(destinationCompanyId, ct);

        return new(employees, movementTypes, companies, destinationCompanyId,
            targets.Departments, targets.Positions, targets.EmploymentTypes,
            targets.EmploymentStatuses, targets.WorkLocations, targets.Supervisors);
    }

    public async Task<EmployeeMovementResponse[]> ListAsync(CancellationToken ct, EmployeeMovementFilter? filter = null)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsRead, write: false);
        var items = await movements.ListAsync(actor.CompanyId, ct);
        if (filter is not null)
        {
            if (filter.EffectiveFrom > filter.EffectiveTo)
                throw new ArgumentException("Effective date range is invalid.");
            if (filter.Status is not null &&
                (!Enum.TryParse<EmployeeMovementStatus>(filter.Status, true, out var parsed) || !Enum.IsDefined(parsed)))
                throw new ArgumentException("Movement status is invalid.");
            items = items.Where(x =>
                (!filter.EmployeeId.HasValue || x.EmployeeId == filter.EmployeeId) &&
                (!filter.MovementTypeId.HasValue || x.MovementTypeId == filter.MovementTypeId) &&
                (filter.Status is null || x.Status.ToString().Equals(filter.Status, StringComparison.OrdinalIgnoreCase)) &&
                (!filter.TargetCompanyId.HasValue || x.TargetCompanyId == filter.TargetCompanyId) &&
                (!filter.EffectiveFrom.HasValue || x.EffectiveDate >= filter.EffectiveFrom) &&
                (!filter.EffectiveTo.HasValue || x.EffectiveDate <= filter.EffectiveTo)).ToArray();
        }

        if (items.Length == 0) return [];
        var employeeIds = items.Select(x => x.EmployeeId).Distinct().ToArray();
        var employeeList = await directory.ListMovementEmployeesAsync(actor.CompanyId, includeArchived: true, ct);
        var employeeMap = employeeList.Where(e => employeeIds.Contains(e.Id)).ToDictionary(e => e.Id);
        var typeMap = (await references.ListMovementTypesAsync(actor.CompanyId, ct)).ToDictionary(t => t.Id);
        var companyIds = items.SelectMany(x => new[] { x.CompanyId, x.TargetCompanyId }).Distinct().ToArray();
        var companyMap = (await directory.ListCompaniesAsync(companyIds, ct)).ToDictionary(c => c.Id, c => c.Name);

        return items.Select(item => Describe(item,
            employeeMap.GetValueOrDefault(item.EmployeeId),
            typeMap.GetValueOrDefault(item.MovementTypeId),
            companyMap.GetValueOrDefault(item.CompanyId) ?? string.Empty,
            companyMap.GetValueOrDefault(item.TargetCompanyId) ?? string.Empty)).ToArray();
    }

    public async Task<EmployeeMovementResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsRead, write: false);
        var item = await movements.GetAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Employee movement not found.");
        var employee = await directory.FindMovementEmployeeAsync(actor.CompanyId, item.EmployeeId, ct);
        var movementType = await references.GetMovementTypeAsync(actor.CompanyId, item.MovementTypeId, track: false, ct);
        var companyMap = (await directory.ListCompaniesAsync(
            new[] { item.CompanyId, item.TargetCompanyId }.Distinct().ToArray(), ct))
            .ToDictionary(c => c.Id, c => c.Name);
        return Describe(item, employee, movementType,
            companyMap.GetValueOrDefault(item.CompanyId) ?? string.Empty,
            companyMap.GetValueOrDefault(item.TargetCompanyId) ?? string.Empty);
    }

    public async Task<EmployeeMovementResponse> SaveAsync(Guid? id, EmployeeMovementInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsManage, write: true);
        ArgumentNullException.ThrowIfNull(input);

        var targetCompanyId = input.TargetCompanyId ?? actor.CompanyId;
        if (targetCompanyId != actor.CompanyId)
            access.RequireTargetCompany(targetCompanyId, PersonnelManagementPermissions.MovementsManage, write: true);

        var saved = await movements.WriteAsync(actor.CompanyId, PersonnelWriteResources.Movements, async () =>
        {
            EmployeeMovement? existing = null;
            if (id is Guid key)
            {
                existing = await movements.GetAsync(actor.CompanyId, key, track: true, ct)
                    ?? throw new KeyNotFoundException("Employee movement not found.");
                existing.EnsureDraft();
                PersonnelReferenceValidation.CheckVersion(existing.RowVersion, input.RowVersion);
            }

            var employee = await directory.FindMovementEmployeeAsync(actor.CompanyId, input.EmployeeId, ct);
            if (employee is null || employee.IsArchived)
                throw new ArgumentException("Select an active employee in the selected company.");

            var movementType = await references.GetMovementTypeAsync(actor.CompanyId, input.MovementTypeId, track: false, ct)
                ?? throw new ArgumentException("Select a movement type from the selected company.");
            if (!movementType.IsActive)
                throw new ArgumentException("Inactive movement types cannot be used.");

            if (targetCompanyId == actor.CompanyId && input.TargetReportsToEmployeeId == input.EmployeeId)
                throw new ArgumentException("An employee cannot supervise themselves.");

            if (input.TargetRegularizationDate.HasValue && input.TargetRegularizationDate.Value < employee.CurrentEmploymentStartDate)
                throw new ArgumentException("Regularization date cannot precede current employment start date.");

            var resolved = await directory.ValidateAndResolveTargetsAsync(
                targetCompanyId,
                input.TargetDepartmentId,
                input.TargetPositionId,
                input.TargetEmploymentTypeId,
                input.TargetEmploymentStatusId,
                input.TargetReportsToEmployeeId,
                input.TargetWorkLocationId,
                ct);

            ValidateMovementTypeRules(movementType.Code, actor.CompanyId, targetCompanyId, employee, input);

            var changes = BuildChanges(actor.CompanyId, targetCompanyId, employee, input, resolved);
            if (changes.Count == 0)
                throw new ArgumentException("Specify at least one proposed employment change.");

            var item = existing ?? new EmployeeMovement { CompanyId = actor.CompanyId };
            item.ApplyDraft(input.MovementNumber, employee.Id, employee.PersonId, movementType.Id,
                targetCompanyId, input.EffectiveDate, input.EndDate, input.Reason, input.Remarks);

            if (await movements.MovementNumberExistsAsync(actor.CompanyId, item.NormalizedMovementNumber, id, ct))
                throw new InvalidOperationException("An employee movement with this movement number already exists.");

            var companyMovements = await movements.ListAsync(actor.CompanyId, ct);
            var concurrentTypeId = (await references.ListMovementTypesAsync(actor.CompanyId, ct))
                .FirstOrDefault(t => t.Code.Equals("CONCURRENT-ASSIGNMENT", StringComparison.OrdinalIgnoreCase))?.Id;
            if (HasConflictingMovement(companyMovements, item, movementType.Code, concurrentTypeId))
                throw new InvalidOperationException("An active or pending employee movement conflicts with this effective period.");

            if (existing is not null && item.Changes.Count > 0)
                movements.RemoveChanges(item.Changes.ToArray());
            foreach (var change in changes)
            {
                change.MovementId = item.Id;
                item.Changes.Add(change);
            }

            if (existing is null) movements.Add(item);
            else item.Revise();
            return item;
        }, ct);

        return await GetAsync(saved.Id, ct);
    }

    public async Task CancelAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsManage, write: true);
        await movements.WriteAsync(actor.CompanyId, PersonnelWriteResources.Movements, async () =>
        {
            var item = await movements.GetAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Employee movement not found.");
            PersonnelReferenceValidation.CheckVersion(item.RowVersion, rowVersion);
            item.Cancel();
            return true;
        }, ct);
    }

    public async Task<EmployeeMovementResponse> SubmitAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsManage, write: true);
        var row = await movements.WriteAsync(actor.CompanyId, PersonnelWriteResources.Movements, async () =>
        {
            var current = await movements.GetAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Employee movement not found.");
            current.EnsureDraft();
            PersonnelReferenceValidation.CheckVersion(current.RowVersion, rowVersion);
            if (current.IsCrossCompany)
                access.RequireTargetCompany(current.TargetCompanyId, PersonnelManagementPermissions.MovementsManage, write: true);

            var employee = await directory.FindMovementEmployeeAsync(actor.CompanyId, current.EmployeeId, ct);
            if (employee is null || employee.IsArchived)
                throw new InvalidOperationException("Employee is no longer active in the source company.");

            var movementType = await references.GetMovementTypeAsync(actor.CompanyId, current.MovementTypeId, track: false, ct)
                ?? throw new InvalidOperationException("Movement type no longer exists.");
            var companyMovements = await movements.ListAsync(actor.CompanyId, ct);
            var concurrentTypeId = (await references.ListMovementTypesAsync(actor.CompanyId, ct))
                .FirstOrDefault(t => t.Code.Equals("CONCURRENT-ASSIGNMENT", StringComparison.OrdinalIgnoreCase))?.Id;
            if (HasConflictingMovement(companyMovements, current, movementType.Code, concurrentTypeId))
                throw new InvalidOperationException("An active or pending employee movement conflicts with this effective period.");

            current.Submit(Guid.NewGuid(), actor.UserId);
            return current;
        }, ct);

        try { await submissions.ProcessAsync(actor.CompanyId, row.Id, ct); }
        catch (Approvals.Application.ApprovalSubmissionRejectedException) { throw; }
        catch (Exception) when (!ct.IsCancellationRequested) { /* Durable intent is retried by recovery. */ }
        return await GetAsync(id, ct);
    }

    public async Task<Approvals.Application.ApprovalConsumerStatus?> ApprovalAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsRead, write: false);
        var row = await movements.GetAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Employee movement not found.");
        if (row.SubmissionKey is not Guid key) return null;
        return await approvals.GetStatusAsync(new(actor.CompanyId, MovementApprovalSource.Code, id, row.EmployeeId, key, key), ct);
    }

    public async Task<EmployeeMovementResponse> RetryExecutionAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsManage, write: true);
        await movements.WriteAsync(actor.CompanyId, PersonnelWriteResources.Movements, async () =>
        {
            var current = await movements.GetAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Employee movement not found.");
            PersonnelReferenceValidation.CheckVersion(current.RowVersion, rowVersion);
            if (current.IsCrossCompany)
                access.RequireTargetCompany(current.TargetCompanyId, PersonnelManagementPermissions.MovementsManage, write: true);
            current.RetryExecution();
            return true;
        }, ct);
        await ExecuteMovementAsync(actor.CompanyId, id, ct);
        return await GetAsync(id, ct);
    }

    public async Task ExecuteDueMovementsAsync(Guid companyId, CancellationToken ct)
    {
        var today = await movements.TodayAsync(companyId, ct);
        var rows = await movements.ListAsync(companyId, ct);
        foreach (var row in rows
            .Where(x => x.Status is EmployeeMovementStatus.Approved or EmployeeMovementStatus.Scheduled && x.EffectiveDate <= today)
            .OrderBy(x => x.EffectiveDate)
            .ThenBy(x => x.CreatedAtUtc))
        {
            await ExecuteMovementAsync(companyId, row.Id, ct);
        }
    }

    public async Task ExecuteMovementAsync(Guid companyId, Guid movementId, CancellationToken ct)
    {
        var today = await movements.TodayAsync(companyId, ct);
        var acquired = await movements.WriteAsync(companyId, PersonnelWriteResources.Movements, async () =>
        {
            var current = await movements.GetAsync(companyId, movementId, track: true, ct);
            if (current is null || current.Status is not (EmployeeMovementStatus.Approved or EmployeeMovementStatus.Scheduled))
                return (Ready: false, TypeCode: string.Empty, ActorUserId: (Guid?)null, Movement: (EmployeeMovement?)null);
            if (current.EffectiveDate > today)
            {
                if (current.Status == EmployeeMovementStatus.Approved)
                {
                    // Already validated for future execution; ensure status reflects Scheduled.
                }
                return (Ready: false, TypeCode: string.Empty, ActorUserId: (Guid?)null, Movement: (EmployeeMovement?)null);
            }

            var type = await references.GetMovementTypeAsync(companyId, current.MovementTypeId, track: false, ct);
            if (type is null)
            {
                current.BeginExecution();
                current.FailExecution("Movement type not found.");
                return (Ready: false, TypeCode: string.Empty, ActorUserId: (Guid?)null, Movement: (EmployeeMovement?)null);
            }
            current.BeginExecution();
            return (Ready: true, TypeCode: type.Code, ActorUserId: current.SubmittedByUserId, Movement: (EmployeeMovement?)current);
        }, ct);

        if (!acquired.Ready || acquired.Movement is null) return;

        try
        {
            var result = await executor.ExecuteAsync(acquired.Movement, acquired.TypeCode, acquired.ActorUserId, ct);
            await movements.WriteAsync(companyId, PersonnelWriteResources.Movements, async () =>
            {
                var current = await movements.GetAsync(companyId, movementId, track: true, ct);
                if (current?.Status == EmployeeMovementStatus.Executing)
                    current.CompleteExecution(today, result.DestinationEmployeeId, result.DestinationSetupRequired, result.DestinationSetupNotes);
                return true;
            }, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            await movements.WriteAsync(companyId, PersonnelWriteResources.Movements, async () =>
            {
                var current = await movements.GetAsync(companyId, movementId, track: true, ct);
                if (current?.Status == EmployeeMovementStatus.Executing)
                    current.FailExecution(ex.Message);
                return true;
            }, ct);
        }
    }

    public async Task<MovementAttachmentResponse[]> AttachmentsAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsRead, write: false);
        _ = await movements.GetAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Employee movement not found.");
        return (await movements.AttachmentsAsync(actor.CompanyId, id, ct)).Select(DescribeAttachment).ToArray();
    }

    public async Task<MovementAttachmentResponse> UploadAsync(Guid id, ContractUpload file, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsManage, write: true);
        var movement = await movements.GetAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Employee movement not found.");
        movement.EnsureDraft();
        PersonnelReferenceValidation.CheckVersion(movement.RowVersion, rowVersion);
        var stored = await files.SaveAsync(actor.CompanyId, id, file, ct);
        try
        {
            return await movements.WriteAsync(actor.CompanyId, PersonnelWriteResources.Movements, async () =>
            {
                var current = await movements.GetAsync(actor.CompanyId, id, track: true, ct)
                    ?? throw new KeyNotFoundException("Employee movement not found.");
                current.EnsureDraft();
                PersonnelReferenceValidation.CheckVersion(current.RowVersion, rowVersion);
                current.Revise();
                var attachment = new EmployeeMovementAttachment
                {
                    CompanyId = actor.CompanyId,
                    MovementId = id,
                    FileName = stored.FileName,
                    StorageKey = stored.StorageKey,
                    ContentType = stored.ContentType,
                    FileSize = stored.FileSize,
                    UploadedByUserId = actor.UserId
                };
                movements.AddAttachment(attachment);
                return DescribeAttachment(attachment);
            }, ct);
        }
        catch
        {
            try { await files.DeleteAsync(stored.StorageKey, CancellationToken.None); } catch { }
            throw;
        }
    }

    public async Task<(Stream Content, MovementAttachmentResponse Attachment)> DownloadAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsRead, write: false);
        _ = await movements.GetAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Employee movement not found.");
        var attachment = await movements.AttachmentAsync(actor.CompanyId, id, attachmentId, track: false, ct)
            ?? throw new KeyNotFoundException("Attachment not found.");
        var stream = await files.OpenAsync(attachment.StorageKey, ct)
            ?? throw new KeyNotFoundException("Attachment file not found.");
        return (stream, DescribeAttachment(attachment));
    }

    public async Task RemoveAttachmentAsync(Guid id, Guid attachmentId, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsManage, write: true);
        await movements.WriteAsync(actor.CompanyId, PersonnelWriteResources.Movements, async () =>
        {
            var movement = await movements.GetAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Employee movement not found.");
            movement.EnsureDraft();
            PersonnelReferenceValidation.CheckVersion(movement.RowVersion, rowVersion);
            var attachment = await movements.AttachmentAsync(actor.CompanyId, id, attachmentId, track: true, ct)
                ?? throw new KeyNotFoundException("Attachment not found.");
            attachment.IsRemoved = true;
            movement.Revise();
            return true;
        }, ct);
    }

    private static void ValidateMovementTypeRules(string movementTypeCode, Guid sourceCompanyId, Guid targetCompanyId,
        PersonnelEmployeeMovementSnapshot employee, EmployeeMovementInput input)
    {
        var isCrossCompany = targetCompanyId != sourceCompanyId;
        switch (movementTypeCode.ToUpperInvariant())
        {
            case "COMPANY-TRANSFER":
                if (!isCrossCompany)
                    throw new ArgumentException("Company transfer requires a destination company different from the source company.");
                if (input.TargetDepartmentId is null || input.TargetPositionId is null ||
                    input.TargetEmploymentTypeId is null || input.TargetEmploymentStatusId is null)
                    throw new ArgumentException("Company transfer requires target department, position, employment type, and employment status.");
                break;

            case "SECONDMENT":
                break;

            case "DEPARTMENT-TRANSFER":
                if (isCrossCompany)
                    throw new ArgumentException("Department transfer must remain within the source company.");
                if (input.TargetDepartmentId is null || input.TargetDepartmentId == employee.DepartmentId)
                    throw new ArgumentException("Department transfer requires a different target department.");
                break;

            case "PROMOTION":
            case "DEMOTION":
            case "POSITION-CHANGE":
                if (isCrossCompany)
                    throw new ArgumentException($"{movementTypeCode} must remain within the source company.");
                if (input.TargetPositionId is null && input.TargetDepartmentId is null)
                    throw new ArgumentException("Specify a target position or department for this movement.");
                if (input.TargetPositionId is not null && input.TargetPositionId == employee.PositionId &&
                    (input.TargetDepartmentId is null || input.TargetDepartmentId == employee.DepartmentId))
                    throw new ArgumentException("Target position or department must differ from the current assignment.");
                break;

            case "REGULARIZATION":
                if (isCrossCompany)
                    throw new ArgumentException("Regularization must remain within the source company.");
                if (input.TargetRegularizationDate is null && input.TargetEmploymentStatusId is null && input.TargetEmploymentTypeId is null)
                    throw new ArgumentException("Regularization requires a regularization date, employment type, or employment status change.");
                break;

            case "CONCURRENT-ASSIGNMENT":
                if (isCrossCompany)
                    throw new ArgumentException("Concurrent assignment must remain within the source company.");
                if (input.TargetDepartmentId is null && input.TargetPositionId is null)
                    throw new ArgumentException("Concurrent assignment requires a target department or position.");
                break;

            default:
                if (isCrossCompany)
                    throw new ArgumentException("Selected movement type does not support cross-company transfers.");
                break;
        }
    }

    private static List<EmployeeMovementChange> BuildChanges(Guid sourceCompanyId, Guid targetCompanyId,
        PersonnelEmployeeMovementSnapshot employee, EmployeeMovementInput input, ResolvedMovementTargets resolved)
    {
        var changes = new List<EmployeeMovementChange>();

        if (targetCompanyId != sourceCompanyId)
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "Company",
                PreviousValueId = employee.CompanyId,
                PreviousDisplay = employee.CompanyName,
                NewValueId = targetCompanyId,
                NewDisplay = resolved.CompanyName
            });
        }

        if (input.TargetDepartmentId is Guid deptId && (targetCompanyId != sourceCompanyId || deptId != employee.DepartmentId))
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "Department",
                PreviousValueId = employee.DepartmentId,
                PreviousDisplay = employee.DepartmentName,
                NewValueId = deptId,
                NewDisplay = resolved.DepartmentName
            });
        }

        if (input.TargetPositionId is Guid posId && (targetCompanyId != sourceCompanyId || posId != employee.PositionId))
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "Position",
                PreviousValueId = employee.PositionId,
                PreviousDisplay = employee.PositionName,
                NewValueId = posId,
                NewDisplay = resolved.PositionName
            });
        }

        if (input.TargetEmploymentTypeId is Guid typeId && (targetCompanyId != sourceCompanyId || typeId != employee.EmploymentTypeId))
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "EmploymentType",
                PreviousValueId = employee.EmploymentTypeId,
                PreviousDisplay = employee.EmploymentTypeName,
                NewValueId = typeId,
                NewDisplay = resolved.EmploymentTypeName
            });
        }

        if (input.TargetEmploymentStatusId is Guid statusId && (targetCompanyId != sourceCompanyId || statusId != employee.EmploymentStatusId))
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "EmploymentStatus",
                PreviousValueId = employee.EmploymentStatusId,
                PreviousDisplay = employee.EmploymentStatusName,
                NewValueId = statusId,
                NewDisplay = resolved.EmploymentStatusName
            });
        }

        if (input.TargetReportsToEmployeeId is Guid mgrId && (targetCompanyId != sourceCompanyId || mgrId != employee.ReportsToEmployeeId))
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "ReportsToEmployee",
                PreviousValueId = employee.ReportsToEmployeeId,
                PreviousDisplay = employee.ReportsToEmployeeName,
                NewValueId = mgrId,
                NewDisplay = resolved.ReportsToEmployeeName
            });
        }

        if (input.TargetWorkLocationId is Guid locId && (targetCompanyId != sourceCompanyId || locId != employee.WorkLocationId))
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "WorkLocation",
                PreviousValueId = employee.WorkLocationId,
                PreviousDisplay = employee.WorkLocationName,
                NewValueId = locId,
                NewDisplay = resolved.WorkLocationName
            });
        }

        if (input.TargetRegularizationDate is DateOnly regDate && regDate != employee.RegularizationDate)
        {
            changes.Add(new EmployeeMovementChange
            {
                CompanyId = sourceCompanyId,
                AttributeCode = "RegularizationDate",
                PreviousValueText = employee.RegularizationDate?.ToString("yyyy-MM-dd"),
                PreviousDisplay = employee.RegularizationDate?.ToString("yyyy-MM-dd"),
                NewValueText = regDate.ToString("yyyy-MM-dd"),
                NewDisplay = regDate.ToString("yyyy-MM-dd")
            });
        }

        return changes;
    }

    private static bool HasConflictingMovement(EmployeeMovement[] existing, EmployeeMovement candidate,
        string movementTypeCode, Guid? concurrentTypeId)
    {
        var isConcurrent = movementTypeCode.Equals("CONCURRENT-ASSIGNMENT", StringComparison.OrdinalIgnoreCase);
        var candEnd = candidate.EndDate ?? DateOnly.MaxValue;
        return existing.Any(other =>
            other.Id != candidate.Id &&
            other.EmployeeId == candidate.EmployeeId &&
            other.Status is EmployeeMovementStatus.Draft or EmployeeMovementStatus.PendingApproval
                or EmployeeMovementStatus.Approved or EmployeeMovementStatus.Scheduled or EmployeeMovementStatus.Executing &&
            (isConcurrent
                ? other.MovementTypeId == concurrentTypeId && other.EffectiveDate <= candEnd &&
                  candidate.EffectiveDate <= (other.EndDate ?? DateOnly.MaxValue) &&
                  other.TargetCompanyId == candidate.TargetCompanyId
                : other.MovementTypeId != concurrentTypeId &&
                  other.EffectiveDate <= candEnd && candidate.EffectiveDate <= (other.EndDate ?? DateOnly.MaxValue) &&
                  (other.EffectiveDate == candidate.EffectiveDate || other.EndDate is not null || candidate.EndDate is not null)));
    }

    private static MovementAttachmentResponse DescribeAttachment(EmployeeMovementAttachment x) =>
        new(x.Id, x.FileName, x.ContentType, x.FileSize, x.UploadedAtUtc);

    private static EmployeeMovementResponse Describe(EmployeeMovement movement, PersonnelEmployeeMovementSnapshot? employee,
        EmployeeMovementType? type, string companyName, string targetCompanyName) =>
        new(
            movement.Id,
            movement.MovementNumber,
            movement.CompanyId,
            companyName,
            movement.TargetCompanyId,
            targetCompanyName,
            movement.IsCrossCompany,
            movement.EmployeeId,
            movement.PersonId,
            employee?.Name ?? string.Empty,
            employee?.EmployeeNumber ?? string.Empty,
            movement.MovementTypeId,
            type?.Code ?? string.Empty,
            type?.Name ?? string.Empty,
            movement.EffectiveDate,
            movement.EndDate,
            movement.Reason,
            movement.Remarks,
            movement.Status.ToString(),
            movement.Version,
            movement.ApprovalRequestId,
            movement.ExecutedDate,
            movement.ExecutedAtUtc,
            movement.DestinationEmployeeId,
            movement.DestinationSetupRequired,
            movement.DestinationSetupNotes,
            movement.FailureReason,
            movement.CreatedAtUtc,
            movement.UpdatedAtUtc,
            movement.RowVersion,
            movement.Changes.Select(c => new EmployeeMovementChangeResponse(
                c.Id, c.AttributeCode, c.PreviousValueId, c.PreviousValueText, c.PreviousDisplay,
                c.NewValueId, c.NewValueText, c.NewDisplay)).ToArray());
}

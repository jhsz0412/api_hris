using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class AssessmentService(IRecruitmentAccess access, IRecruitmentAssessmentRepository repository,
    IApplicationPipelineRepository applications, IRecruitmentSettingsRepository settings,
    ICandidateEmploymentDirectory employees, ICandidateFileStorage storage, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<AssessmentOptions> OptionsAsync(bool verification, CancellationToken ct)
    {
        var permission = verification ? RecruitmentPermissions.VerificationsRead : RecruitmentPermissions.AssessmentsRead;
        var actor = Require(permission, false);
        var types = await settings.ListReferencesAsync(actor.CompanyId,
            verification ? ReferenceKind.VerificationType : ReferenceKind.AssessmentType, ct);
        var roster = (await employees.EmployeesAsync(actor.CompanyId, null, ct)).Where(item => item.Eligible)
            .Select(item => new AssessmentOption(item.Id, item.Name)).ToArray();
        var stageCode = verification ? "BACKGROUND_VERIFICATION" : "ASSESSMENT";
        var stage = (await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.Stage, ct))
            .SingleOrDefault(item => item.Code == stageCode);
        var rows = stage is null ? [] : await applications.ListAsync(actor.CompanyId, null,
            new(null, null, stage.Id, null, null, null, false, 0), null, null, ct);
        var candidateEmployeeIds = rows.Where(item => item.Candidate.RecruitmentConsent &&
                item.Candidate.Disposition == CandidateDisposition.Active)
            .Select(item => item.Candidate.EmployeeId).OfType<Guid>().Distinct().ToArray();
        var candidateNames = candidateEmployeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(actor.CompanyId, candidateEmployeeIds, ct))
                .ToDictionary(item => item.Id, item => item.Name);
        var options = rows.Where(item => item.Application.IsActive && item.Candidate.RecruitmentConsent &&
                item.Candidate.Disposition == CandidateDisposition.Active)
            .Select(item => new AssessmentApplicationOption(item.Application.Id, item.Application.Number,
                item.Candidate.EmployeeId is Guid employee ? candidateNames.GetValueOrDefault(employee, "Internal employee")
                    : $"{item.Candidate.FirstName} {item.Candidate.LastName}", item.Vacancy.Title)).ToArray();
        return new(types.Where(item => item.IsActive).Select(item => new AssessmentOption(item.Id, item.Name)).ToArray(),
            roster, options);
    }

    public async Task<CandidateAssessmentItem[]> AssessmentsAsync(CandidateAssessmentFilter filter, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsRead, false);
        ValidateFilter(filter.Offset, filter.Status);
        var rows = await repository.AssessmentsAsync(actor.CompanyId, filter, ct);
        var types = (await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.AssessmentType, ct))
            .ToDictionary(item => item.Id, item => item.Name);
        var employeeIds = rows.SelectMany(row => new[] { row.Assessment.AssignedToEmployeeId, row.Assessment.EvaluatorEmployeeId })
            .OfType<Guid>().Concat(rows.Where(row => row.Candidate.EmployeeId.HasValue)
                .Select(row => row.Candidate.EmployeeId!.Value)).Distinct().ToArray();
        var roster = employeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(actor.CompanyId, employeeIds, ct)).ToDictionary(item => item.Id, item => item.Name);
        var sensitive = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive);
        var attachments = sensitive && rows.Length > 0
            ? await repository.AssessmentAttachmentsAsync(actor.CompanyId, rows.Select(row => row.Assessment.Id).ToArray(), ct)
            : [];
        return rows.Select(row => Describe(row, types, roster, sensitive,
            attachments.Where(file => file.AssessmentId == row.Assessment.Id).ToArray())).ToArray();
    }

    public async Task<CandidateAssessmentItem> AssessmentAsync(Guid id, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsRead, false);
        var row = await repository.AssessmentDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        var sensitive = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive);
        return await DescribeAsync(actor.CompanyId, row, sensitive, ct);
    }

    public async Task<CandidateAssessmentItem> CreateAssessmentAsync(CandidateAssessmentInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsManage, true);
        if (input.RowVersion is not null) throw new ArgumentException("A new assessment cannot have a row version.");
        var type = await settings.LoadReferenceAsync(actor.CompanyId, ReferenceKind.AssessmentType, input.TypeId, ct);
        if (type is not { IsActive: true }) throw new ArgumentException("Select an active assessment type in this company.");
        if (input.AssignedToEmployeeId is Guid assigned) await RequireEligibleEmployeeAsync(actor.CompanyId, assigned, ct);
        var application = await ApplicationForStageAsync(actor.CompanyId, input.ApplicationId, "ASSESSMENT", ct);
        var result = await repository.WriteAsync(() =>
        {
            var item = new CandidateAssessment(actor.CompanyId, application.Application.Id, type.Id,
                input.AssignedToEmployeeId, input.Instructions, input.ScheduledOn, input.DueOn,
                input.MaximumScore, input.PassingScore, actor.UserId, Now);
            repository.Add(item);
            return Task.FromResult(item);
        }, ct);
        var saved = await repository.AssessmentDetailAsync(actor.CompanyId, result.Id, ct) ?? throw new KeyNotFoundException();
        return await DescribeAsync(actor.CompanyId, saved,
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive), ct);
    }

    public async Task<CandidateAssessmentItem> UpdateAssessmentAsync(Guid id, CandidateAssessmentInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsManage, true);
        if (input.AssignedToEmployeeId is Guid assigned) await RequireEligibleEmployeeAsync(actor.CompanyId, assigned, ct);
        await repository.WriteAsync(async () =>
        {
            var item = await repository.AssessmentAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, input.RowVersion);
            if (item.ApplicationId != input.ApplicationId || item.TypeId != input.TypeId)
                throw new ArgumentException("An assessment cannot be moved to another application or type.");
            item.Configure(input.Instructions, input.ScheduledOn, input.DueOn, input.MaximumScore, input.PassingScore);
            if (item.AssignedToEmployeeId != input.AssignedToEmployeeId) item.Reassign(input.AssignedToEmployeeId);
            return true;
        }, ct);
        var saved = await repository.AssessmentDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        return await DescribeAsync(actor.CompanyId, saved,
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive), ct);
    }

    public async Task<CandidateAssessmentItem> ResultAsync(Guid id, CandidateAssessmentResultInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsManage, true);
        await RequireEligibleEmployeeAsync(actor.CompanyId, input.EvaluatorEmployeeId, ct);
        await repository.WriteAsync(async () =>
        {
            var item = await repository.AssessmentAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, input.RowVersion);
            if (item.AssignedToEmployeeId is Guid assigned && assigned != input.EvaluatorEmployeeId &&
                !access.HasCompanyWidePermission(actor.CompanyId, RecruitmentPermissions.AssessmentsManage))
                throw new UnauthorizedAccessException("Only the assigned evaluator or a company-wide assessment manager can record this result.");
            item.RecordResult(input.EvaluatorEmployeeId, actor.UserId, input.Score, input.Remarks, Now);
            return true;
        }, ct);
        var saved = await repository.AssessmentDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        return await DescribeAsync(actor.CompanyId, saved,
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive), ct);
    }

    public async Task<CandidateAssessmentItem> CancelAssessmentAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsManage, true);
        await repository.WriteAsync(async () =>
        {
            var item = await repository.AssessmentAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, rowVersion);
            item.Cancel(Now);
            return true;
        }, ct);
        var saved = await repository.AssessmentDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        return await DescribeAsync(actor.CompanyId, saved,
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive), ct);
    }

    public async Task<AssessmentAttachmentItem> UploadAssessmentAttachmentAsync(Guid id, ManpowerUpload upload, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsManage, true);
        RequireSensitive(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive);
        var row = await repository.AssessmentDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (row.Assessment.Status == CandidateAssessmentStatus.Cancelled) throw new InvalidOperationException("Cancelled assessments cannot receive attachments.");
        var stored = await storage.SaveAsync(actor.CompanyId, row.Candidate.Id, upload, ct);
        CandidateAssessmentAttachment? file = null;
        try
        {
            var createdFile = new CandidateAssessmentAttachment(actor.CompanyId, id, row.Candidate.Id, actor.UserId,
                stored.Name, stored.ContentType, stored.Size, stored.Key, stored.Checksum, Now);
            file = createdFile;
            await repository.WriteAsync(() =>
            {
                repository.Add(createdFile);
                return Task.FromResult(true);
            }, ct);
            return Describe(file);
        }
        catch (Exception error)
        {
            try
            {
                if (file is null || await repository.AssessmentAttachmentAsync(actor.CompanyId, id, file.Id, CancellationToken.None) is null)
                    await storage.DeleteAsync(stored.Key, CancellationToken.None);
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException("Assessment attachment persistence failed and stored-file cleanup could not be confirmed.",
                    error, cleanupError);
            }
            throw;
        }
    }

    public async Task<AssessmentFileContent> OpenAssessmentAttachmentAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.AssessmentsRead, false);
        RequireSensitive(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive);
        var file = await repository.AssessmentAttachmentAsync(actor.CompanyId, id, attachmentId, ct) ?? throw new KeyNotFoundException();
        await repository.RecordAttachmentAccessAsync(actor.CompanyId, actor.UserId, "CandidateAssessmentAttachment", file.Id, ct);
        var stream = await storage.OpenAsync(file.StorageKey, ct) ?? throw new KeyNotFoundException();
        return new(stream, file.Name, file.ContentType);
    }

    public async Task<CandidateVerificationItem[]> VerificationsAsync(CandidateVerificationFilter filter, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.VerificationsRead, false);
        ValidateFilter(filter.Offset, filter.Status);
        var rows = await repository.VerificationsAsync(actor.CompanyId, filter, ct);
        var types = (await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.VerificationType, ct))
            .ToDictionary(item => item.Id, item => item.Name);
        var employeeIds = rows.Select(row => row.Verification.ResponsibleVerifierId)
            .Concat(rows.Where(row => row.Candidate.EmployeeId.HasValue).Select(row => row.Candidate.EmployeeId!.Value))
            .Distinct().ToArray();
        var roster = employeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(actor.CompanyId, employeeIds, ct)).ToDictionary(item => item.Id, item => item.Name);
        var sensitive = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive);
        var attachments = sensitive && rows.Length > 0
            ? await repository.VerificationAttachmentsAsync(actor.CompanyId, rows.Select(row => row.Verification.Id).ToArray(), ct)
            : [];
        return rows.Select(row => Describe(row, types, roster, sensitive,
            attachments.Where(file => file.VerificationId == row.Verification.Id).ToArray())).ToArray();
    }

    public async Task<CandidateVerificationItem> VerificationAsync(Guid id, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.VerificationsRead, false);
        var row = await repository.VerificationDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        var sensitive = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive);
        return await DescribeAsync(actor.CompanyId, row, sensitive, ct);
    }

    public async Task<CandidateVerificationItem> CreateVerificationAsync(CandidateVerificationCreateInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.VerificationsManage, true);
        var type = await settings.LoadReferenceAsync(actor.CompanyId, ReferenceKind.VerificationType, input.TypeId, ct);
        if (type is not { IsActive: true }) throw new ArgumentException("Select an active verification type in this company.");
        await RequireEligibleEmployeeAsync(actor.CompanyId, input.ResponsibleVerifierId, ct);
        var application = await ApplicationForStageAsync(actor.CompanyId, input.ApplicationId, "BACKGROUND_VERIFICATION", ct);
        var saved = await repository.WriteAsync(() =>
        {
            var item = new CandidateVerification(actor.CompanyId, application.Application.Id, type.Id,
                input.ResponsibleVerifierId, actor.UserId, Now);
            item.Update(CandidateVerificationStatus.Pending, input.ConsentObtained, input.ConsentEvidence,
                null, Now, actor.UserId);
            repository.Add(item);
            return Task.FromResult(item);
        }, ct);
        var created = await repository.VerificationDetailAsync(actor.CompanyId, saved.Id, ct) ?? throw new KeyNotFoundException();
        return await DescribeAsync(actor.CompanyId, created,
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive), ct);
    }

    public async Task<CandidateVerificationItem> UpdateVerificationAsync(Guid id, CandidateVerificationUpdateInput input, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.VerificationsManage, true);
        await RequireEligibleEmployeeAsync(actor.CompanyId, input.ResponsibleVerifierId, ct);
        await repository.WriteAsync(async () =>
        {
            var item = await repository.VerificationAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            CheckVersion(item.RowVersion, input.RowVersion);
            if (item.ResponsibleVerifierId != input.ResponsibleVerifierId) item.Reassign(input.ResponsibleVerifierId);
            var findings = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive)
                ? input.Findings : item.Findings;
            item.Update(input.Status, input.ConsentObtained, input.ConsentEvidence, findings, Now, actor.UserId);
            return true;
        }, ct);
        var saved = await repository.VerificationDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        return await DescribeAsync(actor.CompanyId, saved,
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive), ct);
    }

    public async Task<AssessmentAttachmentItem> UploadVerificationAttachmentAsync(Guid id, ManpowerUpload upload, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.VerificationsManage, true);
        RequireSensitive(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive);
        var row = await repository.VerificationDetailAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (row.Verification.Status is CandidateVerificationStatus.Pending or CandidateVerificationStatus.Cancelled)
            throw new InvalidOperationException("Only an active verification can receive attachments.");
        var stored = await storage.SaveAsync(actor.CompanyId, row.Candidate.Id, upload, ct);
        CandidateVerificationAttachment? file = null;
        try
        {
            var createdFile = new CandidateVerificationAttachment(actor.CompanyId, id, row.Candidate.Id, actor.UserId,
                stored.Name, stored.ContentType, stored.Size, stored.Key, stored.Checksum, Now);
            file = createdFile;
            await repository.WriteAsync(() =>
            {
                repository.Add(createdFile);
                return Task.FromResult(true);
            }, ct);
            return Describe(file);
        }
        catch (Exception error)
        {
            try
            {
                if (file is null || await repository.VerificationAttachmentAsync(actor.CompanyId, id, file.Id, CancellationToken.None) is null)
                    await storage.DeleteAsync(stored.Key, CancellationToken.None);
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException("Verification attachment persistence failed and stored-file cleanup could not be confirmed.",
                    error, cleanupError);
            }
            throw;
        }
    }

    public async Task<AssessmentFileContent> OpenVerificationAttachmentAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var actor = Require(RecruitmentPermissions.VerificationsRead, false);
        RequireSensitive(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive);
        var file = await repository.VerificationAttachmentAsync(actor.CompanyId, id, attachmentId, ct) ?? throw new KeyNotFoundException();
        await repository.RecordAttachmentAccessAsync(actor.CompanyId, actor.UserId, "CandidateVerificationAttachment", file.Id, ct);
        var stream = await storage.OpenAsync(file.StorageKey, ct) ?? throw new KeyNotFoundException();
        return new(stream, file.Name, file.ContentType);
    }

    private async Task<CandidateAssessmentItem> DescribeAsync(Guid company, CandidateAssessmentRow row, bool sensitive, CancellationToken ct)
    {
        var type = (await settings.ListReferencesAsync(company, ReferenceKind.AssessmentType, ct)).ToDictionary(item => item.Id, item => item.Name);
        var employeeIds = new[] { row.Assessment.AssignedToEmployeeId, row.Assessment.EvaluatorEmployeeId, row.Candidate.EmployeeId }
            .OfType<Guid>().Distinct().ToArray();
        var roster = employeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(company, employeeIds, ct)).ToDictionary(item => item.Id, item => item.Name);
        var files = sensitive ? await repository.AssessmentAttachmentsAsync(company, [row.Assessment.Id], ct) : [];
        return Describe(row, type, roster, sensitive, files);
    }

    private async Task<CandidateVerificationItem> DescribeAsync(Guid company, CandidateVerificationRow row, bool sensitive, CancellationToken ct)
    {
        var type = (await settings.ListReferencesAsync(company, ReferenceKind.VerificationType, ct)).ToDictionary(item => item.Id, item => item.Name);
        var employeeIds = new[] { row.Verification.ResponsibleVerifierId, row.Candidate.EmployeeId }.OfType<Guid>().Distinct().ToArray();
        var roster = employeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(company, employeeIds, ct)).ToDictionary(item => item.Id, item => item.Name);
        var files = sensitive ? await repository.VerificationAttachmentsAsync(company, [row.Verification.Id], ct) : [];
        return Describe(row, type, roster, sensitive, files);
    }

    private static CandidateAssessmentItem Describe(CandidateAssessmentRow row, Dictionary<Guid, string> types,
        Dictionary<Guid, string> roster, bool sensitive, CandidateAssessmentAttachment[] files)
    {
        var item = row.Assessment;
        return new(item.Id, item.ApplicationId, row.Application.Number, row.Candidate.Id, CandidateName(row.Candidate, roster),
            row.Vacancy.Title, item.TypeId, types.GetValueOrDefault(item.TypeId, "Unavailable type"), item.AssignedToEmployeeId,
            item.AssignedToEmployeeId is Guid assigned ? roster.GetValueOrDefault(assigned, "Unavailable employee") : null,
            item.Instructions, item.ScheduledOn, item.DueOn, item.MaximumScore, item.PassingScore,
            sensitive ? item.Score : null, item.Status.ToString(),
            sensitive ? item.EvaluatorEmployeeId : null,
            sensitive && item.EvaluatorEmployeeId is Guid evaluator ? roster.GetValueOrDefault(evaluator, "Unavailable evaluator") : null,
            sensitive ? item.Remarks : null, item.CreatedAtUtc, item.CompletedAtUtc,
            sensitive ? files.Select(Describe).ToArray() : [], item.RowVersion);
    }

    private static CandidateVerificationItem Describe(CandidateVerificationRow row, Dictionary<Guid, string> types,
        Dictionary<Guid, string> roster, bool sensitive, CandidateVerificationAttachment[] files)
    {
        var item = row.Verification;
        return new(item.Id, item.ApplicationId, row.Application.Number, row.Candidate.Id, CandidateName(row.Candidate, roster),
            row.Vacancy.Title, item.TypeId, types.GetValueOrDefault(item.TypeId, "Unavailable type"), item.ResponsibleVerifierId,
            roster.GetValueOrDefault(item.ResponsibleVerifierId, "Unavailable verifier"), item.Status.ToString(),
            item.ConsentObtainedAtUtc.HasValue, item.ConsentObtainedAtUtc, sensitive ? item.ConsentEvidence : null,
            item.StartedAtUtc, item.CompletedAtUtc, sensitive ? item.Findings : null,
            sensitive ? files.Select(Describe).ToArray() : [], item.RowVersion);
    }

    private async Task<PipelineApplicationRow> ApplicationForStageAsync(Guid company, Guid id, string stageCode, CancellationToken ct)
    {
        var row = await applications.LoadDetailAsync(company, id, ct) ?? throw new KeyNotFoundException();
        var stage = row.Application.CurrentStage();
        if (!row.Application.IsActive || row.Candidate.Disposition != CandidateDisposition.Active ||
            !row.Candidate.RecruitmentConsent || stage.Code != stageCode)
            throw new InvalidOperationException($"Assignments require an active, consented application in the {stageCode.Replace('_', ' ')} stage.");
        return row;
    }

    private async Task RequireEligibleEmployeeAsync(Guid company, Guid employeeId, CancellationToken ct)
    {
        if (employeeId == Guid.Empty || (await employees.EmployeesAsync(company, [employeeId], ct))
                .SingleOrDefault() is not { Eligible: true })
            throw new ArgumentException("Select an eligible employee in this company.");
    }

    private RecruitmentActor Require(string permission, bool write)
    {
        var actor = access.RequireCompany(permission, write);
        if (!access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CandidatesRead))
            throw new UnauthorizedAccessException();
        return actor;
    }

    private void RequireSensitive(Guid company, string permission)
    {
        if (!access.HasCompanyPermission(company, permission)) throw new UnauthorizedAccessException();
    }

    private static void ValidateFilter(int offset, CandidateAssessmentStatus? status)
    {
        if (offset < 0 || status.HasValue && !Enum.IsDefined(status.Value))
            throw new ArgumentException("Check the assessment filters.");
    }

    private static void ValidateFilter(int offset, CandidateVerificationStatus? status)
    {
        if (offset < 0 || status.HasValue && !Enum.IsDefined(status.Value))
            throw new ArgumentException("Check the assessment or verification filters.");
    }

    private static void CheckVersion(byte[] current, byte[]? version)
    {
        if (version is not { Length: 8 } || !current.SequenceEqual(version))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private static string CandidateName(Candidate candidate, Dictionary<Guid, string> roster) =>
        candidate.EmployeeId is Guid employee ? roster.GetValueOrDefault(employee, "Internal employee")
            : $"{candidate.FirstName} {candidate.LastName}".Trim();

    private static AssessmentAttachmentItem Describe(CandidateAssessmentAttachment item) =>
        new(item.Id, item.Name, item.ContentType, item.Size, item.UploadedAtUtc);

    private static AssessmentAttachmentItem Describe(CandidateVerificationAttachment item) =>
        new(item.Id, item.Name, item.ContentType, item.Size, item.UploadedAtUtc);
}

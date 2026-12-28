using System.Security.Cryptography;
using System.Text;
using Approvals.Application;
using Approvals.Domain;
using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class JobOfferService(IRecruitmentAccess access, IJobOfferRepository offers,
    IRecruitmentSelectionRepository selections, IRecruitmentSettingsRepository settings,
    ICandidateEmploymentDirectory employees, ICandidateFileStorage candidateFiles, ICareersDirectory companies,
    IHiredCandidateEmployeeFileAccess employeeFileAccess, IApprovalConsumerService approvals, ICareerEmail email, JobOfferApprovalProcessor processor,
    JobOfferApprovalAttempt approvalAttempt, TimeProvider clock)
{
    private sealed record ExternalOfferDelivery(string Recipient, string AccessCode, string Number, DateOnly ValidThrough);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<JobOfferWorkspaceOptions> OptionsAsync(CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersRead, false);
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, zone));
        var eligible = await offers.EligibleApplicantsAsync(actor.CompanyId, assigned, ct);
        var employeeIds = eligible.Select(item => item.Applicant.Candidate.EmployeeId).OfType<Guid>().Distinct().ToArray();
        var roster = employeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(actor.CompanyId, employeeIds, ct)).ToDictionary(item => item.Id, item => item.Name);
        var reasons = await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.OfferDeclineReason, ct);
        return new(eligible.Select(item => new JobOfferCandidateOption(item.Applicant.Application.Id,
                item.Applicant.Candidate.Id, CandidateName(item.Applicant.Candidate, roster), item.Applicant.Vacancy.Id,
                item.Applicant.Vacancy.Title, item.Applicant.ManpowerRequest.TargetHiringDate)).ToArray(),
            reasons.Where(item => item.IsActive).Select(item => new ManpowerOption(item.Id, item.Name)).ToArray(),
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage), today);
    }

    public async Task<JobOfferItem[]> ListAsync(JobOfferFilter filter, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersRead, false);
        if (filter.Offset < 0 || filter.VacancyId == Guid.Empty) throw new ArgumentException("Offer filters are invalid.");
        var rows = await offers.ListAsync(actor.CompanyId, filter.VacancyId, filter.Offset, ct);
        rows = rows.Where(row => InScope(assigned, row.Application.RecruiterEmployeeId, row.Vacancy.HiringManagerId)).ToArray();
        return await DescribeMany(actor.CompanyId, rows, CanReadCompensation(actor.CompanyId), ct);
    }

    public async Task<JobOfferDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersRead, false);
        var row = await offers.LoadAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        RequireScope(assigned, row);
        return await DetailAsync(row, true, ct);
    }

    public async Task<JobOfferDetail> SaveAsync(Guid? id, JobOfferInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        if (!access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage))
            throw new UnauthorizedAccessException("Compensation management permission is required to prepare offer terms.");
        if (input.ApplicationId == Guid.Empty) throw new ArgumentException("Select a selected candidate application.");
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var today = LocalDate(Now, company.TimeZone);
        var result = await offers.WriteAsync(async () =>
        {
            var application = await selections.ApplicantAsync(actor.CompanyId, input.ApplicationId, true, ct)
                ?? throw new KeyNotFoundException();
            if (!InScope(assigned, application.Application.RecruiterEmployeeId, application.Vacancy.HiringManagerId))
                throw new KeyNotFoundException();
            if (!application.Application.IsActive || application.Candidate.Disposition != CandidateDisposition.Active ||
                !application.Candidate.RecruitmentConsent ||
                application.Application.CurrentStage().Code is not ("SELECTED" or "JOB_OFFER"))
                throw new InvalidOperationException("Offers can only be prepared for an active, consented selected candidate.");
            var selection = await selections.ForApplicationAsync(actor.CompanyId, input.ApplicationId, false, ct);
            if (selection is not { Role: CandidateSelectionRole.Primary, Status: CandidateSelectionStatus.Approved })
                throw new InvalidOperationException("The primary candidate selection must be approved before preparing an offer.");
            if (input.RowVersion is null && id is not null || input.RowVersion is not null && id is null)
                throw new ArgumentException("Offer version information does not match the requested operation.");
            JobOffer offer;
            if (id is Guid offerId)
            {
                var existing = await offers.LoadAsync(actor.CompanyId, offerId, true, ct) ?? throw new KeyNotFoundException();
                if (existing.Offer.ApplicationId != input.ApplicationId) throw new InvalidOperationException("An offer cannot be moved to another application.");
                CheckVersion(existing.Offer.RowVersion, input.RowVersion);
                offer = existing.Offer;
            }
            else
            {
                var latest = await offers.LatestForApplicationAsync(actor.CompanyId, input.ApplicationId, true, ct);
                if (latest is not null && latest.Offer.Status != JobOfferStatus.Superseded)
                    throw new InvalidOperationException("An offer already exists for this application. Use its edit or amendment action.");
                offer = new JobOffer(actor.CompanyId, input.ApplicationId, application.Candidate.Id,
                    application.Vacancy.Id, actor.UserId, Now);
                offer.SetVersion(latest is null ? 1 : latest.Offer.Version + 1);
                offers.Add(offer);
            }
            ValidateTerms(application.ManpowerRequest, input);
            ValidateOfferDates(input.ProposedStartDate, input.ValidThrough, today);
            offer.Configure(application.ManpowerRequest.DepartmentId, application.ManpowerRequest.PositionId,
                application.ManpowerRequest.EmploymentTypeId, application.Vacancy.WorkLocationId,
                input.ProposedStartDate, input.Compensation, input.Currency, input.BenefitsSummary, input.Terms,
                input.ValidThrough, today, Now, actor.UserId);
            Record(actor, offer, "Offer terms saved", null);
            return offer.Id;
        }, ct);
        return await GetAsync(result, ct);
    }

    public async Task<JobOfferDetail> SubmitAsync(Guid id, JobOfferActionInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        var offerId = await offers.WriteAsync(async () =>
        {
            var row = await offers.LoadAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            RequireScope(assigned, row);
            CheckVersion(row.Offer.RowVersion, input.RowVersion);
            row.Offer.SubmitForApproval(Guid.NewGuid(), row.Application.OfferApprovalRequired, actor.UserId,
                actor.EmployeeId, Now);
            Record(actor, row.Offer, row.Offer.Status == JobOfferStatus.PendingApproval
                ? "Offer submitted for approval" : "Offer approved without workflow", null);
            return row.Offer.Id;
        }, ct);
        var status = await offers.LoadAsync(actor.CompanyId, offerId, false, ct);
        if (status?.Offer.Status == JobOfferStatus.PendingApproval)
            await processor.ProcessAsync(actor.CompanyId, offerId, ct);
        var result = await GetAsync(offerId, ct);
        if (result.Offer.LastApprovalError is { Length: > 0 } error)
            throw new ApprovalSubmissionRejectedException(error);
        return result;
    }

    public async Task<JobOfferDetail> IssueAsync(Guid id, JobOfferActionInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var today = LocalDate(Now, company.TimeZone);
        var delivery = await offers.WriteAsync(async () =>
        {
            var row = await offers.LoadAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            RequireScope(assigned, row);
            CheckVersion(row.Offer.RowVersion, input.RowVersion);
            var selection = await selections.ForApplicationAsync(actor.CompanyId, row.Application.Id, true, ct);
            if (!row.Application.IsActive || row.Candidate.Disposition != CandidateDisposition.Active ||
                !row.Candidate.RecruitmentConsent || selection is not
                    { Role: CandidateSelectionRole.Primary, Status: CandidateSelectionStatus.Approved })
                throw new InvalidOperationException("The selected candidate is no longer eligible for an offer.");
            if (row.Offer.Status != JobOfferStatus.Approved)
                throw new InvalidOperationException("A job offer cannot be issued before required approval is complete.");
            ValidateTerms(row.ManpowerRequest, new(row.Application.Id, row.Offer.ProposedStartDate,
                row.Offer.Compensation, row.Offer.Currency, row.Offer.BenefitsSummary, row.Offer.Terms,
                row.Offer.ValidThrough, row.Offer.RowVersion));
            if (row.Offer.ProposedStartDate < today)
                throw new InvalidOperationException("The proposed start date must be today or later in the company time zone.");
            if (row.Offer.ValidThrough < today) throw new InvalidOperationException("The offer validity date has passed.");
            if (row.Offer.ValidThrough < row.Offer.ProposedStartDate)
                throw new InvalidOperationException("The offer must remain valid through the proposed start date.");
            var externalDelivery = row.Candidate.EmployeeId is null
                ? await RenewExternalAccessAsync(row, company, ct)
                : null;
            var selectionReservationHeld = row.Application.CurrentStage().Code == "SELECTED";
            if (selectionReservationHeld)
                row.Application.BeginOffer(Now);
            else if (row.Application.CurrentStage().Code != "JOB_OFFER")
                throw new InvalidOperationException("The application is not in the selected or Job Offer stage.");
            if (!row.Offer.HeadcountReserved)
            {
                if (!selectionReservationHeld && row.Offer.Version != 1)
                    row.Vacancy.ReserveHeadcount();
                else if (row.Offer.Version == 1 && row.Application.CurrentStage().Code == "JOB_OFFER")
                {
                    if (selection.Status != CandidateSelectionStatus.Approved)
                        throw new InvalidOperationException("An approved primary selection is required to reserve this vacancy slot.");
                }
                row.Offer.MarkHeadcountReserved();
            }
            row.Offer.Issue(today, Now, actor.UserId);
            Record(actor, row.Offer, "Offer issued", null);
            offers.Add(new ApplicationActivity(Guid.NewGuid(), actor.CompanyId, row.Application.Id,
                "Job offer issued", row.Application.CurrentStageId, row.Application.CurrentStageId, null, null,
                row.Application.RecruiterEmployeeId, row.Offer.Number, actor.UserId, Now));
            return externalDelivery;
        }, ct);
        if (delivery is not null) await SendOfferNotificationAsync(company.Code, delivery, ct);
        return await GetAsync(id, ct);
    }

    public async Task<JobOfferHiringOptions> HiringOptionsAsync(Guid id, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        var row = await offers.LoadAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        RequireScope(assigned, row);
        var stage = row.Application.CurrentStage().Code;
        if (row.Offer.Status != JobOfferStatus.Accepted || stage is not ("PRE_EMPLOYMENT" or "HIRED"))
            throw new InvalidOperationException("Hiring can only be completed for an accepted offer in Pre-employment.");
        var complete = stage == "HIRED";
        var internalCandidate = row.Candidate.EmployeeId.HasValue;
        var roster = !complete && !internalCandidate
            ? (await employees.EmployeesAsync(actor.CompanyId, null, ct)).Where(item => item.Eligible).ToArray()
            : [];
        return new(row.Application.Id, stage, row.Candidate.EmployeeId, internalCandidate, complete, roster);
    }

    public async Task<JobOfferHiringResult> CompleteHiringAsync(Guid id, JobOfferHireInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        var reason = input.IdentityVerificationReason?.Trim();
        if (input.EmployeeId == Guid.Empty || !input.IdentityVerified || reason is not { Length: >= 20 and <= 500 })
            throw new ArgumentException("Select an HRIS employment, confirm the identity match, and provide a verification reason of 20 to 500 characters.");

        return await offers.WriteAsync<JobOfferHiringResult>(async () =>
        {
            var row = await offers.LoadAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            RequireScope(assigned, row);
            var stage = row.Application.CurrentStage().Code;
            if (stage == "HIRED" && row.Candidate.EmployeeId == input.EmployeeId &&
                row.Offer.Status == JobOfferStatus.Accepted && !row.Offer.HeadcountReserved)
                return new(row.Application.Id, row.Candidate.Id, input.EmployeeId, stage, row.Vacancy.Status.ToString());
            CheckVersion(row.Offer.RowVersion, input.RowVersion);
            if (row.Offer.Status != JobOfferStatus.Accepted || stage != "PRE_EMPLOYMENT" ||
                !row.Offer.HeadcountReserved)
                throw new InvalidOperationException("Hiring requires an accepted offer, an active Pre-employment application, and its reserved vacancy slot.");
            if (row.Candidate.EmployeeId.HasValue)
                throw new InvalidOperationException("Internal employee applications must be completed through the Personnel movement workflow.");
            if (row.Candidate.Disposition != CandidateDisposition.Active || !row.Candidate.RecruitmentConsent)
                throw new InvalidOperationException("The candidate must remain active and consented to complete hiring.");
            if ((await employees.EmployeesAsync(actor.CompanyId, [input.EmployeeId], ct))
                .SingleOrDefault(item => item.Id == input.EmployeeId) is not { Eligible: true })
                throw new ArgumentException("Select an eligible HRIS employment in the current company.");

            var previousStage = row.Application.CurrentStageId;
            row.Candidate.LinkEmployment(input.EmployeeId);
            row.Application.CompleteHiring(Now);
            row.Offer.CompleteHiring(Now, actor.UserId);
            row.Vacancy.CompleteReservedHire();
            var grant = await offers.AccessGrantForApplicationAsync(actor.CompanyId, row.Application.Id, true, ct);
            grant?.Revoke(Now);
            Record(actor, row.Offer, "Hiring completed", reason);
            offers.Add(new CandidateEvent(Guid.NewGuid(), actor.CompanyId, row.Candidate.Id, actor.UserId,
                "HRIS employment linked after identity verification", reason, null, null, null, null, Now));
            offers.Add(new ApplicationActivity(Guid.NewGuid(), actor.CompanyId, row.Application.Id,
                "Hiring completed", previousStage, row.Application.CurrentStageId, ApplicationOutcome.Hired, null,
                row.Application.RecruiterEmployeeId, row.Offer.Number, actor.UserId, Now));
            return new(row.Application.Id, row.Candidate.Id, input.EmployeeId,
                row.Application.CurrentStage().Code, row.Vacancy.Status.ToString());
        }, ct);
    }

    public async Task<JobOfferCandidateFileItem[]> HiredCandidateFilesAsync(Guid employeeId, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.CandidatesRead, false);
        if (employeeId == Guid.Empty) throw new ArgumentException("Select an employee.");
        await employeeFileAccess.EnsureEmployeeFileAccessAsync(employeeId, ct);
        var files = (await offers.HiredCandidateFilesAsync(actor.CompanyId, employeeId, null, ct))
            .Select(file => new JobOfferCandidateFileItem(file.Id, file.Name, file.Purpose, file.ContentType,
                file.Size, file.UploadedAtUtc)).ToArray();
        return files;
    }

    public async Task<JobOfferCandidateFileContent> OpenHiredCandidateFileAsync(Guid employeeId, Guid fileId,
        CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.CandidatesRead, false);
        if (employeeId == Guid.Empty || fileId == Guid.Empty) throw new ArgumentException("Select an employee file.");
        await employeeFileAccess.EnsureEmployeeFileAccessAsync(employeeId, ct);
        var file = (await offers.HiredCandidateFilesAsync(actor.CompanyId, employeeId, fileId, ct))
            .SingleOrDefault() ?? throw new KeyNotFoundException();
        var content = await candidateFiles.OpenAsync(file.StorageKey, ct) ?? throw new KeyNotFoundException();
        var keepContent = false;
        try
        {
            await offers.WriteAsync(async () =>
            {
                if ((await offers.HiredCandidateFilesAsync(actor.CompanyId, employeeId, fileId, ct)).SingleOrDefault() is null)
                    throw new KeyNotFoundException();
                offers.Add(new CandidateEvent(Guid.NewGuid(), actor.CompanyId, file.CandidateId, actor.UserId,
                    "Employee Files source reference downloaded", $"Recruitment file {file.Id:D} was viewed.", null,
                    null, null, null, Now));
                return true;
            }, ct);
            keepContent = true;
            return new(content, file.Name, file.ContentType);
        }
        finally
        {
            if (!keepContent) await content.DisposeAsync();
        }
    }

    public async Task<JobOfferDetail> ResendAsync(Guid id, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var today = LocalDate(Now, company.TimeZone);
        var delivery = await offers.WriteAsync(async () =>
        {
            var row = await offers.LoadAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            RequireScope(assigned, row);
            if (row.Offer.Status != JobOfferStatus.Issued || row.Offer.ValidThrough < today)
                throw new InvalidOperationException("Only a current issued offer can be resent.");
            var externalDelivery = await RenewExternalAccessAsync(row, company, ct)
                ?? throw new InvalidOperationException("Offer notifications are only available for external applicants.");
            Record(actor, row.Offer, "Offer notification resent", null);
            return externalDelivery;
        }, ct);
        await SendOfferNotificationAsync(company.Code, delivery, ct);
        return await GetAsync(id, ct);
    }

    public async Task<JobOfferDetail> AmendAsync(Guid id, JobOfferInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        if (!access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage))
            throw new UnauthorizedAccessException("Compensation management permission is required to amend offer terms.");
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var today = LocalDate(Now, company.TimeZone);
        var result = await offers.WriteAsync(async () =>
        {
            var current = await offers.LoadAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            RequireScope(assigned, current);
            CheckVersion(current.Offer.RowVersion, input.RowVersion);
            if (input.ApplicationId != current.Application.Id) throw new ArgumentException("An amendment must keep its application.");
            if (!current.Application.IsActive ||
                current.Application.CurrentStage().Code is not ("SELECTED" or "JOB_OFFER") ||
                current.Offer.Status is not (JobOfferStatus.Approved or JobOfferStatus.Issued or JobOfferStatus.Withdrawn))
                throw new InvalidOperationException("This offer cannot be amended in its current state.");
            ValidateTerms(current.ManpowerRequest, input);
            ValidateOfferDates(input.ProposedStartDate, input.ValidThrough, today);
            var hadReservation = current.Offer.TransferHeadcountReservation();
            current.Offer.Amend(Now, actor.UserId);
            Record(actor, current.Offer, "Offer superseded by amendment", null);
            var amendment = new JobOffer(actor.CompanyId, current.Application.Id, current.Candidate.Id,
                current.Vacancy.Id, actor.UserId, Now);
            amendment.SetVersion(current.Offer.Version + 1);
            amendment.Configure(current.ManpowerRequest.DepartmentId, current.ManpowerRequest.PositionId,
                current.ManpowerRequest.EmploymentTypeId, current.Vacancy.WorkLocationId, input.ProposedStartDate,
                input.Compensation, input.Currency, input.BenefitsSummary, input.Terms, input.ValidThrough, today, Now, actor.UserId);
            if (hadReservation) amendment.MarkHeadcountReserved();
            offers.Add(amendment);
            Record(actor, amendment, "Offer amendment prepared", current.Offer.Number);
            return amendment.Id;
        }, ct);
        return await GetAsync(result, ct);
    }

    public async Task<JobOfferDetail> WithdrawAsync(Guid id, JobOfferActionInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(RecruitmentPermissions.OffersManage, true);
        var current = await offers.LoadAsync(actor.CompanyId, id, false, ct) ?? throw new KeyNotFoundException();
        RequireScope(assigned, current);
        var pending = current.Offer;
        var cancellingApproval = pending.Status == JobOfferStatus.PendingApproval && pending.ApprovalRequestId is not null;
        CheckVersion(pending.RowVersion, input.RowVersion);
        if (cancellingApproval && pending.ApprovalRequestId is Guid requestId &&
            pending.SubmissionKey is Guid submissionKey && pending.ApprovalApplicantEmployeeId is Guid applicant)
        {
            var cycle = new ApprovalSourceCycle(actor.CompanyId, JobOfferApprovalRegistration.Code, pending.Id,
                applicant, submissionKey, requestId);
            approvalAttempt.CancellationCycle = cycle;
            try
            {
                var status = await approvals.GetStatusAsync(cycle, ct)
                    ?? throw new InvalidOperationException("The centralized offer approval request could not be found.");
                if (status.Request.Status == ApprovalRequestStatus.Pending)
                {
                    try { await approvals.CancelAsync(cycle, ct); }
                    catch (InvalidOperationException)
                    {
                        var latest = await approvals.GetStatusAsync(cycle, ct);
                        if (latest?.Request.Status == ApprovalRequestStatus.Pending) throw;
                    }
                }
            }
            finally { approvalAttempt.CancellationCycle = null; }
        }
        await offers.WriteAsync(async () =>
        {
            var row = await offers.LoadAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            RequireScope(assigned, row);
            if (!cancellingApproval) CheckVersion(row.Offer.RowVersion, input.RowVersion);
            var reserved = row.Offer.HeadcountReserved;
            var changed = row.Offer.Status != JobOfferStatus.Withdrawn;
            if (changed)
                row.Offer.Withdraw(Now, actor.UserId);
            if (reserved)
            {
                row.Offer.ReleaseHeadcountReservation();
                row.Vacancy.ReleaseHeadcountReservation();
            }
            if (changed) Record(actor, row.Offer, "Offer withdrawn", null);
            return true;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task ExpireIfDueAsync(Guid companyId, Guid offerId, CancellationToken ct)
    {
        var company = await companies.EmployeeEmployerAsync(companyId, ct) ?? throw new KeyNotFoundException();
        var today = LocalDate(Now, company.TimeZone);
        await offers.WriteAsync(async () =>
        {
            var row = await offers.LoadAsync(companyId, offerId, true, ct);
            if (row is not { Offer.Status: JobOfferStatus.Issued } || row.Offer.ValidThrough >= today) return false;
            Expire(row, today);
            return true;
        }, ct);
    }

    public async Task<JobOfferCandidateView> CandidateOfferAsync(string companyCode, string? code, CancellationToken ct)
    {
        var employer = await companies.EmployerAsync(companyCode, ct) ?? throw new KeyNotFoundException();
        var access = await ExternalAccessAsync(employer.Id, code, false, ct);
        var row = await offers.LoadAsync(employer.Id, access.Offer.Id, false, ct) ?? throw new UnauthorizedAccessException();
        RequireExternalCandidate(row, access.Grant);
        var reasonRows = await settings.ListReferencesAsync(employer.Id, ReferenceKind.OfferDeclineReason, ct);
        return new(access.Grant.Reference, $"{row.Candidate.FirstName} {row.Candidate.LastName}", row.Vacancy.Title,
            row.Offer.Number, row.Offer.ProposedStartDate, row.Offer.Compensation, row.Offer.Currency,
            row.Offer.BenefitsSummary, row.Offer.Terms, row.Offer.ValidThrough, row.Offer.Status.ToString(),
            reasonRows.Where(item => item.IsActive).Select(item => new ManpowerOption(item.Id, item.Name)).ToArray());
    }

    public async Task<InternalJobOfferItem[]> MyOffersAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(CareersService.InternalPermission, false);
        if (actor.EmployeeId is not Guid employee) throw new UnauthorizedAccessException();
        var rows = await offers.EmployeeOffersAsync(actor.CompanyId, employee, ct);
        var employeeName = (await employees.EmployeesAsync(actor.CompanyId, [employee], ct))
            .SingleOrDefault(item => item.Id == employee)?.Name ?? "Internal employee";
        var reasons = (await settings.ListReferencesAsync(actor.CompanyId, ReferenceKind.OfferDeclineReason, ct))
            .Where(item => item.IsActive).Select(item => new ManpowerOption(item.Id, item.Name)).ToArray();
        return rows.Select(row => new InternalJobOfferItem(row.Offer.Id,
            new(row.Offer.Number, employeeName, row.Vacancy.Title,
                row.Offer.Number, row.Offer.ProposedStartDate, row.Offer.Compensation, row.Offer.Currency,
                row.Offer.BenefitsSummary, row.Offer.Terms, row.Offer.ValidThrough, row.Offer.Status.ToString(),
                reasons))).ToArray();
    }

    public async Task<JobOfferResponseReceipt> RespondExternalAsync(string companyCode, JobOfferResponseInput input,
        CancellationToken ct)
    {
        var employer = await companies.EmployerAsync(companyCode, ct) ?? throw new KeyNotFoundException();
        return await RespondAsync(employer.Id, input.AccessCode, null, input, employer.TimeZone, ct);
    }

    public async Task<JobOfferResponseReceipt> RespondInternalAsync(Guid id, JobOfferResponseInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(CareersService.InternalPermission, true);
        if (actor.EmployeeId is not Guid employee) throw new UnauthorizedAccessException();
        return await RespondAsync(actor.CompanyId, input.AccessCode, (id, employee), input, null, ct);
    }

    private async Task<JobOfferResponseReceipt> RespondAsync(Guid company, string? code,
        (Guid OfferId, Guid EmployeeId)? internalActor, JobOfferResponseInput input, string? timeZone, CancellationToken ct)
    {
        var token = internalActor.HasValue ? null : await ExternalAccessAsync(company, code, false, ct);
        var offerId = internalActor?.OfferId ?? token!.Offer.Id;
        return await offers.WriteAsync(async () =>
        {
            var row = await offers.LoadAsync(company, offerId, true, ct) ?? throw new UnauthorizedAccessException();
            if (internalActor.HasValue)
            {
                if (row.Candidate.EmployeeId != internalActor.Value.EmployeeId)
                    throw new UnauthorizedAccessException();
            }
            else RequireExternalCandidate(row, token!.Grant);
            if (row.Offer.Status == JobOfferStatus.Accepted && input.Accept ||
                row.Offer.Status == JobOfferStatus.Declined && !input.Accept &&
                    row.Offer.DeclineReasonId == input.DeclineReasonId)
                return new JobOfferResponseReceipt(row.Offer.Number, row.Offer.Status.ToString(),
                    row.Offer.RespondedAtUtc ?? throw new InvalidOperationException("The offer response timestamp is missing."));
            if (row.Offer.Status == JobOfferStatus.Expired)
                return new JobOfferResponseReceipt(row.Offer.Number, row.Offer.Status.ToString(),
                    row.Offer.RespondedAtUtc ?? throw new InvalidOperationException("The offer expiry timestamp is missing."));
            if (row.Offer.Status != JobOfferStatus.Issued) throw new InvalidOperationException("This offer is no longer awaiting a response.");
            var today = timeZone is null
                ? LocalDate(Now, (await companies.EmployeeEmployerAsync(company, ct) ?? throw new KeyNotFoundException()).TimeZone)
                : LocalDate(Now, timeZone);
            if (row.Offer.ValidThrough < today)
            {
                Expire(row, today);
                return new JobOfferResponseReceipt(row.Offer.Number, row.Offer.Status.ToString(), Now);
            }
            if (!input.Accept && (input.DeclineReasonId is not Guid reasonId ||
                await offers.DeclineReasonAsync(company, reasonId, ct) is not { IsActive: true }))
                throw new ArgumentException("Choose an active offer decline reason for this company.");
            row.Offer.Respond(input.Accept, input.DeclineReasonId, today, Now);
            if (input.Accept)
            {
                var previousStage = row.Application.CurrentStageId;
                row.Application.AcceptOffer(Now);
                if (token is not null)
                {
                    var grant = await offers.AccessGrantForApplicationAsync(company, row.Application.Id, true, ct)
                        ?? throw new UnauthorizedAccessException();
                    if (grant.Id != token.Grant.Id) throw new UnauthorizedAccessException();
                    grant.ExtendForPreEmployment(Now.AddDays(30), Now);
                }
                offers.Add(new ApplicationActivity(Guid.NewGuid(), company, row.Application.Id,
                    "Job offer accepted", previousStage, row.Application.CurrentStageId,
                    null, null, row.Application.RecruiterEmployeeId, row.Offer.Number, Guid.Empty, Now));
            }
            else
            {
                row.Application.DeclineOffer(input.DeclineReasonId!.Value, Now);
                ReleaseReservation(row.Offer, row.Vacancy);
                offers.Add(new ApplicationActivity(Guid.NewGuid(), company, row.Application.Id,
                    "Job offer declined", row.Application.CurrentStageId, row.Application.CurrentStageId,
                    ApplicationOutcome.OfferDeclined, row.Offer.DeclineReasonId, row.Application.RecruiterEmployeeId,
                    row.Offer.Number, Guid.Empty, Now));
            }
            RecordCandidateResponse(row, input.Accept ? "Offer accepted" : "Offer declined",
                row.Offer.DeclineReasonId?.ToString());
            return new JobOfferResponseReceipt(row.Offer.Number, row.Offer.Status.ToString(), Now);
        }, ct);
    }

    private async Task<JobOfferDetail> DetailAsync(JobOfferRow row, bool includeApproval, CancellationToken ct)
    {
        var canReadCompensation = CanReadCompensation(row.Offer.CompanyId);
        var names = row.Candidate.EmployeeId is Guid employee
            ? await employees.EmployeesAsync(row.Offer.CompanyId, [employee], ct)
            : [];
        var name = row.Candidate.EmployeeId is Guid id
            ? names.SingleOrDefault()?.Name ?? "Internal employee"
            : $"{row.Candidate.FirstName} {row.Candidate.LastName}";
        var item = Describe(row, name, canReadCompensation);
        ApprovalConsumerStatus? approval = null;
        if (includeApproval && row.Offer.SubmissionKey.HasValue &&
            row.Offer.ApprovalApplicantEmployeeId.HasValue)
            approval = await approvals.GetStatusAsync(JobOfferApprovalProcessor.Cycle(row.Offer), ct);
        var history = await offers.HistoryAsync(row.Offer.CompanyId, row.Offer.Id, ct);
        if (!canReadCompensation)
            history = history.Select(entry => entry with { Compensation = 0, Currency = "" }).ToArray();
        return new(item, history, approval);
    }

    private async Task<JobOfferItem[]> DescribeMany(Guid company, JobOfferRow[] rows, bool canReadCompensation, CancellationToken ct)
    {
        var employeeIds = rows.Select(row => row.Candidate.EmployeeId).OfType<Guid>().Distinct().ToArray();
        var roster = employeeIds.Length == 0 ? new Dictionary<Guid, string>() :
            (await employees.EmployeesAsync(company, employeeIds, ct)).ToDictionary(item => item.Id, item => item.Name);
        return rows.Select(row => Describe(row, CandidateName(row.Candidate, roster), canReadCompensation)).ToArray();
    }

    private static JobOfferItem Describe(JobOfferRow row, string candidateName, bool canReadCompensation) =>
        new(row.Offer.Id, row.Offer.ApplicationId, row.Offer.CandidateId, row.Offer.VacancyId, row.Offer.Number,
            row.Offer.Version, candidateName, row.Vacancy.Title, row.Offer.DepartmentId, row.Offer.PositionId,
            row.Offer.EmploymentTypeId, row.Offer.WorkLocationId, row.Offer.ProposedStartDate,
            canReadCompensation ? row.Offer.Compensation : null, canReadCompensation ? row.Offer.Currency : null,
            canReadCompensation ? row.Offer.BenefitsSummary : "", canReadCompensation ? row.Offer.Terms : "",
            row.Offer.ValidThrough, row.Offer.Status.ToString(),
            row.Offer.IssuedAtUtc, row.Offer.RespondedAtUtc, row.Offer.ApprovalRequestId, row.Offer.DeclineReasonId,
            row.Offer.LastApprovalError, row.Offer.RowVersion);

    private (RecruitmentActor Actor, Guid? Assigned) Require(string permission, bool write)
    {
        var actor = access.RequireCompany(permission, write);
        if (!access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CandidatesRead))
            throw new UnauthorizedAccessException();
        return (actor, access.HasCompanyWidePermission(actor.CompanyId, permission)
            ? null : actor.EmployeeId ?? throw new UnauthorizedAccessException());
    }

    private async Task<JobOfferAccessRow> ExternalAccessAsync(Guid company, string? code, bool track, CancellationToken ct)
    {
        if (code is not { Length: 64 } || !code.All(char.IsAsciiHexDigit))
            throw new UnauthorizedAccessException();
        return await offers.AccessAsync(company, Hash(code), Now, track, ct) ?? throw new UnauthorizedAccessException();
    }

    private static void RequireExternalCandidate(JobOfferRow row, CareerAccessGrant grant)
    {
        if (grant.ApplicationId != row.Application.Id || row.Candidate.EmployeeId.HasValue ||
            row.Candidate.Disposition != CandidateDisposition.Active)
            throw new UnauthorizedAccessException();
    }

    private static string CandidateName(Candidate candidate, IReadOnlyDictionary<Guid, string> roster) =>
        candidate.EmployeeId is Guid employee ? roster.GetValueOrDefault(employee, "Internal employee")
            : $"{candidate.FirstName} {candidate.LastName}";

    private static bool InScope(Guid? assigned, Guid? recruiter, Guid? manager) =>
        !assigned.HasValue || assigned == recruiter || assigned == manager;

    private static void RequireScope(Guid? assigned, JobOfferRow row)
    {
        if (!InScope(assigned, row.Application.RecruiterEmployeeId, row.Vacancy.HiringManagerId))
            throw new KeyNotFoundException();
    }

    private bool CanReadCompensation(Guid company) =>
        access.HasCompanyPermission(company, RecruitmentPermissions.CompensationRead) ||
        access.HasCompanyPermission(company, RecruitmentPermissions.CompensationManage);

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is not { Length: 8 } || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Offer changed. Reload and try again.");
    }

    private static void ValidateTerms(ManpowerRequest request, JobOfferInput input)
    {
        var code = input.Currency?.Trim().ToUpperInvariant();
        if (input.ProposedStartDate == default || input.ValidThrough == default ||
            input.Compensation < 0 || string.IsNullOrWhiteSpace(code) || code.Length != 3 ||
            request.Currency is not null && (code != request.Currency ||
                input.Compensation < request.CompensationMin || input.Compensation > request.CompensationMax))
            throw new ArgumentException("Offer compensation must use the approved currency and stay within the authorized range.");
    }

    private static void ValidateOfferDates(DateOnly proposedStartDate, DateOnly validThrough, DateOnly today)
    {
        if (proposedStartDate < today)
            throw new ArgumentException("The proposed start date must be today or later in the company time zone.");
        if (validThrough < today || validThrough < proposedStartDate)
            throw new ArgumentException("The offer must be valid through its proposed start date.");
    }

    private void Record(RecruitmentActor actor, JobOffer offer, string action, string? note) =>
        offers.Add(new JobOfferHistory(Guid.NewGuid(), actor.CompanyId, offer.Id, offer.Version, action, offer.Status,
            offer.ProposedStartDate, offer.Compensation, offer.Currency, offer.ValidThrough, note, actor.UserId, Now));

    private void RecordCandidateResponse(JobOfferRow row, string action, string? note) =>
        offers.Add(new JobOfferHistory(Guid.NewGuid(), row.Offer.CompanyId, row.Offer.Id, row.Offer.Version, action,
            row.Offer.Status, row.Offer.ProposedStartDate, row.Offer.Compensation, row.Offer.Currency,
            row.Offer.ValidThrough, note, null, Now));

    private async Task<ExternalOfferDelivery?> RenewExternalAccessAsync(JobOfferRow row, CareerEmployer company,
        CancellationToken ct)
    {
        if (row.Candidate.EmployeeId.HasValue) return null;
        if (!email.Enabled) throw new InvalidOperationException("External offer email is not configured; the offer cannot be issued.");
        var grant = await offers.AccessGrantForApplicationAsync(company.Id, row.Application.Id, true, ct)
            ?? throw new InvalidOperationException("The external applicant has no verified access grant for this application.");
        if (string.IsNullOrWhiteSpace(grant.VerifiedEmail))
            throw new InvalidOperationException("The applicant's verified contact email is unavailable for the offer.");
        var accessCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        grant.RenewForOffer(Hash(accessCode), AccessExpiresAt(row.Offer.ValidThrough, company.TimeZone), Now);
        return new(grant.VerifiedEmail, accessCode, row.Offer.Number, row.Offer.ValidThrough);
    }

    private async Task SendOfferNotificationAsync(string companyCode, ExternalOfferDelivery delivery, CancellationToken ct)
    {
        if (!await email.SendOfferAsync(delivery.Recipient, companyCode, delivery.Number, delivery.ValidThrough,
                delivery.AccessCode, ct))
            throw new InvalidOperationException("The offer was saved, but its email could not be delivered. Reload it and use Resend notification.");
    }

    private void Expire(JobOfferRow row, DateOnly today)
    {
        var now = Now;
        row.Offer.Expire(today, now);
        ReleaseReservation(row.Offer, row.Vacancy);
        row.Application.ExpireOffer(now);
        RecordCandidateResponse(row, "Offer expired", null);
        offers.Add(new ApplicationActivity(Guid.NewGuid(), row.Offer.CompanyId, row.Application.Id,
            "Job offer expired", row.Application.CurrentStageId, row.Application.CurrentStageId,
            ApplicationOutcome.OfferExpired, null, row.Application.RecruiterEmployeeId,
            row.Offer.Number, Guid.Empty, now));
    }

    private static void ReleaseReservation(JobOffer offer, Vacancy vacancy)
    {
        if (!offer.HeadcountReserved) return;
        offer.ReleaseHeadcountReservation();
        vacancy.ReleaseHeadcountReservation();
    }

    private static DateOnly LocalDate(DateTime utc, string timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc),
            TimeZoneInfo.FindSystemTimeZoneById(timeZone)));

    private static DateTime AccessExpiresAt(DateOnly validThrough, string timeZone)
    {
        if (validThrough == DateOnly.MaxValue) throw new ArgumentException("Offer validity date is out of range.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var local = DateTime.SpecifyKind(validThrough.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Min() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).UtcDateTime;
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token.ToUpperInvariant())));
}

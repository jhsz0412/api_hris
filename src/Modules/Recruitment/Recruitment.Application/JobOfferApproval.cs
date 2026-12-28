using Approvals.Application;
using Approvals.Domain;
using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class JobOfferApprovalAttempt
{
    internal ApprovalSourceCycle? Cycle { get; set; }
    internal ApprovalSourceCycle? CancellationCycle { get; set; }
}

public sealed class JobOfferApprovalRegistration : IApprovalConsumerRegistration
{
    public const string Code = "RECRUITMENT_JOB_OFFER";
    public string ApplicationTypeCode => Code;
}

public sealed class JobOfferApprovalSource(IJobOfferRepository offers, IRecruitmentAccess access,
    JobOfferApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public string ApplicationTypeCode => JobOfferApprovalRegistration.Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var row = await offers.LoadAsync(companyId, sourceRecordId, false, ct);
        if (row?.Offer.SubmissionKey is not Guid key || row.Offer.ApprovalApplicantEmployeeId is not Guid applicant)
            return null;
        if (attempt.Cycle is { } saved && saved.CompanyId == companyId && saved.SourceRecordId == sourceRecordId &&
            saved.SubmissionKey == key)
            return new(companyId, sourceRecordId, applicant,
                row.Offer.Status == JobOfferStatus.PendingApproval && !row.Offer.ApprovalRequestId.HasValue,
                row.Offer.SubmittedByUserId, applicant);
        var canCancel = attempt.CancellationCycle is { } cancellation &&
            cancellation.CompanyId == companyId && cancellation.SourceRecordId == sourceRecordId &&
            cancellation.SubmissionKey == key && cancellation.ApplicantEmployeeId == applicant &&
            row.Offer.ApprovalRequestId == cancellation.CorrelationId;
        foreach (var permission in new[] { RecruitmentPermissions.OffersRead, RecruitmentPermissions.OffersManage })
        {
            try
            {
                var actor = access.RequireCompany(permission, false);
                if (actor.CompanyId == companyId && access.HasCompanyPermission(companyId, RecruitmentPermissions.CandidatesRead) &&
                    (access.HasCompanyWidePermission(companyId, permission) ||
                     actor.EmployeeId is Guid employee && (row.Application.RecruiterEmployeeId == employee ||
                         row.Vacancy.HiringManagerId == employee)))
                    return new(companyId, sourceRecordId, applicant,
                        row.Offer.Status == JobOfferStatus.PendingApproval && !row.Offer.ApprovalRequestId.HasValue,
                        actor.UserId, actor.EmployeeId, canCancel);
            }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }
}

public sealed class JobOfferApprovalProcessor(IJobOfferRepository offers, IApprovalConsumerService approvals,
    JobOfferApprovalAttempt attempt, TimeProvider clock)
{
    public async Task ProcessAsync(Guid companyId, Guid offerId, CancellationToken ct)
    {
        var row = await offers.LoadAsync(companyId, offerId, false, ct);
        if (row is not { Offer.Status: JobOfferStatus.PendingApproval, Offer.NextAttemptUtc: not null } ||
            row.Offer.SubmissionKey is not Guid key || row.Offer.ApprovalApplicantEmployeeId is not Guid applicant)
            return;
        var cycle = Cycle(row.Offer);
        attempt.Cycle = cycle;
        try
        {
            var status = await approvals.GetStatusAsync(cycle, ct);
            var receipt = status?.Request ?? (await approvals.SubmitAsync(new(companyId,
                JobOfferApprovalRegistration.Code, offerId, applicant, key), ct)).Request;
            await offers.WriteAsync(async () =>
            {
                var active = await offers.LoadAsync(companyId, offerId, true, ct);
                if (active is not { Offer.Status: JobOfferStatus.PendingApproval } ||
                    active.Offer.SubmissionKey != key) return false;
                active.Offer.AttachApproval(receipt.RequestId, receipt.WorkflowVersion);
                Record(active.Offer, "Offer approval started", receipt.RequestId, clock.GetUtcNow().UtcDateTime);
                return true;
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await offers.WriteAsync(async () =>
            {
                var active = await offers.LoadAsync(companyId, offerId, true, ct);
                if (active is not { Offer.Status: JobOfferStatus.PendingApproval } ||
                    active.Offer.SubmissionKey != key || active.Offer.ApprovalRequestId.HasValue) return false;
                active.Offer.ApprovalUnavailable(error.Message, clock.GetUtcNow().UtcDateTime);
                Record(active.Offer, "Offer approval unavailable", null, clock.GetUtcNow().UtcDateTime);
                return true;
            }, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await offers.WriteAsync(async () =>
            {
                var active = await offers.LoadAsync(companyId, offerId, true, ct);
                if (active is not { Offer.Status: JobOfferStatus.PendingApproval } ||
                    active.Offer.SubmissionKey != key || active.Offer.ApprovalRequestId.HasValue) return false;
                active.Offer.ScheduleRetry(clock.GetUtcNow().UtcDateTime);
                return true;
            }, ct);
            throw;
        }
        finally { attempt.Cycle = null; }
    }

    internal static ApprovalSourceCycle Cycle(JobOffer offer) =>
        new(offer.CompanyId, JobOfferApprovalRegistration.Code, offer.Id,
            offer.ApprovalApplicantEmployeeId ?? throw new InvalidOperationException("The offer approval applicant is missing."),
            offer.SubmissionKey ?? throw new InvalidOperationException("The offer approval cycle is missing."));

    private void Record(JobOffer offer, string action, Guid? request, DateTime now) =>
        offers.Add(new JobOfferHistory(Guid.NewGuid(), offer.CompanyId, offer.Id, offer.Version, action,
            offer.Status, offer.ProposedStartDate, offer.Compensation, offer.Currency, offer.ValidThrough,
            request?.ToString(), offer.SubmittedByUserId, now));
}

public sealed class JobOfferApprovalOutcomeHandler(IJobOfferRepository offers, TimeProvider clock) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => JobOfferApprovalRegistration.Code;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid job offer approval outcome.");
        return offers.WriteAsync(async () =>
        {
            if (await offers.HasReceiptAsync(outcome.CompanyId, outcome.EventId, ct)) return false;
            var row = await offers.LoadAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            var offer = row?.Offer;
            if (row is null || offer is null || offer.ApprovalApplicantEmployeeId != outcome.ApplicantEmployeeId ||
                offer.SubmissionKey != outcome.SubmissionKey || offer.ApprovalRequestId != outcome.RequestId)
                throw new InvalidOperationException("The approval outcome does not match the job offer.");
            var now = clock.GetUtcNow().UtcDateTime;
            if (offer.Status == JobOfferStatus.PendingApproval)
            {
                offer.CompleteApproval(outcome.RequestId, outcome.Outcome == ApprovalOutcome.Approved,
                    outcome.Outcome == ApprovalOutcome.Cancelled);
                offers.Add(new JobOfferHistory(Guid.NewGuid(), offer.CompanyId, offer.Id, offer.Version,
                    outcome.Outcome switch
                    {
                        ApprovalOutcome.Approved => "Offer approval completed",
                        ApprovalOutcome.Rejected => "Offer approval rejected",
                        ApprovalOutcome.Cancelled => "Offer approval cancelled",
                        _ => throw new ArgumentException("Unknown job offer approval outcome.")
                    }, offer.Status, offer.ProposedStartDate, offer.Compensation, offer.Currency,
                    offer.ValidThrough, null, null, outcome.OccurredAtUtc));
            }
            else if (offer.Status is not JobOfferStatus.Withdrawn)
                throw new InvalidOperationException("The job offer is not awaiting this approval outcome.");
            offers.Add(new JobOfferOutcomeReceipt(outcome.CompanyId, outcome.EventId, offer.Id, now));
            return true;
        }, ct);
    }
}

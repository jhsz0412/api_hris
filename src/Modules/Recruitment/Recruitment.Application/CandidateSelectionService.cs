using Approvals.Application;
using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class CandidateSelectionService(IRecruitmentAccess access, IRecruitmentSelectionRepository selections,
    IInterviewRepository interviews, IRecruitmentAssessmentRepository assessments,
    ICandidateEmploymentDirectory employees, ICareersDirectory companies, IApprovalConsumerService approvals,
    CandidateSelectionApprovalProcessor processor, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<SelectionWorkspaceOptions> OptionsAsync(CancellationToken ct)
    {
        var (actor, assigned) = Require(false);
        var company = await companies.EmployeeEmployerAsync(actor.CompanyId, ct) ?? throw new KeyNotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, zone));
        var canReadCompensation = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationRead) ||
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage);
        var vacancies = (await selections.VacanciesAsync(actor.CompanyId, ct))
            .Where(row => InScope(assigned, row.Vacancy.RecruiterId, row.Vacancy.HiringManagerId))
            .Select(row => new SelectionVacancyOption(row.Vacancy.Id, row.Vacancy.Number, row.Vacancy.Title,
                row.Vacancy.Headcount, row.Vacancy.Remaining, row.ManpowerRequest.DepartmentId,
                row.ManpowerRequest.PositionId, row.ManpowerRequest.EmploymentTypeId,
                row.ManpowerRequest.TargetHiringDate, canReadCompensation ? row.ManpowerRequest.CompensationMin : null,
                canReadCompensation ? row.ManpowerRequest.CompensationMax : null,
                canReadCompensation ? row.ManpowerRequest.Currency : null)).ToArray();
        return new(vacancies,
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage),
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.InterviewsRead) &&
                access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.InterviewEvaluationsRead),
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsRead) &&
                access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive),
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsRead) &&
                access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive), today);
    }

    public async Task<SelectionComparison[]> CompareAsync(Guid vacancyId, int offset, CancellationToken ct)
    {
        var (actor, assigned) = Require(false);
        if (vacancyId == Guid.Empty || offset < 0) throw new ArgumentException("Choose a vacancy and a nonnegative offset.");
        var rows = (await selections.ApplicantsAsync(actor.CompanyId, vacancyId, assigned, ct))
            .Where(row => row.Application.CanSelect())
            .Skip(offset).Take(100).ToArray();
        var applicationIds = rows.Select(row => row.Application.Id).ToArray();
        if (applicationIds.Length == 0) return [];
        var names = await CandidateNamesAsync(actor.CompanyId, rows, ct);
        var existing = (await selections.ForApplicationsAsync(actor.CompanyId, applicationIds, ct))
            .ToDictionary(item => item.ApplicationId);
        var interviewRows = await interviews.SelectionInterviewsAsync(actor.CompanyId, applicationIds, ct);
        var canReadInterviews = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.InterviewsRead) &&
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.InterviewEvaluationsRead);
        var interviewEvaluations = canReadInterviews
            ? await interviews.SelectionEvaluationsAsync(actor.CompanyId, applicationIds, ct) : [];
        var assessmentRows = await assessments.AssessmentsForApplicationsAsync(actor.CompanyId, applicationIds, ct);
        var verificationRows = await assessments.VerificationsForApplicationsAsync(actor.CompanyId, applicationIds, ct);
        var canReadAssessment = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsRead) &&
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.AssessmentsSensitive);
        var canReadVerification = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsRead) &&
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.VerificationsSensitive);
        var canReadCompensation = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationRead) ||
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage);
        return rows.Select(row =>
        {
            var applicationId = row.Application.Id;
            var interviewEvaluationsForApplication = interviewEvaluations.Where(item => item.ApplicationId == applicationId).ToArray();
            var assessmentsForApplication = assessmentRows.Where(item => item.ApplicationId == applicationId).ToArray();
            var verificationsForApplication = verificationRows.Where(item => item.ApplicationId == applicationId).ToArray();
            var assessmentScores = assessmentsForApplication.Where(item => item.Score.HasValue)
                .Select(item => item.Score!.Value).ToArray();
            return new SelectionComparison(applicationId, row.Application.Number, row.Candidate.Id,
                CandidateName(row.Candidate, names), row.Vacancy.Title, row.Application.CurrentStage().Name,
                row.Application.ScreeningRecommendation,
                interviewRows.Count(item => item.ApplicationId == applicationId),
                interviewEvaluationsForApplication.Select(item => item.Recommendation.ToString()).ToArray(),
                interviewEvaluationsForApplication.Length == 0 ? null :
                    interviewEvaluationsForApplication.Average(item => item.AverageRating),
                assessmentsForApplication.Length,
                assessmentsForApplication.Count(item => item.Status is CandidateAssessmentStatus.Completed or
                    CandidateAssessmentStatus.Passed or CandidateAssessmentStatus.Failed),
                canReadAssessment ? assessmentsForApplication.Count(item => item.Status == CandidateAssessmentStatus.Passed) : null,
                canReadAssessment && assessmentScores.Length > 0 ? assessmentScores.Average() : null,
                verificationsForApplication.Length,
                verificationsForApplication.Count(item => item.Status is CandidateVerificationStatus.Verified or CandidateVerificationStatus.Concern),
                canReadVerification ? verificationsForApplication.Count(item => item.Status == CandidateVerificationStatus.Concern) : null,
                row.Application.SelectionApprovalRequired,
                existing.TryGetValue(applicationId, out var selection)
                    ? Describe(selection, row, names, canReadCompensation) : null,
                row.Application.RowVersion);
        }).ToArray();
    }

    public async Task<CandidateSelectionItem[]> ListAsync(CandidateSelectionFilter filter, CancellationToken ct)
    {
        var (actor, assigned) = Require(false);
        if (filter.VacancyId == Guid.Empty || filter.Offset < 0)
            throw new ArgumentException("Choose a vacancy and a nonnegative offset.");
        var rows = await selections.ListAsync(actor.CompanyId, filter.VacancyId, assigned, filter.Offset, ct);
        var names = await CandidateNamesAsync(actor.CompanyId, rows.Select(row => row.Applicant).ToArray(), ct);
        var canReadCompensation = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationRead) ||
            access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage);
        return rows.Select(row => Describe(row.Selection, row.Applicant, names, canReadCompensation)).ToArray();
    }

    public async Task<CandidateSelectionDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var (actor, assigned) = Require(false);
        return await DetailAsync(actor.CompanyId, id, assigned, true, ct);
    }

    public async Task<CandidateSelectionDetail> SaveAsync(CandidateSelectionInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(true);
        var application = await selections.ApplicantAsync(actor.CompanyId, input.ApplicationId, false, ct)
            ?? throw new KeyNotFoundException();
        EnsureCanSelect(application, assigned);
        var canEditCompensation = access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CompensationManage);
        if (input.ProposedCompensation.HasValue)
        {
            if (!canEditCompensation)
                throw new UnauthorizedAccessException("Compensation management permission is required to propose compensation.");
            ValidateCompensation(application.ManpowerRequest, input.ProposedCompensation.Value, input.Currency);
        }
        var saved = await selections.WriteAsync(async () =>
        {
            var current = await selections.ApplicantAsync(actor.CompanyId, input.ApplicationId, true, ct)
                ?? throw new KeyNotFoundException();
            EnsureCanSelect(current, assigned);
            var selection = await selections.ForApplicationAsync(actor.CompanyId, input.ApplicationId, true, ct);
            if (selection is null)
            {
                if (input.RowVersion is not null) throw new InvalidOperationException("Reload the candidate selection.");
                selection = new CandidateSelection(actor.CompanyId, input.ApplicationId, actor.UserId, Now);
                var amount = canEditCompensation ? input.ProposedCompensation : null;
                var currency = canEditCompensation ? input.Currency : null;
                selection.Configure(input.Role, input.RecruiterRecommendation, input.HiringManagerRecommendation,
                    input.Justification, input.ProposedStartDate, amount, currency, actor.UserId, Now);
                selections.Add(selection);
            }
            else
            {
                selection.CheckVersion(input.RowVersion);
                var amount = canEditCompensation ? input.ProposedCompensation : selection.ProposedCompensation;
                var currency = canEditCompensation ? input.Currency : selection.Currency;
                selection.Configure(input.Role, input.RecruiterRecommendation, input.HiringManagerRecommendation,
                    input.Justification, input.ProposedStartDate, amount, currency, actor.UserId, Now);
            }
            var action = selection.Role == CandidateSelectionRole.Alternate ? "Alternate candidate identified" : "Selection recommendation saved";
            selections.Add(CandidateSelectionApprovalProcessor.History(selection, action, null, actor.UserId, null, Now));
            selections.Add(new ApplicationActivity(Guid.NewGuid(), actor.CompanyId, input.ApplicationId, action,
                current.Application.CurrentStageId, current.Application.CurrentStageId, null, null,
                current.Application.RecruiterEmployeeId, null, actor.UserId, Now));
            return selection.Id;
        }, ct);
        return await DetailAsync(actor.CompanyId, saved, assigned, false, ct);
    }

    public async Task<CandidateSelectionDetail> SubmitAsync(Guid id, CandidateSelectionSubmitInput input, CancellationToken ct)
    {
        var (actor, assigned) = Require(true);
        var requiresApproval = false;
        await selections.WriteAsync(async () =>
        {
            var row = await selections.LoadAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
            if (!InScope(assigned, row.Applicant.Application.RecruiterEmployeeId, row.Applicant.Vacancy.HiringManagerId))
                throw new KeyNotFoundException();
            row.Selection.CheckVersion(input.RowVersion);
            EnsureCanSelect(row.Applicant, assigned);
            if (row.Applicant.Vacancy.HiringManagerId is not Guid hiringManager)
                throw new InvalidOperationException("Assign a hiring manager before final selection.");
            if ((await employees.EmployeesAsync(actor.CompanyId, [hiringManager], ct)).SingleOrDefault() is not { Eligible: true })
                throw new InvalidOperationException("The assigned hiring manager is not an eligible company employee.");
            if (row.Applicant.Vacancy.Status is not (VacancyStatus.Open or VacancyStatus.OnHold))
                throw new InvalidOperationException("Final selection requires an open or on-hold vacancy.");
            if (row.Applicant.Vacancy.Remaining <= 0)
                throw new InvalidOperationException("No approved vacancy headcount remains for this selection.");
            requiresApproval = row.Applicant.Application.SelectionApprovalRequired;
            row.Selection.Submit(Guid.NewGuid(), hiringManager, actor.UserId, requiresApproval, Now);
            if (!requiresApproval)
            {
                var from = row.Applicant.Application.CurrentStageId;
                row.Applicant.Vacancy.ReserveHeadcount();
                row.Applicant.Application.Select(Now);
                selections.Add(new ApplicationActivity(Guid.NewGuid(), actor.CompanyId, row.Selection.ApplicationId,
                    "Final candidate selected", from, row.Applicant.Application.CurrentStageId, null, null,
                    row.Applicant.Application.RecruiterEmployeeId, "Final selection authorized without an approval workflow.",
                    actor.UserId, Now));
            }
            selections.Add(CandidateSelectionApprovalProcessor.History(row.Selection,
                requiresApproval ? "Submitted for final selection approval" : "Final selection authorized",
                null, actor.UserId, null, Now));
            return true;
        }, ct);
        if (requiresApproval) await processor.ProcessAsync(actor.CompanyId, id, ct);
        var result = await DetailAsync(actor.CompanyId, id, assigned, false, ct);
        if (result.Selection.LastApprovalError is { Length: > 0 } error)
            throw new ApprovalSubmissionRejectedException(error);
        return result;
    }

    private (RecruitmentActor Actor, Guid? AssignedEmployee) Require(bool write)
    {
        var permission = write ? RecruitmentPermissions.SelectionsManage : RecruitmentPermissions.SelectionsRead;
        var actor = access.RequireCompany(permission, write);
        if (!access.HasCompanyPermission(actor.CompanyId, RecruitmentPermissions.CandidatesRead))
            throw new UnauthorizedAccessException();
        return (actor, access.HasCompanyWidePermission(actor.CompanyId, permission)
            ? null : actor.EmployeeId ?? throw new UnauthorizedAccessException());
    }

    private async Task<CandidateSelectionDetail> DetailAsync(Guid company, Guid id, Guid? assigned,
        bool includeApproval, CancellationToken ct)
    {
        var row = await selections.LoadAsync(company, id, false, ct) ?? throw new KeyNotFoundException();
        if (!InScope(assigned, row.Applicant.Application.RecruiterEmployeeId, row.Applicant.Vacancy.HiringManagerId))
            throw new KeyNotFoundException();
        var names = await CandidateNamesAsync(company, [row.Applicant], ct);
        var canReadCompensation = access.HasCompanyPermission(company, RecruitmentPermissions.CompensationRead) ||
            access.HasCompanyPermission(company, RecruitmentPermissions.CompensationManage);
        var item = Describe(row.Selection, row.Applicant, names, canReadCompensation);
        ApprovalConsumerStatus? approval = null;
        if (includeApproval && row.Selection.ApprovalRequestId.HasValue && row.Selection.SubmissionKey.HasValue &&
            row.Selection.ApplicantEmployeeId.HasValue)
            approval = await approvals.GetStatusAsync(CandidateSelectionApprovalProcessor.Cycle(row.Selection), ct);
        var history = await selections.HistoryAsync(company, id, ct);
        if (!canReadCompensation)
            history = history.Select(entry => entry with { ProposedCompensation = null, Currency = null }).ToArray();
        return new(item, history, approval);
    }

    private static void EnsureCanSelect(SelectionApplicantRow row, Guid? assigned)
    {
        if (!InScope(assigned, row.Application.RecruiterEmployeeId, row.Vacancy.HiringManagerId))
            throw new KeyNotFoundException();
        if (!row.Application.CanSelect() || row.Candidate.Disposition != CandidateDisposition.Active ||
            !row.Candidate.RecruitmentConsent)
            throw new InvalidOperationException("Final selection requires an active, consented application immediately before its configured Selected stage.");
    }

    private static bool InScope(Guid? assigned, Guid? recruiter, Guid? hiringManager) =>
        !assigned.HasValue || recruiter == assigned || hiringManager == assigned;

    private async Task<Dictionary<Guid, string>> CandidateNamesAsync(Guid company, SelectionApplicantRow[] rows,
        CancellationToken ct)
    {
        var ids = rows.Select(row => row.Candidate.EmployeeId).OfType<Guid>().Distinct().ToArray();
        return ids.Length == 0 ? [] : (await employees.EmployeesAsync(company, ids, ct))
            .ToDictionary(item => item.Id, item => item.Name);
    }

    private static string CandidateName(Candidate candidate, IReadOnlyDictionary<Guid, string> names) =>
        candidate.EmployeeId is Guid employee ? names.GetValueOrDefault(employee, "Internal employee")
            : $"{candidate.FirstName} {candidate.LastName}";

    private static CandidateSelectionItem Describe(CandidateSelection selection, SelectionApplicantRow row,
        IReadOnlyDictionary<Guid, string> names, bool canReadCompensation) =>
        new(selection.Id, selection.ApplicationId, row.Application.Number, row.Candidate.Id,
            CandidateName(row.Candidate, names), row.Vacancy.Id, row.Vacancy.Title, selection.Role,
            selection.RecruiterRecommendation, selection.HiringManagerRecommendation, selection.Justification,
            selection.ProposedStartDate, canReadCompensation ? selection.ProposedCompensation : null,
            canReadCompensation ? selection.Currency : null, selection.Status.ToString(),
            selection.LastApprovalError, selection.ApprovalRequestId, selection.ApprovalWorkflowVersion,
            selection.CreatedAtUtc, selection.CompletedAtUtc, selection.RowVersion);

    private static void ValidateCompensation(ManpowerRequest request, decimal amount, string? currency)
    {
        var code = currency?.Trim().ToUpperInvariant();
        if (request.CompensationMin.HasValue && request.CompensationMax.HasValue &&
            (code != request.Currency || amount < request.CompensationMin || amount > request.CompensationMax))
            throw new ArgumentException("Proposed compensation must use the approved currency and stay within the approved range.");
    }
}

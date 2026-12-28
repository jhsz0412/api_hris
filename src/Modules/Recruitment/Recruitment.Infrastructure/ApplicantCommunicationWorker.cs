using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Recruitment.Application;
using Recruitment.Domain;
using Recruitment.Infrastructure.Persistence;

namespace Recruitment.Infrastructure;

internal sealed class ApplicantCommunicationWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<ApplicantCommunicationWorker> logger) : BackgroundService
{
    private const int MaximumAttempts = 8;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Recruitment applicant communication processing failed.");
            }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private async Task ProcessBatchAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        var email = scope.ServiceProvider.GetRequiredService<ICareerEmail>();
        if (!email.Enabled) return;

        var now = clock.GetUtcNow().UtcDateTime;
        var ids = await db.ApplicantCommunications.AsNoTracking()
            .Where(item => item.SentAtUtc == null && item.SuppressedAtUtc == null && item.FailedAtUtc == null &&
                item.NextAttemptAtUtc <= now && (item.LeaseUntilUtc == null || item.LeaseUntilUtc <= now))
            .OrderBy(item => item.NextAttemptAtUtc).ThenBy(item => item.Id)
            .Select(item => item.Id).Take(20).ToArrayAsync(ct);

        foreach (var id in ids)
        {
            var claimed = await db.ApplicantCommunications.Where(item => item.Id == id && item.SentAtUtc == null &&
                    item.SuppressedAtUtc == null && item.FailedAtUtc == null && item.NextAttemptAtUtc <= now &&
                    (item.LeaseUntilUtc == null || item.LeaseUntilUtc <= now))
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.LeaseUntilUtc, now.AddMinutes(5)), ct);
            if (claimed == 0) continue;

            db.ChangeTracker.Clear();
            var notice = await db.ApplicantCommunications.SingleOrDefaultAsync(item => item.Id == id, ct);
            if (notice is null) continue;
            try
            {
                var context = await (from candidate in db.Candidates.AsNoTracking()
                    join application in db.JobApplications.AsNoTracking()
                        on new { candidate.CompanyId, Id = notice.ApplicationId }
                        equals new { application.CompanyId, application.Id }
                    join vacancy in db.Vacancies.AsNoTracking()
                        on new { application.CompanyId, Id = application.VacancyId }
                        equals new { vacancy.CompanyId, vacancy.Id }
                    where candidate.CompanyId == notice.CompanyId && candidate.Id == notice.CandidateId
                    select new { Candidate = candidate, Application = application, Vacancy = vacancy })
                    .SingleOrDefaultAsync(ct);

                if (context is null || context.Candidate.EmployeeId.HasValue ||
                    !context.Candidate.RecruitmentConsent || context.Candidate.EmailVerifiedAtUtc is null ||
                    context.Candidate.Email is null || context.Candidate.DataDisposed ||
                    context.Candidate.Disposition != CandidateDisposition.Active)
                {
                    notice.Suppress(now);
                    await db.SaveChangesAsync(ct);
                    continue;
                }

                var (subject, message) = await ComposeAsync(db, notice, context.Application, context.Vacancy, ct);
                if (subject is null || message is null)
                {
                    notice.Suppress(now);
                    await db.SaveChangesAsync(ct);
                    continue;
                }

                if (await email.SendApplicantUpdateAsync(context.Candidate.Email, subject, message, ct))
                    notice.MarkSent(clock.GetUtcNow().UtcDateTime);
                else
                    notice.Retry(clock.GetUtcNow().UtcDateTime, MaximumAttempts);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();
                var failedNotice = await db.ApplicantCommunications.SingleOrDefaultAsync(item => item.Id == id, ct);
                if (failedNotice is not null)
                {
                    failedNotice.Retry(clock.GetUtcNow().UtcDateTime, MaximumAttempts);
                    await db.SaveChangesAsync(ct);
                }
                logger.LogWarning(error, "Recruitment applicant communication {CommunicationId} failed.", id);
            }
        }
    }

    private static async Task<(string? Subject, string? Message)> ComposeAsync(RecruitmentDbContext db,
        ApplicantCommunication notice, JobApplication application, Vacancy vacancy, CancellationToken ct)
    {
        switch (notice.Type)
        {
            case ApplicantCommunicationType.ApplicationReceived:
                return ("Application received",
                    $"We received your application {application.Number} for {vacancy.Title}. The recruiting team will contact you about the next steps.");
            case ApplicantCommunicationType.ApplicationStageUpdated:
                var stage = notice.StageCode is null ? null :
                    application.PipelineSnapshot().SingleOrDefault(item => item.Code == notice.StageCode);
                return stage is null ? (null, null) :
                    ("Application update", $"Your application {application.Number} for {vacancy.Title} has moved to {stage.Name}.");
            case ApplicantCommunicationType.ApplicationClosed:
                return ("Application update",
                    $"Your application {application.Number} for {vacancy.Title} is no longer active. Thank you for your interest.");
            case ApplicantCommunicationType.InterviewScheduled:
            case ApplicantCommunicationType.InterviewRescheduled:
            case ApplicantCommunicationType.InterviewCancelled:
                var interview = await db.Interviews.AsNoTracking().SingleOrDefaultAsync(item =>
                    item.CompanyId == notice.CompanyId && item.Id == notice.InterviewId, ct);
                if (interview is null) return (null, null);
                if (notice.Type == ApplicantCommunicationType.InterviewCancelled &&
                    (interview.Status != InterviewStatus.Cancelled ||
                     notice.InterviewStartsAtUtc != interview.StartsAtUtc.UtcDateTime))
                    return (null, null);
                if (notice.Type != ApplicantCommunicationType.InterviewCancelled &&
                    (interview.Status is InterviewStatus.Cancelled or InterviewStatus.Completed ||
                     notice.InterviewStartsAtUtc != interview.StartsAtUtc.UtcDateTime))
                    return (null, null);
                if (notice.Type == ApplicantCommunicationType.InterviewCancelled)
                    return ("Interview cancelled",
                        $"Your interview for application {application.Number} for {vacancy.Title} has been cancelled. The recruiting team will contact you if it is rescheduled.");

                var timeZone = TimeZoneInfo.FindSystemTimeZoneById(interview.TimeZoneId);
                var starts = TimeZoneInfo.ConvertTime(interview.StartsAtUtc, timeZone);
                var ends = TimeZoneInfo.ConvertTime(interview.EndsAtUtc, timeZone);
                var action = notice.Type == ApplicantCommunicationType.InterviewScheduled ? "scheduled" : "rescheduled";
                var details = interview.Location is not null ? $"Location: {interview.Location}" : $"Meeting link: {interview.MeetingUrl}";
                if (!string.IsNullOrWhiteSpace(interview.Instructions)) details += $"\nInstructions: {interview.Instructions}";
                return (notice.Type == ApplicantCommunicationType.InterviewScheduled ? "Interview scheduled" : "Interview rescheduled",
                    $"Your interview for application {application.Number} for {vacancy.Title} is {action}.\n" +
                    $"{starts:yyyy-MM-dd HH:mm}–{ends:HH:mm} ({interview.TimeZoneId})\n{details}");
            default:
                return (null, null);
        }
    }
}

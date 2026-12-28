using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class ApplicationRegistration(
    IRecruitmentSettingsRepository settings,
    IApplicationPipelineRepository screeningRepository)
{
    public async Task<JobApplication> CreateAsync(Candidate candidate, Vacancy vacancy, JobPosting? posting,
        Guid key, Guid userId, DateOnly today, DateTime now, CancellationToken ct)
    {
        var pipeline = await settings.LoadPipelineAsync(candidate.CompanyId, vacancy.PipelineId, ct) ?? throw new KeyNotFoundException();
        var stageIds = pipeline.Stages.OrderBy(x => x.Position).Select(x => x.StageId).ToArray();
        var stages = (await settings.LoadStagesAsync(candidate.CompanyId, stageIds, ct)).Where(x => x.IsActive).ToDictionary(x => x.Id);
        if (stages.Count != stageIds.Length) throw new InvalidOperationException("The vacancy pipeline contains unavailable stages.");
        var screening = await screeningRepository.ScreeningAsync(candidate.CompanyId, vacancy.Id, false, ct);
        var targetDays = screening?.StageTargetDays ?? 7;
        var snapshot = stageIds.Select((id, index) =>
            new ApplicationStage(id, stages[id].Code, stages[id].Name, index + 1, targetDays)).ToArray();
        var screeningTemplate = screening is null
            ? new ScreeningSnapshot([], [], [])
            : new ScreeningSnapshot(screening.Questions(), screening.Criteria(), []);
        var application = new JobApplication(candidate, vacancy, pipeline, snapshot, key, today, now, posting, screeningTemplate);
        screeningRepository.Add(new ApplicationActivity(Guid.NewGuid(), candidate.CompanyId, application.Id,
            "Application submitted", null, application.CurrentStageId, null, null, application.RecruiterEmployeeId,
            null, userId, now));
        return application;
    }

    public async Task<bool> AllowsReapplicationAsync(Guid company, Guid vacancy, CancellationToken ct) =>
        (await screeningRepository.ScreeningAsync(company, vacancy, false, ct))?.AllowReapplication ?? false;
}

using Recruitment.Domain;

namespace Recruitment.Application;

public sealed class ApplicationRegistration(IRecruitmentSettingsRepository settings)
{
    public async Task<JobApplication> CreateAsync(Candidate candidate, Vacancy vacancy, JobPosting? posting,
        Guid key, DateOnly today, DateTime now, CancellationToken ct)
    {
        var pipeline = await settings.LoadPipelineAsync(candidate.CompanyId, vacancy.PipelineId, ct) ?? throw new KeyNotFoundException();
        var stageIds = pipeline.Stages.OrderBy(x => x.Position).Select(x => x.StageId).ToArray();
        var stages = (await settings.LoadStagesAsync(candidate.CompanyId, stageIds, ct)).Where(x => x.IsActive).ToDictionary(x => x.Id);
        if (stages.Count != stageIds.Length) throw new InvalidOperationException("The vacancy pipeline contains unavailable stages.");
        var snapshot = stageIds.Select((id, index) => new ApplicationStage(id, stages[id].Code, stages[id].Name, index + 1)).ToArray();
        return new JobApplication(candidate, vacancy, pipeline, snapshot, key, today, now, posting);
    }
}

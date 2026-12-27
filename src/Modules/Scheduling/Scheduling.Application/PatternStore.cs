using Scheduling.Domain;

namespace Scheduling.Application;

public partial interface ISchedulingStore
{
    Task<SchedulePattern[]> PatternsAsync(Guid companyId, CancellationToken ct);
    Task<SchedulePattern?> CurrentPatternAsync(Guid companyId, Guid patternId, bool track, CancellationToken ct);
    Task<ShiftDefinition[]> ShiftRevisionsAsync(Guid companyId, Guid[] ids, CancellationToken ct);
    void Add(SchedulePattern pattern);
}

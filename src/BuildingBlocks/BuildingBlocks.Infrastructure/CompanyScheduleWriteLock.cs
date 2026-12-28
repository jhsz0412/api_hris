using System.Collections.Concurrent;

namespace BuildingBlocks.Infrastructure;

public static class CompanyScheduleWriteLock
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();
    public static string Resource(Guid company) => $"Scheduling.Company:{company:D}";
    public static SemaphoreSlim InMemoryGate(Guid company) => Gates.GetOrAdd(company, _ => new SemaphoreSlim(1));
}

using System.Buffers.Binary;
using Timekeeping.Application;

namespace Timekeeping.Infrastructure;

public sealed record SimulatedWorkday(Guid EmployeeId, string BiometricsId, DateOnly WorkDate,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt);

public sealed class SimulationAttendanceSeeder(RawAttendanceImportService import)
{
    public const string SourceSystemName = "Simulation";
    public const string SourceInstanceName = "sample-december-2026";
    private static readonly int[] ArrivalMinutes = [-12, -6, 0, 0, 3, 8, 17];
    private static readonly int[] DepartureMinutes = [-15, -5, 0, 0, 4, 12, 24];

    public Task<RawAttendanceImportResult> SeedAsync(Guid company, TimeZoneInfo zone, IEnumerable<SimulatedWorkday> workdays,
        CancellationToken ct = default) =>
        import.ImportBatchAsync(company, new(SourceSystemName, SourceInstanceName, zone.Id,
            workdays.SelectMany(day => Punches(zone, day)).ToArray()), ct);

    private static IEnumerable<RawAttendanceSourceRecord> Punches(TimeZoneInfo zone, SimulatedWorkday day)
    {
        var start = TimeZoneInfo.ConvertTime(day.StartsAt, zone).DateTime;
        var end = TimeZoneInfo.ConvertTime(day.EndsAt, zone).DateTime;
        var bytes = day.EmployeeId.ToByteArray();
        var date = day.WorkDate.DayNumber;
        var arrival = ArrivalMinutes[(BinaryPrimitives.ReadUInt32LittleEndian(bytes) + (uint)date) % ArrivalMinutes.Length];
        var departure = DepartureMinutes[(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) + (uint)(date * 3)) % DepartureMinutes.Length];
        var checkIn = Vary(start, arrival);
        var checkOut = Vary(end, departure);
        if (checkOut <= checkIn) (checkIn, checkOut) = (start, end);
        var id = (long)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)) * 64 + day.WorkDate.Day * 2;
        yield return Record(checkIn, "0", id);
        yield return Record(checkOut, "1", id + 1);

        DateTime Vary(DateTime time, int minutes)
        {
            var candidate = time.AddMinutes(minutes);
            return candidate.Date != time.Date || zone.IsInvalidTime(candidate) || zone.IsAmbiguousTime(candidate) ? time : candidate;
        }

        RawAttendanceSourceRecord Record(DateTime time, string state, long sourceId) =>
            new(sourceId, day.BiometricsId, time, state, "1", "0", "SIM-TERMINAL-01",
                "Simulation Terminal", "Simulation Office", time.AddMinutes(1),
                $"SIM-{day.EmployeeId:N}-{day.WorkDate:yyyyMMdd}-{state}");
    }
}

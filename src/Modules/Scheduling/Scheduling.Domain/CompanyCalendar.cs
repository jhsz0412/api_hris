namespace Scheduling.Domain;

public sealed record WorkweekDays(bool Monday, bool Tuesday, bool Wednesday, bool Thursday, bool Friday, bool Saturday, bool Sunday)
{
    public bool WorksOn(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Monday, DayOfWeek.Tuesday => Tuesday, DayOfWeek.Wednesday => Wednesday,
        DayOfWeek.Thursday => Thursday, DayOfWeek.Friday => Friday, DayOfWeek.Saturday => Saturday, _ => Sunday
    };
}

public sealed class SchedulingWorkweek
{
    public Guid CompanyId { get; init; }
    public bool Monday { get; private set; }
    public bool Tuesday { get; private set; }
    public bool Wednesday { get; private set; }
    public bool Thursday { get; private set; }
    public bool Friday { get; private set; }
    public bool Saturday { get; private set; }
    public bool Sunday { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    public WorkweekDays Days => new(Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday);

    public void Set(WorkweekDays days)
    {
        if (!Enum.GetValues<DayOfWeek>().Any(days.WorksOn))
            throw new ArgumentException("A working calendar must include at least one working day.");
        (Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday) =
            (days.Monday, days.Tuesday, days.Wednesday, days.Thursday, days.Friday, days.Saturday, days.Sunday);
    }
}

public sealed class SchedulingHoliday
{
    public Guid CompanyId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateOnly Date { get; private set; }
    public string Name { get; private set; } = "";
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    public void Set(DateOnly date, string name)
    {
        name = name?.Trim() ?? "";
        if (date == default || name.Length is < 1 or > 100)
            throw new ArgumentException("Enter a holiday date and a name of up to 100 characters.");
        Date = date;
        Name = name;
    }
}

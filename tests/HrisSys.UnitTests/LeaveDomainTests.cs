using Leave.Domain;

namespace HrisSys.UnitTests;

public sealed class LeaveDomainTests
{
    [Fact]
    public void PolicyChecksCreditSettingsAndEligibilityAtTheTenureAnniversary()
    {
        var type = new LeaveType { Code = "ANNUAL", Name = "Annual", RequiresBalance = true };
        var settings = new LeavePolicySettings(12, LeaveCreditMethod.Monthly, 1, "Operations",
            MaximumCarryoverDays: 3, CreditExpirationDays: 365);
        type.Configure(settings);
        type.ValidateSettings();
        Assert.True(type.IsEligibleFor(Guid.NewGuid(), "operations", new(2027, 1, 31), new(2027, 2, 28)));
        Assert.False(type.IsEligibleFor(Guid.NewGuid(), "Operations", new(2027, 1, 31), new(2027, 2, 27)));
        Assert.False(type.IsEligibleFor(Guid.NewGuid(), "Finance", new(2027, 1, 31), new(2027, 2, 28)));
        type.Configure(settings with { AnnualEntitlementDays = null });
        Assert.Throws<ArgumentException>(type.ValidateSettings);
    }
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly DateOnly Today = new(2027, 1, 1);

    [Fact]
    public void HourlyLeaveUsesPublishedOvernightIntervalsAndExpectedMinutes()
    {
        var midnight = Monday.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var offset = TimeSpan.FromHours(8);
        var calendar = LeaveCalendar.FromSchedule([new(Monday, true, false, false, false, "rev", "Asia/Manila",
            [
                new(new(midnight.AddHours(-2), offset), new(midnight.AddHours(1), offset)),
                new(new(midnight.AddHours(2), offset), new(midnight.AddHours(6), offset))
            ], 420)], "Asia/Manila", Today);
        var policy = PaidType();
        policy.Configure(new(AllowHourly: true));
        var selection = new LeaveDaySelection(Monday, LeaveDayPortion.Hourly, midnight, midnight.AddHours(3));
        var day = Assert.Single(LeaveCalculator.Calculate(calendar, Monday, Monday, [selection], null, policy).Days);
        Assert.Equal(120, day.CoveredMinutes);
        Assert.Equal(0.29m, day.Days);
        Assert.Equal(2, day.CoveredIntervals!.Length);
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday, Monday,
            [selection with { StartsAtLocal = midnight.AddHours(1), EndsAtLocal = midnight.AddHours(2) }], null, policy));
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(Calendar(), Monday, Monday, [selection], null, policy));
    }

    private static LeaveCalendar Calendar(params DateOnly[] holidays)
    {
        var workweek = CompanyWorkweek.Default(Guid.NewGuid());
        workweek.Update(true, true, true, true, true, false, false);
        return LeaveCalendar.Create(workweek, holidays, "Asia/Manila", Today);
    }

    private static LeaveType PaidType(decimal? maximum = null, int notice = 0)
    {
        var type = new LeaveType
        {
            CompanyId = Guid.NewGuid(),
            Code = "VAC",
            Name = "Vacation",
            IsPaid = true,
            RequiresBalance = true,
            DefaultEligible = true,
            MinimumNoticeDays = notice,
            MaximumDaysPerRequest = maximum
        };
        type.Validate();
        return type;
    }

    [Fact]
    public void MissingWorkweekFailsClosed()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            LeaveCalendar.Create(null, [], "Asia/Manila", Today));
        Assert.Equal("Working calendar coverage is missing for this company.", error.Message);
    }

    [Fact]
    public void WorkweekRequiresAtLeastOneWorkingDay()
    {
        var workweek = CompanyWorkweek.Default(Guid.NewGuid());
        Assert.Throws<ArgumentException>(() => workweek.Update(false, false, false, false, false, false, false));
    }

    [Fact]
    public void FullDaysSkipNonWorkingDaysAndHolidays()
    {
        var holiday = Monday.AddDays(2); // Wednesday
        var calendar = Calendar(holiday);
        var result = LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(6), null, null);
        Assert.Equal(4m, result.TotalDays);
        Assert.Equal(new[] { Monday, Monday.AddDays(1), Monday.AddDays(3), Monday.AddDays(4) },
            result.Days.Select(day => day.Date));
        Assert.Equal(new[] { holiday }, calendar.HolidaysIn(Monday, Monday.AddDays(6)));
    }

    [Fact]
    public void ExplicitSelectionsSupportHalfDaysAndRejectInvalidDays()
    {
        var calendar = Calendar(Monday.AddDays(2));
        var result = LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(2),
            [new(Monday, LeaveDayPortion.Full), new(Monday.AddDays(1), LeaveDayPortion.Half)], null);
        Assert.Equal(1.5m, result.TotalDays);
        Assert.Equal(new[] { 1m, 0.5m }, result.Days.Select(day => day.Days));

        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(2),
            [new(Monday.AddDays(2), LeaveDayPortion.Half)], null));
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(2),
            [new(Monday, LeaveDayPortion.Full), new(Monday, LeaveDayPortion.Half)], null));
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(2),
            [new(Monday.AddDays(5), LeaveDayPortion.Full)], null));
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(2),
            [new(Monday, (LeaveDayPortion)99)], null));
    }

    [Fact]
    public void RangeAndMaximumDaysAreEnforced()
    {
        var calendar = Calendar();
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday.AddDays(5),
            Monday.AddDays(6), null, null));
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday.AddDays(1), Monday, null, null));
        Assert.Throws<ArgumentException>(() => LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(366), null, null));
        Assert.Throws<ArgumentException>(() =>
            LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(4), null, 2m));
        Assert.Equal(2m, LeaveCalculator.Calculate(calendar, Monday, Monday.AddDays(1), null, 2m).TotalDays);
    }

    [Fact]
    public void NoticeUsesCompanyLocalToday()
    {
        var calendar = Calendar();
        var tomorrow = Today.AddDays(1);
        Assert.Throws<ArgumentException>(() => LeaveCalculator.ValidateNotice(PaidType(notice: 2), tomorrow, calendar));
        LeaveCalculator.ValidateNotice(PaidType(notice: 2), Today.AddDays(2), calendar);
        LeaveCalculator.ValidateNotice(PaidType(), Today, calendar);
    }

    [Fact]
    public void LeaveTypeValidationAndEligibilityOverrides()
    {
        var type = PaidType(maximum: 5.5m, notice: 2);
        Assert.Equal("VAC", type.NormalizedCode);
        var permanent = Guid.NewGuid();
        var contractual = Guid.NewGuid();
        Assert.True(type.IsEligibleFor(permanent));
        type.EmploymentTypeEligibilities.Add(new LeaveTypeEligibility
        {
            CompanyId = type.CompanyId, LeaveTypeId = type.Id, EmploymentTypeId = contractual, IsEligible = false
        });
        Assert.False(type.IsEligibleFor(contractual));
        Assert.True(type.IsEligibleFor(permanent));

        type.DefaultEligible = false;
        type.EmploymentTypeEligibilities.Add(new LeaveTypeEligibility
        {
            CompanyId = type.CompanyId, LeaveTypeId = type.Id, EmploymentTypeId = permanent, IsEligible = true
        });
        Assert.True(type.IsEligibleFor(permanent));
        Assert.False(type.IsEligibleFor(Guid.NewGuid()));

        Assert.Throws<ArgumentException>(() => new LeaveType { Code = "-BAD", Name = "Bad" }.Validate());
        Assert.Throws<ArgumentException>(() => new LeaveType { Code = "OK", Name = " " }.Validate());
        Assert.Throws<ArgumentException>(() => new LeaveType { Code = "OK", Name = "Ok", MinimumNoticeDays = -1 }.Validate());
        Assert.Throws<ArgumentException>(() => new LeaveType
        {
            Code = "OK", Name = "Ok", MaximumDaysPerRequest = 1.234m
        }.Validate());
        Assert.Throws<ArgumentException>(() => new LeaveType
        {
            Code = "OK", Name = "Ok", MaximumDaysPerRequest = 0m
        }.Validate());
    }
}

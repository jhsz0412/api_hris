using Benefits.Domain;

namespace HrisSys.IntegrationTests;

public sealed class BenefitEntitlementTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Enrollment = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();
    private static readonly Guid Plan = Guid.NewGuid();

    private static BenefitEntitlement Entitlement(decimal periodAmount = 300m, bool prorate = true,
        bool carryover = true, decimal maxCarryover = 200m, int? expiryDays = 20,
        DateOnly? from = null, DateOnly? to = null, BenefitEntitlementPeriodType periodType =
            BenefitEntitlementPeriodType.Monthly, BenefitEntitlementUnit unit = BenefitEntitlementUnit.Currency) =>
        new(Company, Enrollment, Employee, Plan, "wellness-1", "Wellness Allowance", unit, periodType,
            periodAmount, from ?? new DateOnly(2027, 1, 1), to ?? new DateOnly(2027, 3, 31), prorate, carryover,
            maxCarryover, expiryDays, "Notes");

    private static BenefitEntitlementPeriod Period(BenefitEntitlement entitlement, DateOnly start, DateOnly end,
        decimal periodAmount = 300m, decimal grant = 300m) =>
        new(entitlement.CompanyId, entitlement.Id, entitlement.EnrollmentId, entitlement.EmployeeId,
            entitlement.PlanId, start, end, periodAmount, grant);

    private static BenefitLedgerEntry Entry(BenefitEntitlement entitlement, BenefitEntitlementPeriod period,
        BenefitLedgerEntryType type, decimal amount, string key, Guid? related = null, string? reason = null,
        DateOnly? effective = null, DateOnly? expiresOn = null) =>
        new(entitlement, period, type, amount, key, null, reason, related,
            effective ?? period.PeriodStartDate, expiresOn, Guid.NewGuid(),
            new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public void EntitlementValidatesConfigurationAndUpdates()
    {
        var entitlement = Entitlement();
        Assert.Equal("WELLNESS-1", entitlement.Code);
        Assert.Equal("Wellness Allowance", entitlement.Name);
        Assert.True(entitlement.AllowsCarryover);
        Assert.Equal(200m, entitlement.MaxCarryoverAmount);
        Assert.Equal(20, entitlement.CarryoverExpiryDays);

        Assert.Throws<ArgumentException>(() => Entitlement(periodAmount: 0m));
        Assert.Throws<ArgumentException>(() => Entitlement(periodAmount: 1.234m));
        Assert.Throws<ArgumentException>(() => Entitlement(from: new DateOnly(2027, 4, 1), to: new DateOnly(2027, 3, 1)));
        Assert.Throws<ArgumentException>(() => Entitlement(carryover: false, maxCarryover: 10m));
        Assert.Throws<ArgumentException>(() => Entitlement(carryover: false, expiryDays: 5));
        Assert.Throws<ArgumentException>(() => Entitlement(maxCarryover: 0m));
        Assert.Throws<ArgumentException>(() => Entitlement(expiryDays: 0));
        Assert.Throws<ArgumentException>(() => Entitlement(expiryDays: 367));
        Assert.Throws<ArgumentException>(() => Entitlement(unit: (BenefitEntitlementUnit)99));
        Assert.Throws<ArgumentException>(() => Entitlement(periodType: (BenefitEntitlementPeriodType)99));
        Assert.Throws<ArgumentException>(() => Entitlement(from: new DateOnly(2027, 1, 1), to: new DateOnly(2038, 1, 1)));

        entitlement.Update("Renamed", "Updated notes", false);
        Assert.Equal("Renamed", entitlement.Name);
        Assert.Equal("Updated notes", entitlement.Notes);
        Assert.False(entitlement.IsActive);
        Assert.Throws<ArgumentException>(() => entitlement.Update("", null, true));
    }

    [Fact]
    public void LedgerEntryValidatesAmountsReasonsAndReferences()
    {
        var entitlement = Entitlement();
        var period = Period(entitlement, new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));

        Assert.Throws<ArgumentException>(() => Entry(entitlement, period, BenefitLedgerEntryType.Grant, 0m, "g1"));
        Assert.Throws<ArgumentException>(() => Entry(entitlement, period, BenefitLedgerEntryType.Adjustment, 0m,
            "a1", reason: "Zero"));
        Assert.Throws<ArgumentException>(() => Entry(entitlement, period, BenefitLedgerEntryType.Adjustment, -10m,
            "a2"));
        Assert.Throws<ArgumentException>(() => Entry(entitlement, period, BenefitLedgerEntryType.Reversal, 10m,
            "r1", reason: "No related entry"));
        Assert.Throws<ArgumentException>(() => Entry(entitlement, period, BenefitLedgerEntryType.Release, 10m,
            "rl1", reason: "No related entry"));
        Assert.Throws<ArgumentException>(() => Entry(entitlement, period, BenefitLedgerEntryType.Carryover, 10m,
            "c1"));
        Assert.Throws<ArgumentException>(() => new BenefitLedgerEntry(entitlement, period,
            BenefitLedgerEntryType.Grant, 10m, "g2", null, null, null, new DateOnly(2027, 1, 1),
            new DateOnly(2027, 1, 2), null, DateTimeOffset.UtcNow));

        var grant = Entry(entitlement, period, BenefitLedgerEntryType.Grant, 100m, "g3");
        Assert.Equal(100m, grant.Amount);
        Assert.Equal(Company, grant.CompanyId);
        var adjustment = Entry(entitlement, period, BenefitLedgerEntryType.Adjustment, -25m, "a3",
            reason: "Correction");
        Assert.Equal(-25m, adjustment.Amount);
        var carryover = Entry(entitlement, period, BenefitLedgerEntryType.Carryover, 50m, "c2",
            effective: new DateOnly(2027, 1, 1), expiresOn: new DateOnly(2027, 1, 21));
        Assert.Equal(new DateOnly(2027, 1, 21), carryover.ExpiresOn);
    }

    [Fact]
    public void ScheduleMaterializesCalendarPeriodsAndProratesActiveDays()
    {
        Assert.Equal(new DateOnly(2027, 2, 1),
            BenefitEntitlementSchedule.PeriodStart(new DateOnly(2027, 2, 17), BenefitEntitlementPeriodType.Monthly));
        Assert.Equal(new DateOnly(2027, 4, 1),
            BenefitEntitlementSchedule.PeriodStart(new DateOnly(2027, 5, 3), BenefitEntitlementPeriodType.Quarterly));
        Assert.Equal(new DateOnly(2027, 7, 1),
            BenefitEntitlementSchedule.PeriodStart(new DateOnly(2027, 11, 20), BenefitEntitlementPeriodType.SemiAnnual));
        Assert.Equal(new DateOnly(2027, 1, 1),
            BenefitEntitlementSchedule.PeriodStart(new DateOnly(2027, 8, 1), BenefitEntitlementPeriodType.Annual));
        Assert.Equal(new DateOnly(2027, 2, 28),
            BenefitEntitlementSchedule.PeriodEnd(new DateOnly(2027, 2, 1), BenefitEntitlementPeriodType.Monthly));
        Assert.Equal(new DateOnly(2027, 12, 31),
            BenefitEntitlementSchedule.PeriodEnd(new DateOnly(2027, 1, 1), BenefitEntitlementPeriodType.Annual));

        // Effective mid-month: active 16 of 31 days, rounded away from zero to two decimals.
        Assert.Equal(154.84m, BenefitEntitlementSchedule.ProratedAmount(300m,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), new DateOnly(2027, 1, 16),
            new DateOnly(2027, 1, 31)));
        // Full period returns the exact amount without rounding.
        Assert.Equal(300m, BenefitEntitlementSchedule.ProratedAmount(300m,
            new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 2, 1),
            new DateOnly(2027, 2, 28)));
        // No overlap returns zero.
        Assert.Equal(0m, BenefitEntitlementSchedule.ProratedAmount(300m,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 1),
            new DateOnly(2027, 2, 28)));
        Assert.Throws<ArgumentException>(() => BenefitEntitlementSchedule.ProratedAmount(-1m,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), new DateOnly(2027, 1, 1),
            new DateOnly(2027, 1, 31)));
    }

    [Fact]
    public void LedgerMathDerivesAvailableReservationAndUtilizationBalances()
    {
        var entitlement = Entitlement();
        var period = Period(entitlement, new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        var grant = Entry(entitlement, period, BenefitLedgerEntryType.Grant, 300m, "g");
        var carryover = Entry(entitlement, period, BenefitLedgerEntryType.Carryover, 150m, "c",
            expiresOn: new DateOnly(2027, 1, 21));
        var adjustment = Entry(entitlement, period, BenefitLedgerEntryType.Adjustment, -50m, "a", reason: "Adjust");
        var reservation = Entry(entitlement, period, BenefitLedgerEntryType.Reservation, 120m, "res");
        var utilization = Entry(entitlement, period, BenefitLedgerEntryType.Utilization, 70m, "use",
            related: reservation.Id);
        var release = Entry(entitlement, period, BenefitLedgerEntryType.Release, 50m, "rel",
            related: reservation.Id);
        var reversal = Entry(entitlement, period, BenefitLedgerEntryType.Reversal, 20m, "rev",
            related: utilization.Id, reason: "Correct");
        var expiration = Entry(entitlement, period, BenefitLedgerEntryType.Expiration, 80m, "exp",
            related: carryover.Id, reason: "Expired");

        Assert.Equal(0m, BenefitLedgerMath.ReservationRemaining(reservation.Id,
            [grant, carryover, adjustment, reservation, utilization, release, reversal, expiration]));
        Assert.Equal(50m, BenefitLedgerMath.UtilizationRemaining(utilization.Id,
            [grant, carryover, adjustment, reservation, utilization, release, reversal, expiration]));

        var summary = BenefitLedgerMath.Summarize(
            [grant, carryover, adjustment, reservation, utilization, release, reversal, expiration]);
        Assert.Equal(300m, summary.Granted);
        Assert.Equal(150m, summary.Carryover);
        Assert.Equal(-50m, summary.Adjustments);
        Assert.Equal(0m, summary.Reserved);
        Assert.Equal(50m, summary.Utilized);
        Assert.Equal(50m, summary.Released);
        Assert.Equal(20m, summary.Reversed);
        Assert.Equal(80m, summary.Expired);
        Assert.Equal(270m, summary.Available);
    }
}

using Leave.Application;
using Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

public sealed class LeaveReferenceSeeder(LeaveDbContext db)
{
    private static readonly LeaveTypeDefault[] Defaults =
    [
        new("SIL", "Service Incentive Leave",
            "Five paid days per year after at least one year of service, subject to Labor Code Article 95 coverage and exemptions.",
            AnnualDays: 5, MinimumTenureMonths: 12),
        new("MATERNITY", "Maternity Leave",
            "Expanded maternity leave under RA 11210. Verify the applicable calendar-day entitlement, qualifying event, and SSS requirements.",
            RequiresAttachment: true),
        new("PATERNITY", "Paternity Leave",
            "Seven paid days for eligible married male employees for the first four deliveries of the spouse with whom they live, under RA 8187.",
            RequiresAttachment: true),
        new("SOLO-PARENT", "Solo Parent Leave",
            "Up to seven paid working days per year for qualifying solo parents with at least six months of service under RA 11861.",
            RequiresAttachment: true, AnnualDays: 7, MinimumTenureMonths: 6),
        new("VAWC", "VAWC Leave",
            "Up to ten paid days for eligible victims under RA 9262, extendible as specified in a protection order.",
            RequiresAttachment: true),
        new("SPECIAL-WOMEN", "Special Leave Benefits for Women",
            "Up to two months with full pay following surgery for a gynecological disorder, subject to the service requirements of RA 9710.",
            RequiresAttachment: true),
        new("EMERGENCY", "Emergency Leave",
            "Leave for urgent and unforeseen circumstances under company policy."),
        new("SICK", "Sick Leave",
            "Leave for illness, injury, or medical appointments under company policy.", RequiresBalance: true),
        new("VACATION", "Vacation Leave",
            "Leave for planned time off under company policy.", RequiresBalance: true),
        new("BEREAVEMENT", "Bereavement Leave",
            "Leave following the death of a family member covered by company policy."),
        new("LWOP", "Leave Without Pay",
            "Approved unpaid time off under company policy.", IsPaid: false)
    ];

    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        var transaction = new LeaveWriteTransaction(db);
        foreach (var companyId in companyIds.Where(id => id != Guid.Empty).Distinct())
        {
            await transaction.RunAsync(companyId, LeaveWriteResources.Policies, async () =>
            {
                var existingCodes = (await db.LeaveTypes.AsNoTracking()
                    .Where(type => type.CompanyId == companyId)
                    .Select(type => type.NormalizedCode).ToArrayAsync(ct))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var definition in Defaults)
                {
                    if (existingCodes.Contains(definition.Code)) continue;

                    var type = new LeaveType
                    {
                        CompanyId = companyId,
                        Code = definition.Code,
                        Name = definition.Name,
                        Description = definition.Description,
                        IsPaid = definition.IsPaid,
                        RequiresAttachment = definition.RequiresAttachment,
                        RequiresBalance = definition.RequiresBalance || definition.AnnualDays.HasValue
                    };
                    type.Configure(new LeavePolicySettings(AnnualEntitlementDays: definition.AnnualDays,
                        MinimumTenureMonths: definition.MinimumTenureMonths));
                    type.Validate();
                    type.ValidateSettings();
                    db.LeaveTypes.Add(type);
                }

                return true;
            }, ct);
        }
    }

    private sealed record LeaveTypeDefault(string Code, string Name, string Description,
        bool RequiresAttachment = false, decimal? AnnualDays = null, int MinimumTenureMonths = 0,
        bool IsPaid = true, bool RequiresBalance = false);
}

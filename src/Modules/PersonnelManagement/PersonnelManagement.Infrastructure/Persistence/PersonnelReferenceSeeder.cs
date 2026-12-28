using Microsoft.EntityFrameworkCore;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

public sealed class PersonnelReferenceSeeder(PersonnelManagementDbContext db)
{
    public Task SeedAsync(Guid companyId, CancellationToken ct = default) =>
        SeedAsync([companyId], ct);

    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(companyIds);
        var companies = companyIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (companies.Length == 0) return;

        var existingContractCodes = (await db.ContractTypes.AsNoTracking()
            .Where(x => companies.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.NormalizedCode })
            .ToArrayAsync(ct))
            .Select(x => (x.CompanyId, x.NormalizedCode)).ToHashSet();
        var existingMovementCodes = (await db.EmployeeMovementTypes.AsNoTracking()
            .Where(x => companies.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.NormalizedCode })
            .ToArrayAsync(ct))
            .Select(x => (x.CompanyId, x.NormalizedCode)).ToHashSet();

        var added = false;
        foreach (var companyId in companies)
        {
            foreach (var definition in PersonnelReferenceDefaults.ContractTypes)
            {
                var item = new ContractType
                {
                    CompanyId = companyId,
                    Code = definition.Code,
                    Name = definition.Name,
                    Description = definition.Description,
                    IsActive = true
                };
                item.Validate();
                if (!existingContractCodes.Add((companyId, item.NormalizedCode))) continue;
                db.ContractTypes.Add(item);
                added = true;
            }

            foreach (var definition in PersonnelReferenceDefaults.MovementTypes)
            {
                var item = new EmployeeMovementType
                {
                    CompanyId = companyId,
                    Code = definition.Code,
                    Name = definition.Name,
                    Description = definition.Description,
                    IsActive = true
                };
                item.Validate();
                if (!existingMovementCodes.Add((companyId, item.NormalizedCode))) continue;
                db.EmployeeMovementTypes.Add(item);
                added = true;
            }
        }

        if (added) await db.SaveChangesAsync(ct);
    }
}

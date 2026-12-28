using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

public sealed class EmployeeRelationsReferenceSeeder(EmployeeRelationsDbContext db)
{
    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        var ids = companyIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0) return;

        var incidentCodes = await db.IncidentTypes.AsNoTracking().Where(x => ids.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.NormalizedCode }).ToListAsync(ct);
        var violationCodes = await db.ViolationClassifications.AsNoTracking().Where(x => ids.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.NormalizedCode }).ToListAsync(ct);
        var severityCodes = await db.SeverityLevels.AsNoTracking().Where(x => ids.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.NormalizedCode }).ToListAsync(ct);
        var actionCodes = await db.DisciplinaryActionTypes.AsNoTracking().Where(x => ids.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.NormalizedCode }).ToListAsync(ct);
        var closureCodes = await db.CaseClosureReasons.AsNoTracking().Where(x => ids.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.NormalizedCode }).ToListAsync(ct);

        var incidentSet = incidentCodes.Select(x => (x.CompanyId, x.NormalizedCode)).ToHashSet();
        var violationSet = violationCodes.Select(x => (x.CompanyId, x.NormalizedCode)).ToHashSet();
        var severitySet = severityCodes.Select(x => (x.CompanyId, x.NormalizedCode)).ToHashSet();
        var actionSet = actionCodes.Select(x => (x.CompanyId, x.NormalizedCode)).ToHashSet();
        var closureSet = closureCodes.Select(x => (x.CompanyId, x.NormalizedCode)).ToHashSet();
        var added = false;

        foreach (var companyId in ids)
        {
            foreach (var definition in EmployeeRelationsReferenceDefaults.IncidentTypes)
                added |= AddIfMissing(db.IncidentTypes, incidentSet, companyId, definition, () => new IncidentType());
            foreach (var definition in EmployeeRelationsReferenceDefaults.ViolationClassifications)
                added |= AddIfMissing(db.ViolationClassifications, violationSet, companyId, definition, () => new ViolationClassification());
            foreach (var definition in EmployeeRelationsReferenceDefaults.SeverityLevels)
                added |= AddIfMissing(db.SeverityLevels, severitySet, companyId, definition, () => new SeverityLevel());
            foreach (var definition in EmployeeRelationsReferenceDefaults.DisciplinaryActionTypes)
                added |= AddIfMissing(db.DisciplinaryActionTypes, actionSet, companyId, definition, () => new DisciplinaryActionType());
            foreach (var definition in EmployeeRelationsReferenceDefaults.CaseClosureReasons)
                added |= AddIfMissing(db.CaseClosureReasons, closureSet, companyId, definition, () => new CaseClosureReason());
        }

        if (added) await db.SaveChangesAsync(ct);
    }

    private static bool AddIfMissing<T>(DbSet<T> set, HashSet<(Guid, string)> codes, Guid companyId,
        EmployeeRelationsDefault definition, Func<T> factory) where T : EmployeeRelationsReferenceRecord
    {
        var item = factory();
        item.CompanyId = companyId;
        item.Code = definition.Code;
        item.Name = definition.Name;
        item.Description = definition.Description;
        item.Validate();
        if (!codes.Add((companyId, item.NormalizedCode))) return false;
        set.Add(item);
        return true;
    }
}

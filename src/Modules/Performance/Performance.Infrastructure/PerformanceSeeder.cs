using Microsoft.EntityFrameworkCore;
using Performance.Domain;

namespace Performance.Infrastructure;

public sealed class PerformanceSeeder(PerformanceDbContext db)
{
    private const string ScaleCode = "FIVE-POINT";
    private static readonly (string Code, string Name)[] DefaultTypes =
    [
        ("ANNUAL", "Annual"), ("SEMIANNUAL", "Semiannual"), ("QUARTERLY", "Quarterly"),
        ("PROBATIONARY", "Probationary"), ("PROJECT", "Project-Based"), ("SPECIAL", "Special Evaluation")
    ];

    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        foreach (var company in companyIds.Distinct())
        {
            var types = await db.Types.Where(x => x.CompanyId == company).ToDictionaryAsync(x => x.Code, ct);
            foreach (var (code, name) in DefaultTypes)
            {
                if (types.ContainsKey(code)) continue;
                var added = new EvaluationType(company, code, name);
                types.Add(code, added);
                db.Types.Add(added);
            }
            var scale = await db.Scales.SingleOrDefaultAsync(x => x.CompanyId == company && x.Code == ScaleCode, ct);
            if (scale is null)
            {
                RatingLevel[] levels = [
                    new(1, "Unsatisfactory", null), new(2, "Needs Improvement", null), new(3, "Meets Expectations", null),
                    new(4, "Exceeds Expectations", null), new(5, "Outstanding", null)
                ];
                scale = new(company, ScaleCode, "Five-point scale",
                    new(levels, levels.Select(x => new RatingThreshold(x.Value, x.Label)).ToArray()));
                db.Scales.Add(scale);
            }
            if (!await db.Templates.AnyAsync(x => x.CompanyId == company && x.Code == "ANNUAL-STARTER", ct))
            {
                var template = new EvaluationTemplate(company, "ANNUAL-STARTER",
                    new("Annual evaluation", "Starter template for company review.", types["ANNUAL"].Id, scale.Id,
                        null, null, null, true, true,
                        [
                            new("Results", 60, [new("Agreed goals", EvaluationCriterionKind.Kpi, null, "Measure results against agreed targets.", 100, true)]),
                            new("Competencies", 40, [new("Work quality", EvaluationCriterionKind.Competency, null, "Evaluate accuracy and reliability of delivered work.", 100, true)])
                        ]));
                db.Templates.Add(template);
            }
            await db.SaveChangesAsync(ct);
        }
    }
}

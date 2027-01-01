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

    private static readonly (string Code, string TypeCode, string Name, string Description,
        EvaluationCategory[] Categories)[] DefaultTemplates =
    [
        ("ANNUAL-STARTER", "ANNUAL", "Annual evaluation", "Starter template for company review.",
        [
            new("Results", 60, [new("Agreed goals", EvaluationCriterionKind.Kpi, null, "Measure results against agreed targets.", 100, true)]),
            new("Competencies", 40, [new("Work quality", EvaluationCriterionKind.Competency, null, "Evaluate accuracy and reliability of delivered work.", 100, true)])
        ]),
        ("PROBATIONARY-STARTER", "PROBATIONARY", "Probationary Review",
            "Review performance during probation and document readiness for regularization.",
        [
            new("Role Performance", 60,
            [
                new("Job Knowledge", EvaluationCriterionKind.Competency, null,
                    "Apply the procedures, tools, and knowledge required for the role.", 40, true),
                new("Work Quality", EvaluationCriterionKind.Competency, null,
                    "Deliver accurate, complete work that meets the role's quality standards.", 60, true)
            ]),
            new("Reliability and Readiness", 40,
            [
                new("Reliability", EvaluationCriterionKind.Competency, null,
                    "Meet agreed deadlines, follow through on commitments, and communicate delays promptly.", 50, true),
                new("Readiness for Regularization", EvaluationCriterionKind.Competency, null,
                    "Document progress against agreed probation standards and identify remaining support needs.", 50, true)
            ])
        ]),
        ("QUARTERLY-STARTER", "QUARTERLY", "Quarterly Check-In",
            "Review progress on quarterly goals and agree on development actions for the next quarter.",
        [
            new("Goal Progress", 60,
            [
                new("Quarterly Goals", EvaluationCriterionKind.Kpi, null,
                    "Compare actual progress with agreed targets and document factors affecting delivery.", 100, true)
            ]),
            new("Feedback and Development", 40,
            [
                new("Response to Feedback", EvaluationCriterionKind.Competency, null,
                    "Describe how feedback was applied and what changed in day-to-day work.", 50, true),
                new("Development Actions", EvaluationCriterionKind.Competency, null,
                    "Review progress on prior development actions and agree on specific next steps.", 50, true)
            ])
        ])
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
            var templateCodes = (await db.Templates.Where(x => x.CompanyId == company)
                .Select(x => x.Code).ToArrayAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (code, typeCode, name, description, categories) in DefaultTemplates)
            {
                if (!templateCodes.Add(code)) continue;

                var definition = new EvaluationTemplateDefinition(name, description, types[typeCode].Id, scale.Id,
                    null, null, null, true, true, categories);
                definition.Validate(publishing: true);
                db.Templates.Add(new EvaluationTemplate(company, code, definition));
            }
            await db.SaveChangesAsync(ct);
        }
    }
}

using Benefits.Domain;
using Microsoft.EntityFrameworkCore;

namespace Benefits.Infrastructure;

public sealed class BenefitsSeeder(BenefitsDbContext db)
{
    public const int DefaultCategoryCount = 11;

    private static readonly (string Code, string Name, int SortOrder, string Description)[] DefaultCategories =
    [
        ("HEALTH-MEDICAL", "Health & Medical", 10, "HMO, medical insurance, and health coverage."),
        ("LIFE-INSURANCE", "Life Insurance", 20, "Group or individual life insurance coverage."),
        ("RETIREMENT", "Retirement", 30, "Retirement savings and pension benefits."),
        ("STATUTORY", "Statutory Benefits", 40, "SSS, PhilHealth, Pag-IBIG, and ECC membership context."),
        ("DISABILITY", "Disability Benefits", 50, "Short- or long-term disability support."),
        ("ACCIDENT", "Personal Accident", 60, "Accident insurance and emergency assistance."),
        ("FINANCIAL-ASSISTANCE", "Financial Assistance", 70, "Hardship, calamity, and other financial aid."),
        ("EDUCATION", "Education Assistance", 80, "Tuition and professional development support."),
        ("WELLNESS", "Wellness & Recreation", 90, "Preventive care, wellness, and recreation programs."),
        ("FAMILY-DEPENDENT", "Family & Dependent Care", 100, "Benefits that extend coverage to dependents."),
        ("ALLOWANCES", "Allowances & Other Benefits", 110, "Meal, transportation, and other allowances.")
    ];

    private static readonly (string Code, string Name, BenefitAdministrationMethod Method, string Description)[] DefaultTypes =
    [
        ("HMO", "Health Maintenance Organization", BenefitAdministrationMethod.ProviderAdministered,
            "Provider-administered health coverage."),
        ("GROUP-LIFE", "Group Life Insurance", BenefitAdministrationMethod.ProviderAdministered,
            "Insurer-administered group life coverage."),
        ("RETIREMENT-PLAN", "Retirement Plan", BenefitAdministrationMethod.EmployerAdministered,
            "Company-administered retirement benefit."),
        ("STATUTORY-MEMBERSHIP", "Statutory Benefit Membership", BenefitAdministrationMethod.GovernmentStatutory,
            "Government statutory membership tracking."),
        ("REIMBURSEMENT", "Reimbursement Benefit", BenefitAdministrationMethod.Reimbursement,
            "Employee expense reimbursement benefit."),
        ("ALLOWANCE", "Benefit Allowance", BenefitAdministrationMethod.CashAllowance,
            "Periodic cash allowance benefit.")
    ];

    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        foreach (var company in companyIds.Distinct())
        {
            var categories = await db.Categories.Where(x => x.CompanyId == company).ToDictionaryAsync(x => x.Code, ct);
            foreach (var item in DefaultCategories)
            {
                if (categories.ContainsKey(item.Code)) continue;
                var category = new BenefitCategory(company, item.Code, item.Name, item.Description, item.SortOrder);
                categories.Add(item.Code, category);
                db.Categories.Add(category);
            }

            var types = await db.Types.Where(x => x.CompanyId == company).ToDictionaryAsync(x => x.Code, ct);
            foreach (var item in DefaultTypes)
            {
                if (types.ContainsKey(item.Code)) continue;
                var type = new BenefitType(company, item.Code, item.Name, item.Method, item.Description);
                types.Add(item.Code, type);
                db.Types.Add(type);
            }

            const string providerCode = "SAMPLE-HMO";
            var provider = await db.Providers.SingleOrDefaultAsync(x => x.CompanyId == company && x.Code == providerCode, ct);
            if (provider is null)
            {
                provider = new BenefitProvider(company, providerCode, "Sample HMO Provider", BenefitProviderKind.Hmo,
                    null, null, null, null, "Starter provider record for configuration.");
                db.Providers.Add(provider);
            }

            const string planCode = "HMO-STARTER";
            if (!await db.Plans.AnyAsync(x => x.CompanyId == company && x.Code == planCode, ct))
            {
                var effectiveFrom = DateOnly.FromDateTime(DateTime.UtcNow);
                var definition = new BenefitPlanDefinition(
                    "Starter HMO Plan",
                    "Starter draft plan for company health coverage configuration.",
                    categories["HEALTH-MEDICAL"].Id,
                    types["HMO"].Id,
                    provider.Id,
                    effectiveFrom,
                    null,
                    200_000m,
                    null,
                    new(BenefitContributionType.None, 0),
                    new(BenefitContributionType.FixedAmount, 1_500m),
                    true,
                    1,
                    true,
                    null,
                    null);
                db.Plans.Add(new BenefitPlan(company, planCode, definition));
            }

            await db.SaveChangesAsync(ct);
        }
    }
}


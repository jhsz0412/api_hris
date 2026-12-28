using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

public sealed class RecruitmentSeeder(RecruitmentDbContext db)
{
    private static readonly (ReferenceKind Kind, string Code, string Name)[] Defaults =
    [
        (ReferenceKind.Source, "CAREERS", "Careers portal"), (ReferenceKind.Source, "REFERRAL", "Employee referral"),
        (ReferenceKind.Source, "INTERNAL", "Internal posting"), (ReferenceKind.Source, "JOB_BOARD", "Job board"),
        (ReferenceKind.RequestReason, "ADDITIONAL", "Additional headcount"), (ReferenceKind.RequestReason, "REPLACEMENT", "Replacement"),
        (ReferenceKind.Priority, "NORMAL", "Normal"), (ReferenceKind.Priority, "HIGH", "High"), (ReferenceKind.Priority, "URGENT", "Urgent"),
        (ReferenceKind.Stage, "APPLIED", "Applied"), (ReferenceKind.Stage, "SCREENING", "Screening"),
        (ReferenceKind.Stage, "SHORTLISTED", "Shortlisted"), (ReferenceKind.Stage, "INTERVIEW", "Interview"),
        (ReferenceKind.Stage, "ASSESSMENT", "Assessment"), (ReferenceKind.Stage, "FINAL_INTERVIEW", "Final Interview"),
        (ReferenceKind.Stage, "BACKGROUND_VERIFICATION", "Background Verification"), (ReferenceKind.Stage, "SELECTED", "Selected"),
        (ReferenceKind.Stage, "JOB_OFFER", "Job Offer"), (ReferenceKind.Stage, "PRE_EMPLOYMENT", "Pre-employment"),
        (ReferenceKind.Stage, "HIRED", "Hired"),
        (ReferenceKind.RejectionReason, "QUALIFICATIONS", "Required qualifications not met"), (ReferenceKind.RejectionReason, "OTHER", "Other"),
        (ReferenceKind.WithdrawalReason, "CANDIDATE_REQUEST", "Candidate requested withdrawal"), (ReferenceKind.WithdrawalReason, "OTHER", "Other"),
        (ReferenceKind.InterviewType, "HR", "HR interview"), (ReferenceKind.InterviewType, "TECHNICAL", "Technical interview"),
        (ReferenceKind.InterviewType, "PANEL", "Panel interview"), (ReferenceKind.InterviewType, "FINAL", "Final interview"),
        (ReferenceKind.AssessmentType, "TECHNICAL", "Technical examination"), (ReferenceKind.AssessmentType, "SKILLS", "Skills assessment"),
        (ReferenceKind.AssessmentType, "PRACTICAL", "Practical examination"), (ReferenceKind.AssessmentType, "WRITTEN", "Written assessment"),
        (ReferenceKind.OfferDeclineReason, "ANOTHER_OFFER", "Accepted another offer"),
        (ReferenceKind.OfferDeclineReason, "TERMS", "Employment terms"), (ReferenceKind.OfferDeclineReason, "OTHER", "Other"),
        (ReferenceKind.TalentPoolCategory, "GENERAL", "General talent pool"),
        (ReferenceKind.TalentPoolCategory, "SPECIALIST", "Specialist talent pool"),
        (ReferenceKind.VerificationType, "EMPLOYMENT", "Employment verification"),
        (ReferenceKind.VerificationType, "EDUCATION", "Education verification"),
        (ReferenceKind.VerificationType, "PROFESSIONAL_REFERENCE", "Professional reference"),
        (ReferenceKind.VerificationType, "CLEARANCE", "Required clearance"),
        (ReferenceKind.VerificationType, "OTHER", "Other lawful verification")
    ];

    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        var ids = companyIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0) return;
        var existing = (await db.References.Where(x => ids.Contains(x.CompanyId)).ToArrayAsync(ct))
            .ToDictionary(x => (x.CompanyId, x.Kind, x.Code));
        var seededPipelines = (await db.Pipelines.Where(x => ids.Contains(x.CompanyId) && x.Code == RecruitmentPipeline.DefaultCode)
            .Select(x => x.CompanyId).ToArrayAsync(ct)).ToHashSet();
        foreach (var companyId in ids)
        {
            var stages = new List<RecruitmentReference>();
            foreach (var group in Defaults.GroupBy(item => item.Kind))
            {
                var order = 0;
                foreach (var (kind, code, name) in group)
                {
                    order += 10;
                    if (!existing.TryGetValue((companyId, kind, code), out var item))
                    {
                        item = new RecruitmentReference(companyId, code, kind);
                        item.Configure(name, null, true, order);
                        db.References.Add(item);
                    }
                    if (kind == ReferenceKind.Stage) stages.Add(item);
                }
            }
            if (seededPipelines.Contains(companyId)) continue;
            var pipeline = new RecruitmentPipeline(companyId, RecruitmentPipeline.DefaultCode);
            pipeline.Configure("Standard recruitment", null, stages.All(stage => stage.IsActive), stages);
            db.Pipelines.Add(pipeline);
        }
        await db.SaveChangesAsync(ct);
    }
}

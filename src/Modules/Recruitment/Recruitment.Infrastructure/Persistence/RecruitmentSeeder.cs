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

    private sealed record DefaultScorecard(string Name, string TypeCode, (string Name, string Description)[] Competencies);

    private static readonly DefaultScorecard[] DefaultScorecards =
    [
        new("HR Screening", "HR",
        [
            ("Communication", "Explains experience clearly and responds to questions with relevant examples."),
            ("Motivation and Career Fit", "Describes interest in the role and how it aligns with career goals."),
            ("Culture and Values Fit", "Demonstrates work habits and values consistent with the company's standards.")
        ]),
        new("Technical Interview", "TECHNICAL",
        [
            ("Job Knowledge", "Explains the concepts, tools, and methods required for the role."),
            ("Technical Depth", "Supports answers with concrete examples of technical decisions and trade-offs."),
            ("Problem Solving", "Breaks down problems and explains a sound approach to resolving them.")
        ]),
        new("Panel Interview", "PANEL",
        [
            ("Collaboration", "Works effectively with others and shares credit appropriately."),
            ("Leadership", "Shows initiative and sound judgment when coordinating work or decisions."),
            ("Decision Making", "Makes timely decisions grounded in evidence and considers their impact.")
        ])
    ];

    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        var ids = companyIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0) return;
        var existing = (await db.References.Where(x => ids.Contains(x.CompanyId)).ToArrayAsync(ct))
            .ToDictionary(x => (x.CompanyId, x.Kind, x.Code));
        var seededPipelines = (await db.Pipelines.Where(x => ids.Contains(x.CompanyId) && x.Code == RecruitmentPipeline.DefaultCode)
            .Select(x => x.CompanyId).ToArrayAsync(ct)).ToHashSet();
        var seededScorecards = (await db.InterviewScorecardTemplates.Where(x => ids.Contains(x.CompanyId))
            .Select(x => new { x.CompanyId, x.Name }).ToArrayAsync(ct))
            .GroupBy(x => x.CompanyId)
            .ToDictionary(group => group.Key, group => group.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        foreach (var companyId in ids)
        {
            var stages = new List<RecruitmentReference>();
            var references = new Dictionary<(ReferenceKind Kind, string Code), RecruitmentReference>();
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
                    references[(kind, code)] = item;
                    if (kind == ReferenceKind.Stage) stages.Add(item);
                }
            }
            var scorecardNames = seededScorecards.TryGetValue(companyId, out var names)
                ? names : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var scorecard in DefaultScorecards)
            {
                if (!scorecardNames.Add(scorecard.Name)) continue;
                var type = references[(ReferenceKind.InterviewType, scorecard.TypeCode)];
                var template = new InterviewScorecardTemplate(companyId, type.Id);
                template.Configure(scorecard.Name, type.Id,
                    scorecard.Competencies.Select(item => new InterviewCompetency(Guid.NewGuid(), item.Name, item.Description)).ToArray(),
                    true);
                db.InterviewScorecardTemplates.Add(template);
            }
            if (seededPipelines.Contains(companyId)) continue;
            var pipeline = new RecruitmentPipeline(companyId, RecruitmentPipeline.DefaultCode);
            pipeline.Configure("Standard recruitment", null, stages.All(stage => stage.IsActive), stages);
            db.Pipelines.Add(pipeline);
        }
        await db.SaveChangesAsync(ct);
    }
}

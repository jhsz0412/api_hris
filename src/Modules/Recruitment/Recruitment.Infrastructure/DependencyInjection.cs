using Approvals.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.Application;
using Recruitment.Infrastructure.Persistence;

namespace Recruitment.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRecruitmentInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<RecruitmentDbContext>(options => options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<RecruitmentWriteTransaction>();
        services.AddScoped<IRecruitmentSettingsRepository, RecruitmentSettingsRepository>();
        services.AddScoped<RecruitmentSettingsService>();
        services.AddScoped<IManpowerRepository, ManpowerRepository>();
        services.AddScoped<ManpowerService>();
        services.AddScoped<IVacancyRepository, VacancyRepository>();
        services.AddScoped<VacancyService>();
        services.AddScoped<ICandidateRepository, CandidateRepository>();
        services.AddScoped<CandidateService>();
        services.AddScoped<CandidateDataDisposalProcessor>();
        services.AddHostedService<CandidateDataDisposalWorker>();
        services.AddHostedService<ApplicantCommunicationWorker>();
        services.AddScoped<IApplicationPipelineRepository, ApplicationPipelineRepository>();
        services.AddScoped<ApplicationPipelineService>();
        services.AddScoped<IInterviewRepository, InterviewRepository>();
        services.AddScoped<InterviewService>();
        services.AddScoped<IRecruitmentAssessmentRepository, RecruitmentAssessmentRepository>();
        services.AddScoped<AssessmentService>();
        services.AddScoped<IRecruitmentSelectionRepository, RecruitmentSelectionRepository>();
        services.AddScoped<CandidateSelectionService>();
        services.AddScoped<IJobOfferRepository, JobOfferRepository>();
        services.AddScoped<JobOfferService>();
        services.AddScoped<ApplicationRegistration>();
        services.AddScoped<ICareersRepository, CareersRepository>();
        services.AddScoped<CareersService>();
        services.AddScoped<EmployeeApplicationDocumentService>();
        services.AddHostedService<CareerVerificationCleanup>();
        services.AddScoped<ManpowerApprovalAttempt>();
        services.AddScoped<ManpowerApprovalProcessor>();
        services.AddScoped<IApprovalSubmissionSource, ManpowerApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, ManpowerApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, ManpowerApprovalRegistration>();
        services.AddHostedService<ManpowerRecoveryWorker>();
        services.AddScoped<CandidateSelectionApprovalAttempt>();
        services.AddScoped<CandidateSelectionApprovalProcessor>();
        services.AddScoped<IApprovalSubmissionSource, CandidateSelectionApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, CandidateSelectionApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, CandidateSelectionApprovalRegistration>();
        services.AddHostedService<CandidateSelectionRecoveryWorker>();
        services.AddScoped<JobOfferApprovalAttempt>();
        services.AddScoped<JobOfferApprovalProcessor>();
        services.AddScoped<IApprovalSubmissionSource, JobOfferApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, JobOfferApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, JobOfferApprovalRegistration>();
        services.AddHostedService<JobOfferRecoveryWorker>();
        services.AddScoped<ICompletedHireReader, CompletedHireReader>();
        return services;
    }
}

using HrisSys.Api.Integrations;
using Identity.Application.Interfaces;
using Organization.Application.Interfaces;
using Organization.Infrastructure;
using Organization.Presentation.Controllers;
using System.Text;
using System.Threading.RateLimiting;
using HrisSys.Api;
using HrisSys.Api.Authorization;
using Identity.Application.Services;
using Identity.Infrastructure;
using Identity.Infrastructure.Security;
using Identity.Presentation.Controllers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Navigation.Application.Interfaces;
using Navigation.Infrastructure;
using Navigation.Presentation.Controllers;
using Approvals.Application;
using Approvals.Infrastructure;
using Approvals.Presentation.Controllers;
using Leave.Application;
using Leave.Infrastructure;
using Leave.Presentation.Controllers;
using PersonnelManagement.Application;
using PersonnelManagement.Infrastructure;
using PersonnelManagement.Presentation.Controllers;
using Scheduling.Application;
using Scheduling.Infrastructure;
using Scheduling.Presentation;
using Timekeeping.Application;
using Timekeeping.Infrastructure;
using Timekeeping.Presentation;
using EmployeeRelations.Application;
using EmployeeRelations.Infrastructure;
using EmployeeRelations.Presentation.Controllers;
using Recruitment.Application;
using Onboarding.Application;
using Onboarding.Infrastructure;
using Onboarding.Presentation;
using Offboarding.Application;
using Offboarding.Infrastructure;
using Offboarding.Presentation;
using Performance.Application;
using Performance.Infrastructure;
using Performance.Presentation;
using Benefits.Application;
using Benefits.Infrastructure;
using Benefits.Presentation;
using Overtime.Application;
using Overtime.Infrastructure;
using Overtime.Presentation;
using Payroll.Application;
using Recruitment.Infrastructure;
using Recruitment.Presentation;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var services = builder.Services;
services.AddHttpContextAccessor();
services.AddScoped<CompanyAccess>();
services.AddScoped<ICompanyContext>(sp => sp.GetRequiredService<CompanyAccess>());
var maxDocumentBytes = config.GetValue<long?>("Documents:MaxFileSizeBytes") ??
    DocumentStorageSettings.DefaultMaxFileSizeBytes;
services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxDocumentBytes + 1024 * 1024);
var organizationEnabled = config.GetValue("Organization:Enabled", true);
if (organizationEnabled)
{
    services.AddOrganizationInfrastructure(config, builder.Environment);
    services.AddCareersOrganizationDirectory();
    services.AddApprovalsInfrastructure(config);
    services.AddLeaveInfrastructure(config);
    services.AddSchedulingInfrastructure(config);
    services.AddScheduleChangeIntegration<SchedulingBackgroundCompany>();
    services.AddScoped<ISchedulingAccess, SchedulingAccess>();
    services.AddTimekeepingInfrastructure(config);
    services.AddAttendanceApprovalIntegration<SchedulingBackgroundCompany>();
    services.AddScoped<IAttendanceApplicationAccess, AttendanceApplicationAccess>();
    services.AddScoped<IAttendanceEvidence, AttendanceEmployeeEvidence>();
    services.AddScoped<IAttendanceWorkConflicts, AttendanceWorkConflicts>();
    services.AddScoped<ILeaveAttendanceConflict, LeaveAttendanceConflict>();
    services.AddScoped<IAttendanceCategoryCatalog, AttendanceCategoryCatalog>();
    services.AddScoped<IScheduleChangeEvidence, AttendanceEmployeeEvidence>();
    services.AddScoped<ITimekeepingAccess, TimekeepingAccess>();
    services.AddPersonnelManagementInfrastructure(config);
    services.AddEmployeeRelationsInfrastructure(config);
    services.AddRecruitmentInfrastructure(config);
    services.AddOnboarding(config);
    services.AddOffboarding(config);
    services.AddPerformance(config);
    services.AddBenefits(config);
    services.AddOvertime(config);
    services.AddScoped<IScheduleOvertimeCheck, OvertimeScheduleConflictCheck>();
    services.AddScoped<IExpectedWorkSource, SchedulingExpectedWorkSource>();
    services.AddScoped<IPayrollCompensationScheduleReader, PayrollCompensationScheduleReader>();
    services.AddScoped<IOvertimeAccess, OvertimeAccess>();
    services.AddScoped<IOvertimePolicyDirectory, OvertimePolicyDirectory>();
    services.AddScoped<IOvertimeRequestDirectory, OvertimeRequestDirectory>();
    services.AddScoped<IOvertimeRecoveryCompany, EmploymentApprovalRecoveryCompany>();
    services.AddScoped<IOvertimeAttendanceEvidence, OvertimeAttendanceEvidence>();
    services.AddScoped<IOvertimeCtoLedger, OvertimeCtoLedger>();
    services.AddScoped<IBenefitsAccess, BenefitsAccess>();
    services.AddScoped<IBenefitsDirectory, BenefitsDirectory>();
    services.AddScoped<IBenefitEvidence, EmployeeFileBenefitEvidence>();
    services.AddScoped<IBenefitRecoveryCompany, EmploymentApprovalRecoveryCompany>();
    services.AddScoped<IBenefitLifecycleSources, BenefitLifecycleSources>();
    services.AddScoped<IPerformanceAccess, PerformanceAccess>();
    services.AddScoped<IPerformanceDirectory, PerformanceDirectory>();
    services.AddScoped<IPerformanceEvidence, EmployeeFilePerformanceEvidence>();
    services.AddScoped<IPerformanceRelatedSources, PerformanceRelatedSources>();
    services.AddScoped<IOffboardingAccess, OffboardingAccess>();
    services.AddScoped<IOffboardingDirectory, OffboardingDirectory>();
    services.AddScoped<ISeparationDirectory, SeparationDirectory>();
    services.AddScoped<IOffboardingRecoveryCompany, EmploymentApprovalRecoveryCompany>();
    services.AddScoped<IPerformanceRecoveryCompany, EmploymentApprovalRecoveryCompany>();
    services.AddScoped<IOffboardingSourceDirectory, OffboardingSourceDirectory>();
    services.AddScoped<IOffboardingReadiness, OffboardingReadiness>();
    services.AddScoped<IOffboardingExecutionGateway, OffboardingExecutionGateway>();
    services.AddScoped<IOnboardingAccess, OnboardingAccess>();
    services.AddScoped<IOnboardingDirectory, OnboardingDirectory>();
    services.AddScoped<IOnboardingSources, OnboardingSources>();
    services.AddScoped<IOnboardingReadiness, OnboardingReadiness>();
    services.AddScoped<IRecruitmentAccess, RecruitmentAccess>();
    services.AddScoped<IManpowerDirectory, ManpowerDirectory>();
    services.AddScoped<RecruitmentPrivateFileStorage>();
    services.AddScoped<IManpowerFileStorage, ManpowerFileStorage>();
    services.AddScoped<ICandidateFileStorage, CandidateFileStorage>();
    services.AddScoped<ICandidateEmploymentDirectory, CandidateEmploymentDirectory>();
    services.AddScoped<ICareersDirectory, CareersDirectory>();
    services.AddScoped<IEmployeeApplicationDocumentSource, RecruitmentEmployeeApplicationDocumentSource>();
    services.AddScoped<IHiredCandidateEmployeeFileAccess, RecruitmentEmployeeApplicationDocumentSource>();
    services.AddScoped<IInterviewAvailability, InterviewScheduleAvailability>();
    services.AddSingleton<ICareersPolicy, CareersPolicy>();
    services.AddScoped<ICareerEmail, CareersEmail>();
    services.AddScoped<IManpowerRecoveryCompany, ManpowerRecoveryCompany>();
    services.AddScoped<IVacancyDirectory, VacancyDirectory>();
    services.AddScoped<IEmployeeRelationsAccess, EmployeeRelationsAccess>();
    services.AddScoped<IDisciplinaryActionPersonnelExecutor, DisciplinaryActionPersonnelExecutor>();
    services.AddScoped<IContractBackgroundCompany, PersonnelContractBackgroundCompany>();
    services.AddScoped<IPersonnelAccess, PersonnelAccess>();
    services.AddScoped<IPersonnelEmployeeDirectory, PersonnelEmployeeDirectory>();
    services.AddScoped<IPersonnelMovementDirectory, PersonnelEmployeeDirectory>();
    services.AddScoped<IPersonnelMovementExecutor, PersonnelMovementExecutor>();
    services.AddScoped<IPersonnelHistoryReader, PersonnelHistoryReader>();
    services.AddScoped<IContractFileStorage, PersonnelContractFileStorage>();
    services.AddLeaveApprovalIntegration<LeaveRecoveryCompany>();
    services.AddScoped<ApprovalAccess>();
    services.AddScoped<IApprovalAccess>(sp => sp.GetRequiredService<ApprovalAccess>());
    services.AddScoped<IApprovalExecutionAccess>(sp => sp.GetRequiredService<ApprovalAccess>());
    services.AddScoped<IApprovalInboxAccess>(sp => sp.GetRequiredService<ApprovalAccess>());
    services.AddScoped<LeaveAccess>();
    services.AddScoped<ILeaveAccess>(sp => sp.GetRequiredService<LeaveAccess>());
    services.AddScoped<IEmployeeDirectory, EmployeeDirectory>();
    services.AddScoped<IEmployeeReadScopeResolver, EmployeeReadScopeResolver>();
}
else services.AddScoped<IEmployeeDirectory, UnconfiguredEmployeeDirectory>();
services.AddIdentityInfrastructure(config);
services.AddNavigationInfrastructure(config);
services.AddScoped<INavigationIdentityDirectory, NavigationIdentityDirectory>();
services.AddScoped<IPermissionReferenceDirectory, NavigationPermissionReferenceDirectory>();
services.AddScoped<Organization.Application.Interfaces.IDepartmentUsageDirectory, DepartmentIdentityUsage>();
var mvc = services.AddControllers().AddApplicationPart(typeof(UsersController).Assembly)
    .AddApplicationPart(typeof(NavigationController).Assembly);
if (organizationEnabled) mvc.AddApplicationPart(typeof(EmployeesController).Assembly)
    .AddApplicationPart(typeof(ApprovalWorkflowsController).Assembly)
    .AddApplicationPart(typeof(LeaveTypesController).Assembly)
    .AddApplicationPart(typeof(ShiftsController).Assembly)
    .AddApplicationPart(typeof(RawAttendanceController).Assembly)
    .AddApplicationPart(typeof(ContractTypesController).Assembly)
    .AddApplicationPart(typeof(EmployeeRelationsReferencesController).Assembly)
    .AddApplicationPart(typeof(RecruitmentSettingsController).Assembly)
    .AddApplicationPart(typeof(OnboardingTemplatesController).Assembly)
    .AddApplicationPart(typeof(OffboardingTemplatesController).Assembly)
    .AddApplicationPart(typeof(PerformanceTemplatesController).Assembly)
    .AddApplicationPart(typeof(BenefitPlansController).Assembly)
    .AddApplicationPart(typeof(OvertimePoliciesController).Assembly);
else mvc.ConfigureApplicationPartManager(parts =>
{
    var organizationAssembly = typeof(EmployeesController).Assembly;
    var approvalsAssembly = typeof(ApprovalWorkflowsController).Assembly;
    var leaveAssembly = typeof(LeaveTypesController).Assembly;
    var timekeepingAssembly = typeof(RawAttendanceController).Assembly;
    var personnelAssembly = typeof(ContractTypesController).Assembly;
    var employeeRelationsAssembly = typeof(EmployeeRelationsReferencesController).Assembly;
    foreach (var part in parts.ApplicationParts.OfType<Microsoft.AspNetCore.Mvc.ApplicationParts.AssemblyPart>()
                 .Where(part => part.Assembly == organizationAssembly || part.Assembly == approvalsAssembly ||
                     part.Assembly == leaveAssembly || part.Assembly == typeof(ShiftsController).Assembly ||
                     part.Assembly == timekeepingAssembly || part.Assembly == personnelAssembly ||
                     part.Assembly == employeeRelationsAssembly || part.Assembly == typeof(RecruitmentSettingsController).Assembly ||
                     part.Assembly == typeof(OnboardingTemplatesController).Assembly ||
                     part.Assembly == typeof(OffboardingTemplatesController).Assembly ||
                     part.Assembly == typeof(PerformanceTemplatesController).Assembly ||
                     part.Assembly == typeof(BenefitPlansController).Assembly ||
                     part.Assembly == typeof(OvertimePoliciesController).Assembly).ToList())
        parts.ApplicationParts.Remove(part);
});
services.AddProblemDetails();
services.AddExceptionHandler<ApiExceptionHandler>();
var (origin, certificateFiles) = BrowserSecurity.Configure(builder);
using var dataProtectionCertificates = certificateFiles;
services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origin).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    foreach (var policy in new[] { "login", "refresh", "mfa", "recovery", "sso", "integration" })
        o.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    foreach (var (policy, limit, window) in new[] { ("careers-read", 120, 1), ("careers-email", 5, 10), ("careers-write", 20, 1) })
        o.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(window) }));
});

var secret = config["Jwt:SecretKey"];
var minutes = config.GetValue("Jwt:AccessTokenMinutes", 15);
if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 || minutes is < 1 or > 60 ||
    string.IsNullOrWhiteSpace(config["Jwt:Issuer"]) || string.IsNullOrWhiteSpace(config["Jwt:Audience"]))
    throw new InvalidOperationException("Configure JWT issuer, audience, secret (32+ bytes) and lifetime (1–60 minutes).");
var jwt = new JwtSettings(config["Jwt:Issuer"]!, config["Jwt:Audience"]!,
    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), minutes);
services.AddSingleton(jwt);
services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.IncludeErrorDetails = false;
    options.TokenValidationParameters = new()
    {
        ValidateIssuerSigningKey = true, IssuerSigningKey = jwt.Key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true, ValidIssuer = jwt.Issuer,
        ValidateAudience = true, ValidAudience = jwt.Audience,
        ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        NameClaimType = "name", RoleClaimType = "role"
    };
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = TokenAccess.ValidateAsync
    };
});
services.AddAuthorization(o =>
{
    o.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim("principal_type", "human").Build();
    o.FallbackPolicy = o.DefaultPolicy;
    o.AddPolicy("recent", policy => policy.RequireAuthenticatedUser().RequireClaim("principal_type", "human")
        .RequireAssertion(PermissionPolicyProvider.IsRecent));
});
services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
services.AddEndpointsApiExplorer();
services.AddSwaggerGen(o =>
{
    o.CustomSchemaIds(type => type.FullName?.Replace("+", ".") ?? type.Name);
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer" });
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use((ctx, next) => BrowserSecurity.RequireTransport(ctx, next, app.Environment.IsDevelopment()));
app.UseRouting();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(CompanyAccess.GuardAsync);
app.Use((ctx, next) => BrowserSecurity.CheckRequest(ctx, next, origin));
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapControllers();
app.Run();

public partial class Program;

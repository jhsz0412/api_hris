using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class CareersDirectory(ICareersOrganizationDirectory source, ICandidateEmploymentDirectory employees,
    EmployeeDocumentService documents, CurrentAccess current) : ICareersDirectory
{
    public async Task<CareerEmployer?> EmployerAsync(string companyCode, CancellationToken ct) =>
        Map(await source.ActiveCompanyAsync(companyCode, ct));

    public async Task<CareerEmployer?> EmployeeEmployerAsync(Guid companyId, CancellationToken ct) =>
        Map(await source.ActiveCompanyAsync(companyId, ct));

    public async Task<CareerLabels> LabelsAsync(Guid companyId, Guid departmentId, Guid employmentTypeId, Guid? locationId, CancellationToken ct)
    {
        var labels = await source.LabelsAsync(companyId, departmentId, employmentTypeId, locationId, ct);
        return new(labels.Department, labels.EmploymentType, labels.Location);
    }

    public async Task<InternalOpportunityOptions> EmployeeOptionsAsync(RecruitmentActor actor, CancellationToken ct)
    {
        if (actor.EmployeeId is not Guid id) throw new UnauthorizedAccessException();
        var person = (await employees.EmployeesAsync(actor.CompanyId, [id], ct)).SingleOrDefault(x => x.Id == id && x.Eligible)
            ?? throw new UnauthorizedAccessException();
        if (!current.Grants.Any(x => x.CompanyId == actor.CompanyId && x.Permission == "employees.documents.self.read" &&
            x.ScopeType is ScopeType.Own or ScopeType.Organization)) return new(person.Name, []);
        var available = (await documents.ListSelfAsync(ct)).Where(x => x.EmployeeId == id && !x.IsExpired && x.VerificationStatus == "Verified" && x.CurrentVersionId != Guid.Empty)
            .Select(x => new InternalDocumentOption(x.Id, x.CurrentVersionId, $"{x.DocumentTypeName} · {x.OriginalFileName}"));
        return new(person.Name, available.ToArray());
    }

    private static CareerEmployer? Map(CareersCompany? company) => company is null ? null : new(company.Id, company.Code, company.DisplayName, company.TimeZone);
}

internal sealed class CareersPolicy(IConfiguration configuration) : ICareersPolicy
{
    public CareerPolicy? ForCompany(string companyCode)
    {
        var section = configuration.GetSection("Recruitment:Careers:Companies").GetSection(companyCode);
        var version = section["PrivacyVersion"]?.Trim();
        var notice = section["PrivacyNotice"]?.Trim();
        return version is { Length: > 0 and <= 80 } && notice is { Length: > 0 and <= 12000 }
            ? new CareerPolicy(version, notice, section.GetValue("PublicEnabled", false)) : null;
    }
}

internal sealed class CareersEmail(ITransactionalEmail delivery, IConfiguration configuration, ILogger<CareersEmail> logger) : ICareerEmail
{
    public bool Enabled => delivery.DeliveryEnabled;

    public async Task SendVerificationAsync(string email, string company, Guid postingId, string code, CancellationToken ct)
    {
        var origin = new Uri(configuration["Cors:Origin"] ?? throw new InvalidOperationException("The careers frontend origin is unavailable."));
        var link = new Uri(origin, $"/careers/{Uri.EscapeDataString(company)}/jobs/{postingId:D}/apply#verify={Uri.EscapeDataString(code)}");
        try
        {
            await delivery.SendAsync(email, "Verify your recruitment email", $"Continue your job application within 30 minutes:\n\n{link.AbsoluteUri}\n\n" +
                "If you did not request this email, you can ignore it. Do not share this link.", ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Careers verification email failed with {ErrorType}.", error.GetType().Name);
        }
    }

    public async Task<bool> SendApplicantUpdateAsync(string email, string subject, string message, CancellationToken ct)
    {
        try
        {
            await delivery.SendAsync(email, subject, message, ct);
            return true;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Recruitment applicant notification failed with {ErrorType}.", error.GetType().Name);
            return false;
        }
    }

    public async Task<bool> SendOfferAsync(string email, string company, string offerNumber, DateOnly validThrough,
        string accessCode, CancellationToken ct)
    {
        try
        {
            var origin = new Uri(configuration["Cors:Origin"] ?? throw new InvalidOperationException("The careers frontend origin is unavailable."));
            var link = new Uri(origin, $"/careers/{Uri.EscapeDataString(company)}/offer#access={Uri.EscapeDataString(accessCode)}");
            await delivery.SendAsync(email, "Your job offer is ready",
                $"A job offer ({offerNumber}) is ready for your review. Please respond by {validThrough:yyyy-MM-dd}:\n\n" +
                $"{link.AbsoluteUri}\n\nThis private link is for you only. If you did not expect this offer, contact the recruiting team.",
                ct);
            return true;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Job offer email failed with {ErrorType}.", error.GetType().Name);
            return false;
        }
    }
}

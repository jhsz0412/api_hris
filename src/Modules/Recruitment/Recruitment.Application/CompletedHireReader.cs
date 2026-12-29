namespace Recruitment.Application;

public sealed record CompletedHire(Guid OfferId, Guid EmployeeId, string OfferNumber);

public interface ICompletedHireReader
{
    Task<CompletedHire[]> ListAsync(Guid companyId, CancellationToken ct);
}

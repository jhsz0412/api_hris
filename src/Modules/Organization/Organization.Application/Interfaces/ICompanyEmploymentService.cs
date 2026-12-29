using Organization.Application.DTOs;

namespace Organization.Application.Interfaces;

public interface ICompanyEmploymentService
{
    Task<CompanyEmploymentResponse> TransferAsync(Guid employeeId, CrossCompanyEmploymentRequest request, CancellationToken ct);
    Task<CompanyEmploymentResponse> AddConcurrentAsync(Guid employeeId, CrossCompanyEmploymentRequest request, CancellationToken ct);
    Task<Guid> AddAssignmentAsync(Guid employeeId, AdditionalAssignmentRequest request, CancellationToken ct);
    Task<CompanySeparationResponse> SeparateAsync(Guid employeeId, CompanySeparationRequest request, CancellationToken ct);
}

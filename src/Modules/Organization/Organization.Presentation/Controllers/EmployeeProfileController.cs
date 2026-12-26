using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/employees/{employeeId:guid}")]
public sealed class EmployeeProfileController(EmployeeProfileService service) : ControllerBase
{
    [HttpGet("profile"), Authorize(Policy = "permission:employees.read")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> Profile(Guid employeeId, CancellationToken ct) =>
        service.GetAsync(employeeId, IdentifiersVisible(), ct);

    [HttpPut("personal-information"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> SavePersonalInformation(Guid employeeId,
        EmployeePersonalInformationRequest request, CancellationToken ct) =>
        service.SavePersonalInformationAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("contact-information"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> SaveContactInformation(Guid employeeId,
        EmployeeContactInformationRequest request, CancellationToken ct) =>
        service.SaveContactInformationAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPost("addresses"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateAddress(Guid employeeId, EmployeeAddressRequest request,
        CancellationToken ct) =>
        service.CreateAddressAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("addresses/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateAddress(Guid employeeId, Guid id, EmployeeAddressRequest request,
        CancellationToken ct) =>
        service.UpdateAddressAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("addresses/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteAddress(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteAddressAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("emergency-contacts"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateEmergencyContact(Guid employeeId,
        EmployeeEmergencyContactRequest request, CancellationToken ct) =>
        service.CreateEmergencyContactAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("emergency-contacts/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateEmergencyContact(Guid employeeId, Guid id,
        EmployeeEmergencyContactRequest request, CancellationToken ct) =>
        service.UpdateEmergencyContactAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("emergency-contacts/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteEmergencyContact(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteEmergencyContactAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("family-members"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateFamilyMember(Guid employeeId, EmployeeFamilyMemberRequest request,
        CancellationToken ct) =>
        service.CreateFamilyMemberAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("family-members/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateFamilyMember(Guid employeeId, Guid id,
        EmployeeFamilyMemberRequest request, CancellationToken ct) =>
        service.UpdateFamilyMemberAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("family-members/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteFamilyMember(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteFamilyMemberAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("government-identifications"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateGovernmentIdentification(Guid employeeId,
        EmployeeGovernmentIdentificationRequest request, CancellationToken ct) =>
        service.CreateGovernmentIdentificationAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("government-identifications/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateGovernmentIdentification(Guid employeeId, Guid id,
        EmployeeGovernmentIdentificationRequest request, CancellationToken ct) =>
        service.UpdateGovernmentIdentificationAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("government-identifications/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteGovernmentIdentification(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteGovernmentIdentificationAsync(employeeId, id, request, IdentifiersVisible(), ct);

    private bool IdentifiersVisible() => User.HasClaim("permission", "employees.identifiers.read");
}

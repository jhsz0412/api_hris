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

    [HttpPost("education"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateEducation(Guid employeeId, EmployeeEducationRequest request,
        CancellationToken ct) =>
        service.CreateEducationAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("education/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateEducation(Guid employeeId, Guid id,
        EmployeeEducationRequest request, CancellationToken ct) =>
        service.UpdateEducationAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("education/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteEducation(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteEducationAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("work-experiences"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateWorkExperience(Guid employeeId,
        EmployeeWorkExperienceRequest request, CancellationToken ct) =>
        service.CreateWorkExperienceAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("work-experiences/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateWorkExperience(Guid employeeId, Guid id,
        EmployeeWorkExperienceRequest request, CancellationToken ct) =>
        service.UpdateWorkExperienceAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("work-experiences/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteWorkExperience(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteWorkExperienceAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("eligibilities"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateEligibility(Guid employeeId,
        EmployeeEligibilityRequest request, CancellationToken ct) =>
        service.CreateEligibilityAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("eligibilities/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateEligibility(Guid employeeId, Guid id,
        EmployeeEligibilityRequest request, CancellationToken ct) =>
        service.UpdateEligibilityAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("eligibilities/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteEligibility(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteEligibilityAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("licenses"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateLicense(Guid employeeId, EmployeeLicenseRequest request,
        CancellationToken ct) =>
        service.CreateLicenseAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("licenses/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateLicense(Guid employeeId, Guid id,
        EmployeeLicenseRequest request, CancellationToken ct) =>
        service.UpdateLicenseAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("licenses/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteLicense(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteLicenseAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("trainings"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateTraining(Guid employeeId, EmployeeTrainingRequest request,
        CancellationToken ct) =>
        service.CreateTrainingAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("trainings/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateTraining(Guid employeeId, Guid id,
        EmployeeTrainingRequest request, CancellationToken ct) =>
        service.UpdateTrainingAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("trainings/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteTraining(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteTrainingAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("skills"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateSkill(Guid employeeId, EmployeeSkillRequest request,
        CancellationToken ct) =>
        service.CreateSkillAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("skills/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateSkill(Guid employeeId, Guid id,
        EmployeeSkillRequest request, CancellationToken ct) =>
        service.UpdateSkillAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("skills/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteSkill(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteSkillAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpPost("references"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> CreateReference(Guid employeeId, EmployeeReferenceRequest request,
        CancellationToken ct) =>
        service.CreateReferenceAsync(employeeId, request, IdentifiersVisible(), ct);

    [HttpPut("references/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> UpdateReference(Guid employeeId, Guid id,
        EmployeeReferenceRequest request, CancellationToken ct) =>
        service.UpdateReferenceAsync(employeeId, id, request, IdentifiersVisible(), ct);

    [HttpDelete("references/{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeProfileResponse> DeleteReference(Guid employeeId, Guid id,
        [FromBody] EmployeeProfileDeleteRequest request, CancellationToken ct) =>
        service.DeleteReferenceAsync(employeeId, id, request, IdentifiersVisible(), ct);

    private bool IdentifiersVisible() => User.HasClaim("permission", "employees.identifiers.read");
}

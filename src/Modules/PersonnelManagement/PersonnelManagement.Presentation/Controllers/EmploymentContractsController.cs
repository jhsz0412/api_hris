using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonnelManagement.Application;

namespace PersonnelManagement.Presentation.Controllers;

[ApiController, Route("api/personnel/contracts")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmploymentContractsController(EmploymentContractService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<EmploymentContractResponse[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<EmploymentContractOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<EmploymentContractResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public Task<EmploymentContractResponse> Create(EmploymentContractInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public Task<EmploymentContractResponse> Update(Guid id, EmploymentContractInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] string? rowVersion, CancellationToken ct)
    {
        var supplied = rowVersion ?? (Request.Query.ContainsKey("rowVersion") ? string.Empty : null);
        await service.DeleteAsync(id, ParseVersion(supplied), ct);
        return NoContent();
    }

    private static byte[] ParseVersion(string? version)
    {
        if (version is null) throw new ArgumentException("The row version is required.");
        try { return Convert.FromBase64String(version); }
        catch (FormatException) { throw new ArgumentException("The row version is invalid."); }
    }
}

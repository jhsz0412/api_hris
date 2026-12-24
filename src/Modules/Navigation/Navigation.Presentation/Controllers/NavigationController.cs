using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Navigation.Application.DTOs;
using Navigation.Application.Services;

namespace Navigation.Presentation.Controllers;

[ApiController, Route("api/navigation")]
public sealed class NavigationController(NavigationService navigation) : ControllerBase
{
    [HttpGet("tree")]
    public Task<NavigationTreeResponse[]> Tree(CancellationToken ct) =>
        navigation.CurrentTreeAsync(ct);

    [HttpGet("sections"), Authorize(Policy = "permission:navigation.menus.read")]
    public Task<MenuSectionResponse[]> Sections(CancellationToken ct) =>
        navigation.SectionsAsync(ct);

    [HttpPost("sections"), Authorize(Policy = "permission:navigation.sections.manage")]
    public Task<MenuSectionResponse> CreateSection(MenuSectionRequest request, CancellationToken ct) =>
        navigation.CreateSectionAsync(request, ct);

    [HttpPut("sections/{id:guid}"), Authorize(Policy = "permission:navigation.sections.manage")]
    public Task<MenuSectionResponse> UpdateSection(Guid id, MenuSectionRequest request, CancellationToken ct) =>
        navigation.UpdateSectionAsync(id, request, ct);

    [HttpDelete("sections/{id:guid}"), Authorize(Policy = "permission:navigation.sections.manage")]
    public async Task<IActionResult> DeleteSection(Guid id, CancellationToken ct)
    {
        await navigation.DeleteSectionAsync(id, ct);
        return NoContent();
    }

    [HttpPost("sections/reorder"), Authorize(Policy = "permission:navigation.sections.manage")]
    public Task<MenuSectionResponse[]> ReorderSections(ReorderSectionsRequest request, CancellationToken ct) =>
        navigation.ReorderSectionsAsync(request, ct);

    [HttpGet("items"), Authorize(Policy = "permission:navigation.menus.read")]
    public Task<MenuItemResponse[]> Items(CancellationToken ct) =>
        navigation.ItemsAsync(ct);

    [HttpPost("items"), Authorize(Policy = "permission:navigation.menus.manage")]
    public Task<MenuItemResponse> CreateItem(MenuItemRequest request, CancellationToken ct) =>
        navigation.CreateItemAsync(request, ct);

    [HttpPut("items/{id:guid}"), Authorize(Policy = "permission:navigation.menus.manage")]
    public Task<MenuItemResponse> UpdateItem(Guid id, MenuItemRequest request, CancellationToken ct) =>
        navigation.UpdateItemAsync(id, request, ct);

    [HttpDelete("items/{id:guid}"), Authorize(Policy = "permission:navigation.menus.manage")]
    public async Task<IActionResult> DeleteItem(Guid id, CancellationToken ct)
    {
        await navigation.DeleteItemAsync(id, ct);
        return NoContent();
    }

    [HttpPost("items/reorder"), Authorize(Policy = "permission:navigation.menus.manage")]
    public Task<MenuItemResponse[]> ReorderItems(ReorderMenuItemsRequest request, CancellationToken ct) =>
        navigation.ReorderItemsAsync(request, ct);

    [HttpGet("options"), Authorize(Policy = "permission:navigation.menus.read")]
    public Task<NavigationOptionsResponse> Options(CancellationToken ct) =>
        navigation.OptionsAsync(ct);

    [HttpPost("preview"), Authorize(Policy = "permission:navigation.preview.read")]
    public Task<NavigationPreviewResponse> Preview(NavigationPreviewRequest request, CancellationToken ct) =>
        navigation.PreviewAsync(request, ct);

    [HttpGet("audit"), Authorize(Policy = "permission:navigation.audit.read")]
    public Task<NavigationPageResult<NavigationAuditLogResponse>> Audit([FromQuery] NavigationAuditQuery query,
        CancellationToken ct) => navigation.AuditAsync(query, ct);
}

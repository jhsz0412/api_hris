using System.ComponentModel.DataAnnotations;
using Navigation.Domain.Entities;

namespace Navigation.Application.DTOs;

public sealed record MenuSectionRequest(
    [Required, MaxLength(64)] string Code,
    [Required, MaxLength(100)] string Label,
    [MaxLength(500)] string? Description,
    [Range(0, int.MaxValue)] int SortOrder,
    bool IsActive,
    byte[]? RowVersion = null);

public sealed record MenuItemRequest(
    [Required, MaxLength(64)] string Code,
    [Required, MaxLength(100)] string Label,
    [MaxLength(500)] string? Description,
    [Required] Guid MenuSectionId,
    Guid? ParentMenuItemId,
    [Required, MaxLength(64)] string Icon,
    [MaxLength(256)] string? Route,
    [MaxLength(2048)] string? ExternalUrl,
    MenuType MenuType,
    PermissionMatchMode PermissionMatchMode,
    [MaxLength(100)] string[]? Permissions,
    [Range(0, int.MaxValue)] int SortOrder,
    bool IsActive,
    bool IsVisible,
    bool IsSearchable,
    bool OpenInNewTab,
    byte[]? RowVersion = null);

public sealed record ReorderSectionsRequest([Required] Guid[] SectionIds);

public sealed record MenuItemPositionRequest(
    Guid Id,
    Guid MenuSectionId,
    Guid? ParentMenuItemId,
    [Range(0, int.MaxValue)] int SortOrder);

public sealed record ReorderMenuItemsRequest([Required] MenuItemPositionRequest[] Items);

public sealed record NavigationPreviewRequest([Required, MinLength(1), MaxLength(50)] Guid[] RoleIds);

public sealed record NavigationAuditQuery(
    [Range(1, 1000000)] int Page = 1,
    [Range(1, 100)] int PageSize = 50,
    [MaxLength(64)] string? EntityType = null,
    [MaxLength(64)] string? Action = null,
    [MaxLength(100)] string? Search = null);

public sealed record NavigationTreeResponse(
    Guid Id,
    string Code,
    string Label,
    string? Description,
    int SortOrder,
    NavigationTreeItem[] Items);

public sealed record NavigationTreeItem(
    Guid Id,
    string Code,
    string Label,
    string? Description,
    string Icon,
    string? Route,
    string? ExternalUrl,
    MenuType MenuType,
    PermissionMatchMode PermissionMatchMode,
    int SortOrder,
    bool IsSearchable,
    bool OpenInNewTab,
    NavigationTreeItem[] Children);

public sealed record MenuSectionResponse(
    Guid Id,
    string Code,
    string Label,
    string? Description,
    int SortOrder,
    bool IsActive,
    int ItemCount,
    byte[] RowVersion);

public sealed record MenuItemResponse(
    Guid Id,
    string Code,
    string Label,
    string? Description,
    Guid MenuSectionId,
    Guid? ParentMenuItemId,
    string Icon,
    string? Route,
    string? ExternalUrl,
    MenuType MenuType,
    PermissionMatchMode PermissionMatchMode,
    string[] Permissions,
    int SortOrder,
    bool IsActive,
    bool IsVisible,
    bool IsSearchable,
    bool IsSystem,
    bool OpenInNewTab,
    byte[] RowVersion);

public sealed record NavigationPermissionOption(
    Guid Id,
    string Code,
    string Name,
    string Module,
    string? Description,
    bool IsActive);

public sealed record NavigationRoleOption(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive,
    bool IsSystemRole,
    string[] PermissionCodes);

public sealed record NavigationOptionsResponse(
    NavigationPermissionOption[] Permissions,
    NavigationRoleOption[] Roles,
    string[] Routes);

public sealed record NavigationPreviewResponse(
    Guid[] RoleIds,
    string[] Roles,
    string[] Permissions,
    NavigationTreeResponse[] Sections);

public sealed record NavigationAuditLogResponse(
    Guid Id,
    string EntityType,
    Guid EntityId,
    string Action,
    string? OldValues,
    string? NewValues,
    Guid? PerformedByUserId,
    DateTime PerformedAtUtc,
    string? CorrelationId);

public sealed record NavigationPageResult<T>(T[] Items, int Total);

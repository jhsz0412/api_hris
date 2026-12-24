namespace Navigation.Domain.Entities;

public enum MenuType
{
    Group = 1,
    InternalLink = 2,
    ExternalLink = 3
}

public enum PermissionMatchMode
{
    All = 1,
    Any = 2
}

namespace ClinicAppointmentSystem.ViewModels.Admin;

/// <summary>Row in the admin user list.</summary>
public class UserListItemViewModel
{
    public string Id         { get; set; } = string.Empty;
    public string FullName   { get; set; } = string.Empty;
    public string Email      { get; set; } = string.Empty;
    public string Role       { get; set; } = string.Empty;
    public bool   IsActive   { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Paged user list with search filter.</summary>
public class UserListViewModel
{
    public IList<UserListItemViewModel> Users       { get; set; } = [];
    public string? Search      { get; set; }
    public string? RoleFilter  { get; set; }
    public int     Page        { get; set; } = 1;
    public int     TotalPages  { get; set; }
    public int     PageSize    { get; set; } = 20;
}

/// <summary>Change role form.</summary>
public class ChangeRoleViewModel
{
    public string UserId   { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email    { get; set; } = string.Empty;
    public string CurrentRole { get; set; } = string.Empty;
    public string NewRole     { get; set; } = string.Empty;
}

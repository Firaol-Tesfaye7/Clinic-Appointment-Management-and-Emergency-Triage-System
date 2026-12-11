using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ClinicAppointmentSystem.ViewModels.Admin;

// ── Department ViewModels ──────────────────────────────────────────────────

public class DepartmentListItemViewModel
{
    public int    Id           { get; set; }
    public string Name         { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? IconClass   { get; set; }
    public bool   IsActive     { get; set; }
    public int    DoctorCount  { get; set; }
    public int    ServiceCount { get; set; }
}

public class DepartmentFormViewModel
{
    public int? Id { get; set; }   // null on create

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    [MaxLength(100)]
    public string? IconClass { get; set; }
}

// ── Medical Service ViewModels ─────────────────────────────────────────────

public class ServiceListItemViewModel
{
    public int     Id             { get; set; }
    public string  Name           { get; set; } = string.Empty;
    public string? Description    { get; set; }
    public string  DepartmentName { get; set; } = string.Empty;
    public int     DurationMinutes { get; set; }
    public decimal Fee            { get; set; }
    public bool    IsActive       { get; set; }
    public int     AppointmentCount { get; set; }

    /// <summary>Number of doctors assigned to provide this service.</summary>
    public int     AssignedDoctorCount { get; set; }
}

public class ServiceFormViewModel
{
    public int? Id { get; set; }   // null on create

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Required]
    public int DepartmentId { get; set; }

    [Range(5, 240)]
    public int DurationMinutes { get; set; } = 30;

    [Range(0, 100000)]
    public decimal Fee { get; set; }

    public IList<SelectListItem> DepartmentList { get; set; } = [];
}

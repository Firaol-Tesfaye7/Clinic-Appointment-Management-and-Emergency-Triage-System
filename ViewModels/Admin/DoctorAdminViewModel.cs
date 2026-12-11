using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ClinicAppointmentSystem.ViewModels.Admin;

/// <summary>Row in the admin doctor list.</summary>
public class DoctorListItemViewModel
{
    public int    DoctorProfileId { get; set; }
    public string UserId          { get; set; } = string.Empty;
    public string FullName        { get; set; } = string.Empty;
    public string Email           { get; set; } = string.Empty;
    public string Specialization  { get; set; } = string.Empty;
    public string DepartmentName  { get; set; } = string.Empty;
    public bool   IsActive        { get; set; }
    public int    AppointmentCount { get; set; }
}

/// <summary>Create or edit a doctor account + profile in one form.</summary>
public class DoctorFormViewModel
{
    // Identity fields (only required on Create; hidden on Edit)
    [Required, EmailAddress, MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(100), Required]
    public string FirstName { get; set; } = string.Empty;

    [MaxLength(100), Required]
    public string LastName { get; set; } = string.Empty;

    [DataType(DataType.Date)]
    public DateTime? DateOfBirth { get; set; }

    public string? Gender { get; set; }

    // Password — required only on create
    [DataType(DataType.Password), MinLength(8)]
    public string? Password { get; set; }

    // Profile fields
    [Required, MaxLength(200)]
    public string Specialization { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? LicenseNumber { get; set; }

    [Range(0, 60)]
    public int YearsOfExperience { get; set; }

    public string? Bio { get; set; }

    [Required]
    public int DepartmentId { get; set; }

    // For edit only
    public string? UserId          { get; set; }
    public int?    DoctorProfileId { get; set; }

    // Dropdowns
    public IList<SelectListItem> DepartmentList { get; set; } = [];
}

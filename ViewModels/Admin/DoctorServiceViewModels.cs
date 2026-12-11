using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.ViewModels.Admin;

/// <summary>One row on the Admin → Doctor Services list page.</summary>
public class DoctorServiceListItemViewModel
{
    public int DoctorProfileId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string Specialization { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public bool IsActive { get; set; }

    /// <summary>Number of services assigned to this doctor.</summary>
    public int AssignedCount { get; set; }

    /// <summary>Number of active services in the doctor's department (the pool).</summary>
    public int DepartmentServiceCount { get; set; }

    /// <summary>Comma-separated assigned service names (short list, for the table tooltip).</summary>
    public string AssignedSummary { get; set; } = string.Empty;
}

/// <summary>
/// Edit form: every active service of the doctor's department with a checkbox;
/// checked = assigned to the doctor.
/// </summary>
public class DoctorServiceEditViewModel
{
    public int DoctorProfileId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string Specialization { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;

    public List<DoctorServiceOptionViewModel> Options { get; set; } = new();
}

public class DoctorServiceOptionViewModel
{
    public int MedicalServiceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public bool IsActive { get; set; }
    public bool IsAssigned { get; set; }
}

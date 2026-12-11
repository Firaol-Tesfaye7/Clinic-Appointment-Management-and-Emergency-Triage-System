namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Extra information about a user who has the "Doctor" role.
/// Linked 1-to-1 with ApplicationUser.
/// </summary>
public class DoctorProfile
{
    public int Id { get; set; }

    /// <summary>Medical specialty displayed in the UI, e.g. "Cardiologist".</summary>
    public string Specialization { get; set; } = string.Empty;

    /// <summary>Short bio shown on the doctor's public profile page.</summary>
    public string? Bio { get; set; }

    /// <summary>Medical license number – for records only.</summary>
    public string? LicenseNumber { get; set; }

    /// <summary>Years of clinical experience.</summary>
    public int YearsOfExperience { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // ── Foreign keys ──────────────────────────────────────────────────────────

    /// <summary>Points to the ApplicationUser row for this doctor.</summary>
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    /// <summary>The department this doctor belongs to.</summary>
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    // ── Navigation ────────────────────────────────────────────────────────────

    /// <summary>Services this doctor has been assigned (admin-managed, many-to-many).</summary>
    public ICollection<DoctorServiceAssignment> ServiceAssignments { get; set; } = new List<DoctorServiceAssignment>();

    /// <summary>The weekly/daily schedules this doctor has defined.</summary>
    public ICollection<DoctorSchedule> Schedules { get; set; } = new List<DoctorSchedule>();

    /// <summary>All appointments assigned to this doctor.</summary>
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}

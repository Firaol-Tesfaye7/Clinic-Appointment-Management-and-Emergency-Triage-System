namespace ClinicAppointmentSystem.Models;

/// <summary>
/// A clinic department, e.g. "Cardiology" or "General Practice".
/// Doctors belong to a department; services can be linked to departments.
/// </summary>
public class Department
{
    public int Id { get; set; }

    /// <summary>Display name shown in the UI.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Short description shown on the services page.</summary>
    public string? Description { get; set; }

    /// <summary>Optional icon class (e.g. a Bootstrap Icons class).</summary>
    public string? IconClass { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation ────────────────────────────────────────────────────────────

    /// <summary>Doctors assigned to this department.</summary>
    public ICollection<DoctorProfile> Doctors { get; set; } = new List<DoctorProfile>();

    /// <summary>Medical services offered by this department.</summary>
    public ICollection<MedicalService> Services { get; set; } = new List<MedicalService>();
}

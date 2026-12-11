namespace ClinicAppointmentSystem.Models;

/// <summary>
/// A specific service offered by the clinic, e.g. "Blood Pressure Check" or "ECG".
/// Patients pick a service when booking an appointment.
/// </summary>
public class MedicalService
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Typical duration in minutes – used when generating time slots.</summary>
    public int DurationMinutes { get; set; } = 30;

    /// <summary>Indicative fee (educational display only).</summary>
    public decimal Fee { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // ── Foreign key ───────────────────────────────────────────────────────────

    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    // ── Navigation ────────────────────────────────────────────────────────────

    /// <summary>Doctors assigned to provide this service (admin-managed, many-to-many).</summary>
    public ICollection<DoctorServiceAssignment> DoctorAssignments { get; set; } = new List<DoctorServiceAssignment>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}

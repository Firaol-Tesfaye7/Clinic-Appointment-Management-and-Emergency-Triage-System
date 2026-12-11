namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Configures the consultation fee for a specific doctor and appointment type.
/// A doctor may have different fees for First Visit vs. Follow-up.
/// Multiple doctors in the same department have independent fee records.
///
/// Priority: DoctorProfile-specific fee > Department-level fee (if no doctor-specific fee exists).
/// Admins manage this table via the Admin panel.
/// </summary>
public class ConsultationFeeConfig
{
    public int Id { get; set; }

    // ── Scope ────────────────────────────────────────────────────────────────

    /// <summary>
    /// The department this fee applies to. Required.
    /// If DoctorProfileId is null, the fee is a department-level default.
    /// If DoctorProfileId is set, the fee is doctor-specific and overrides the department default.
    /// </summary>
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    /// <summary>
    /// When set, this fee applies only to this specific doctor.
    /// When null, this is a department-wide default.
    /// </summary>
    public int? DoctorProfileId { get; set; }
    public DoctorProfile? Doctor { get; set; }

    // ── Fee ───────────────────────────────────────────────────────────────────

    /// <summary>First Visit or Follow-up.</summary>
    public AppointmentType AppointmentType { get; set; } = AppointmentType.FirstVisit;

    /// <summary>
    /// Payment method this fee applies to (Cash or Online).
    /// Allows different fees for in-clinic cash payment vs. online bank transfer.
    /// </summary>
    public AppointmentPaymentMethod PaymentMethod { get; set; } = AppointmentPaymentMethod.Cash;

    /// <summary>Consultation fee in ETB.</summary>
    public decimal Fee { get; set; }

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>UserId of the admin who created or last updated this config.</summary>
    public string? SetByUserId { get; set; }
}

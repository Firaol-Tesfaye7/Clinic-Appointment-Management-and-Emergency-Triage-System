namespace ClinicAppointmentSystem.Models;

/// <summary>
/// A confirmed booking between a Patient and a Doctor for a specific TimeSlot.
/// Status transitions:  Pending → Confirmed → Completed
///                      Pending → Cancelled
///                      Confirmed → NoShow  (set by background service)
/// </summary>
public class Appointment
{
    public int Id { get; set; }

    /// <summary>Human-readable reference, e.g. "APT-20261101-0042".</summary>
    public string AppointmentNumber { get; set; } = string.Empty;

    /// <summary>Current lifecycle status.</summary>
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;

    /// <summary>Reason the patient is visiting (filled at booking).</summary>
    public string? ReasonForVisit { get; set; }

    /// <summary>Appointment type: First Visit or Follow-up.</summary>
    public AppointmentType AppointmentType { get; set; } = AppointmentType.FirstVisit;

    /// <summary>Symptoms described by the patient at booking time.</summary>
    public string? Symptoms { get; set; }

    /// <summary>Duration of symptoms as selected by the patient.</summary>
    public SymptomDuration? DurationOfSymptoms { get; set; }

    /// <summary>Whether the patient has visited the clinic before.</summary>
    public bool PreviousVisit { get; set; }

    /// <summary>Medical conditions noted at booking time (pre-filled from profile).</summary>
    public string? MedicalConditions { get; set; }

    /// <summary>Current medications noted at booking time (pre-filled from profile).</summary>
    public string? CurrentMedications { get; set; }

    /// <summary>Allergies noted at booking time (pre-filled from profile).</summary>
    public string? AllergyNotes { get; set; }

    /// <summary>Additional notes from the patient at booking time.</summary>
    public string? AdditionalNotes { get; set; }

    /// <summary>Notes added by the doctor after the visit.</summary>
    public string? DoctorNotes { get; set; }

    /// <summary>Notes added by the receptionist at check-in.</summary>
    public string? ReceptionistNotes { get; set; }

    /// <summary>When the patient physically arrived at the clinic.</summary>
    public DateTime? CheckedInAt { get; set; }

    /// <summary>Free text reason when an appointment is cancelled.</summary>
    public string? CancellationReason { get; set; }

    /// <summary>Reason recorded by receptionist when an appointment request is rejected.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Early slot-release requests raised by the doctor (see EarlyReleaseRequest).</summary>
    public ICollection<EarlyReleaseRequest> EarlyReleaseRequests { get; set; } = new List<EarlyReleaseRequest>();

    /// <summary>
    /// Payment method the patient selected at booking time (Cash or Online).
    /// Used to determine whether a cash deposit or online verification is required.
    /// </summary>
    public AppointmentPaymentMethod SelectedPaymentMethod { get; set; } = AppointmentPaymentMethod.Cash;

    /// <summary>
    /// Consultation fee snapshot: the fee in effect when the receptionist confirms the
    /// appointment. Preserved even if fees are later changed by admin. Null until confirmed.
    /// </summary>
    public decimal? ConsultationFee { get; set; }

    /// <summary>
    /// UserId of the receptionist who approved or rejected this appointment request.
    /// Null while the appointment is still Pending.
    /// </summary>
    public string? ReviewedByUserId { get; set; }

    /// <summary>When the receptionist approved or rejected the request.</summary>
    public DateTime? ReviewedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // ── Concurrency token ─────────────────────────────────────────────────────
    [System.ComponentModel.DataAnnotations.Timestamp]
    public byte[]? RowVersion { get; set; }

    // ── Foreign keys ──────────────────────────────────────────────────────────

    public int PatientProfileId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public int DoctorProfileId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;

    /// <summary>The schedule (availability window) this appointment belongs to.</summary>
    public int DoctorScheduleId { get; set; }
    public DoctorSchedule DoctorSchedule { get; set; } = null!;

    /// <summary>Appointment start time (within the schedule's window).</summary>
    public TimeOnly StartTime { get; set; }

    /// <summary>Appointment end time = StartTime + service duration (+ optional buffer).</summary>
    public TimeOnly EndTime { get; set; }

    public int MedicalServiceId { get; set; }
    public MedicalService MedicalService { get; set; } = null!;

    /// <summary>The user who originally created this appointment (Patient or Receptionist).</summary>
    public string CreatedByUserId { get; set; } = string.Empty;

    // ── Phase 3: ScheduleChanged flag ────────────────────────────────────────

    /// <summary>
    /// True when the doctor's schedule was changed AFTER this appointment was booked.
    /// Set by ScheduleChangedFlagHandler. Shown as a warning badge to staff.
    /// </summary>
    public bool NeedsAttention { get; set; } = false;

    /// <summary>
    /// Human-readable note explaining why NeedsAttention is true.
    /// e.g. "Doctor's schedule on 2026-11-05 was changed. Please confirm with patient."
    /// </summary>
    public string? ScheduleChangeNote { get; set; }

    // ── Phase 6: background service reminder flags ────────────────────────────

    /// <summary>
    /// Set to UTC timestamp by the background service after the 24-hour reminder
    /// notification is sent. Guards against duplicate sends — the query skips any
    /// appointment where this is already populated.
    /// </summary>
    public DateTime? Reminder24hSentAt { get; set; }

    /// <summary>
    /// Set to UTC timestamp by the background service after the 1-hour reminder
    /// notification is sent.
    /// </summary>
    public DateTime? Reminder1hSentAt { get; set; }
}

/// <summary>
/// Lifecycle states for an appointment.
/// Added CheckedIn (patient arrived at desk) between Confirmed and Completed.
/// Added Rejected for receptionist-declined appointments.
/// </summary>
public enum AppointmentStatus
{
    Pending   = 0,
    Confirmed = 1,
    CheckedIn = 2,   // receptionist marked patient as arrived
    Completed = 3,
    Cancelled = 4,
    NoShow    = 5,
    Rejected  = 6    // receptionist declined the appointment request
}

/// <summary>
/// Whether this is the patient's first visit or a follow-up.
/// </summary>
public enum AppointmentType
{
    FirstVisit = 0,
    FollowUp   = 1
}

/// <summary>
/// Duration of symptoms as reported by the patient at booking time.
/// </summary>
public enum SymptomDuration
{
    Today          = 0,
    TwoToThreeDays = 1,
    OneWeek        = 2,
    MoreThanOneWeek = 3
}

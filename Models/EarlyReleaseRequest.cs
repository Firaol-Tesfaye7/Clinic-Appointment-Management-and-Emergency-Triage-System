namespace ClinicAppointmentSystem.Models;

public enum EarlyReleaseStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

/// <summary>
/// Early appointment slot-release request.
///
/// WORKFLOW
///   1. When a DOCTOR marks an appointment Checked In or Completed before its
///      scheduled end time, the doctor's action alone NEVER frees the time.
///      Instead a Pending request is created here (who/when/what was asked).
///   2. The request appears in the receptionist's "Early Releases" screen with
///      the patient, doctor, appointment, service, original time, status and
///      remaining minutes.
///   3. Only when the RECEPTIONIST approves:
///        - the appointment's EndTime is truncated to RequestedReleaseFrom,
///        - the unused portion [RequestedReleaseFrom, OriginalEnd) becomes
///          bookable for other eligible bookings (slots + overlap checks read
///          the appointment's effective EndTime, so no other code changes).
///   4. If the receptionist rejects, the appointment's original interval stays
///      fully reserved.
///
/// ACCOUNTABILITY
///   RequestedByUserId/RequestedByName/RequestedAt  — the doctor's action.
///   ReviewedByUserId/ReviewedByName/ReviewedAt     — the receptionist's decision.
///   OriginalStart/OriginalEnd                      — what was booked.
///   RequestedReleaseFrom/RemainingMinutes          — what is being freed.
///
/// Only ONE Pending request may exist per appointment at a time (filtered
/// unique index). A later qualifying doctor action updates the Pending row
/// (e.g. check-in early, then complete even earlier). After a rejection a new
/// qualifying action may create a new request.
/// </summary>
public class EarlyReleaseRequest
{
    public int Id { get; set; }

    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;

    // ── Denormalised keys for the receptionist list query ─────────────────────
    public int DoctorProfileId { get; set; }
    public int PatientProfileId { get; set; }
    public int MedicalServiceId { get; set; }
    public int DoctorScheduleId { get; set; }

    // ── Snapshot of the original booking ───────────────────────────────────────
    public DateOnly ScheduleDate { get; set; }
    public TimeOnly OriginalStart { get; set; }
    public TimeOnly OriginalEnd { get; set; }

    /// <summary>The time from which the unused portion would be freed
    /// (the doctor's action time, clamped into the appointment's window).</summary>
    public TimeOnly RequestedReleaseFrom { get; set; }

    /// <summary>OriginalEnd − RequestedReleaseFrom at request time (minutes).</summary>
    public int RemainingMinutes { get; set; }

    /// <summary>The appointment status that triggered the request
    /// (CheckedIn or Completed) — recorded for accountability.</summary>
    public AppointmentStatus TriggeringStatus { get; set; }

    // ── Lifecycle ──────────────────────────────────────────────────────────────
    public EarlyReleaseStatus Status { get; set; } = EarlyReleaseStatus.Pending;

    public string RequestedByUserId { get; set; } = string.Empty;
    public string RequestedByName { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;

    public string? ReviewedByUserId { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? RejectionReason { get; set; }
}

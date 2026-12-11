using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.ViewModels.Appointments;

/// <summary>
/// Full detail view of one appointment.
/// Also doubles as the form model for the doctor's "Add Notes / Update Status" action.
/// </summary>
public class AppointmentDetailsViewModel
{
    public int Id { get; set; }
    public string AppointmentNumber { get; set; } = string.Empty;
    public AppointmentStatus Status { get; set; }

    public string PatientName       { get; set; } = string.Empty;
    public string PatientEmail      { get; set; } = string.Empty;
    public string PatientUserId     { get; set; } = string.Empty;
    public string DoctorName        { get; set; } = string.Empty;
    public string ServiceName       { get; set; } = string.Empty;
    public DateOnly Date            { get; set; }
    public TimeOnly StartTime       { get; set; }
    public TimeOnly EndTime         { get; set; }
    public string ReasonForVisit    { get; set; } = string.Empty;
    public AppointmentType AppointmentType { get; set; }
    public string? Symptoms         { get; set; }
    public SymptomDuration? DurationOfSymptoms { get; set; }
    public bool PreviousVisit       { get; set; }
    public string? MedicalConditions { get; set; }
    public string? CurrentMedications { get; set; }
    public string? AllergyNotes     { get; set; }
    public string? AdditionalNotes  { get; set; }
    public string? DoctorNotes      { get; set; }
    public string? ReceptionistNotes { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime? CheckedInAt    { get; set; }
    public DateTime CreatedAt       { get; set; }

    // ── Editable fields (doctor update form) ──────────────────────────────────

    [Display(Name = "Visit Notes")]
    [StringLength(2000)]
    public string? NewDoctorNotes { get; set; }

    [Display(Name = "Update Status")]
    public AppointmentStatus? NewStatus { get; set; }

    // ── Editable fields (cancel form) ────────────────────────────────────────

    [Display(Name = "Cancellation Reason")]
    [StringLength(500)]
    public string? NewCancellationReason { get; set; }

    // ── Receptionist check-in note ────────────────────────────────────────────

    [Display(Name = "Receptionist Notes")]
    [StringLength(500)]
    public string? NewReceptionistNotes { get; set; }

    // ── Phase 3: schedule change flag ──────────────────────────────────────────

    public bool NeedsAttention { get; set; }
    public string? ScheduleChangeNote { get; set; }

    /// <summary>
    /// True when 3 hours or less remain before the start time (exactly 3 hours
    /// counts). Patient-facing views use this to hide Reschedule/Cancel and
    /// show an explanatory message instead. Viewing details is always allowed.
    /// </summary>
    public bool WithinChangeCutoff { get; set; }

    // ── Consultation fee & payment ────────────────────────────────────────────

    /// <summary>Fee locked in when the receptionist approved the appointment.</summary>
    public decimal? ConsultationFee { get; set; }

    /// <summary>Receptionist who approved or rejected this request.</summary>
    public string? ReviewedByUserId { get; set; }

    public DateTime? ReviewedAt { get; set; }

    /// <summary>Reason the receptionist rejected the request (if applicable).</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Payment record, if one has been recorded.</summary>
    public AppointmentPayment? Payment { get; set; }

    /// <summary>Patient-selected payment method (Cash or Online).</summary>
    public AppointmentPaymentMethod SelectedPaymentMethod { get; set; }

    // ── Rejection (receptionist form) ─────────────────────────────────────────

    [Display(Name = "Rejection Reason")]
    [StringLength(500)]
    public string? NewRejectionReason { get; set; }

}
using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.ViewModels.Appointments;

/// <summary>
/// Single row in any appointment list (My Appointments, Daily Schedule, etc.).
/// Pre-computed strings avoid repeating LINQ joins in every view.
/// </summary>
public class AppointmentListItemViewModel
{
    public int Id { get; set; }
    public string AppointmentNumber { get; set; } = string.Empty;
    public AppointmentStatus Status { get; set; }
    public string StatusBadgeClass => Status switch
    {
        AppointmentStatus.Pending   => "bg-warning text-dark",
        AppointmentStatus.Confirmed => "bg-primary",
        AppointmentStatus.CheckedIn => "bg-info text-dark",
        AppointmentStatus.Completed => "bg-success",
        AppointmentStatus.Cancelled => "bg-secondary",
        AppointmentStatus.NoShow    => "bg-danger",
        AppointmentStatus.Rejected  => "bg-danger",
        _                           => "bg-light text-dark"
    };

    public string PatientName   { get; set; } = string.Empty;
    public string DoctorName    { get; set; } = string.Empty;
    public string ServiceName   { get; set; } = string.Empty;
    public DateOnly Date        { get; set; }
    public TimeOnly StartTime   { get; set; }
    public TimeOnly EndTime     { get; set; }
    public string ReasonForVisit { get; set; } = string.Empty;
    public DateTime CreatedAt   { get; set; }

    // Phase 3: schedule change flag
    public bool NeedsAttention { get; set; }

    /// <summary>
    /// True when 3 hours or less remain before the start time (exactly 3 hours
    /// counts as within). Patients cannot reschedule/cancel such appointments;
    /// the flag is time-based only — the view also checks the status.
    /// </summary>
    public bool WithinChangeCutoff { get; set; }

    // Consultation fee (locked in at approval)
    public decimal? ConsultationFee { get; set; }

    // Payment status (for receptionist unified queue)
    public AppointmentPaymentStatus? PaymentStatus { get; set; }
    public AppointmentPaymentMethod? PaymentMethod { get; set; }
    public string? TransactionReference { get; set; }

    // Friendly formatted values
    public string DateFormatted  => Date.ToString("ddd, dd MMM yyyy");
    public string TimeFormatted  => $"{StartTime:HH:mm} – {EndTime:HH:mm}";
}

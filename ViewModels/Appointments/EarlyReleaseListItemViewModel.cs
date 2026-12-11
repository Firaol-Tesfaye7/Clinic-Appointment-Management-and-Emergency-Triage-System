using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.ViewModels.Appointments;

/// <summary>
/// One row in the receptionist's "Early Releases" review list.
/// Shows the patient, doctor, appointment, service, original time,
/// status and remaining time, plus who requested/reviewed and when.
/// </summary>
public class EarlyReleaseListItemViewModel
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public string AppointmentNumber { get; set; } = string.Empty;

    public string PatientName { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;

    /// <summary>Current status of the underlying appointment.</summary>
    public AppointmentStatus AppointmentStatus { get; set; }

    /// <summary>CheckedIn or Completed — what the doctor action was.</summary>
    public AppointmentStatus TriggeringStatus { get; set; }

    public DateOnly ScheduleDate { get; set; }
    public TimeOnly OriginalStart { get; set; }
    public TimeOnly OriginalEnd { get; set; }

    /// <summary>From this time onwards the unused portion would be freed.</summary>
    public TimeOnly RequestedReleaseFrom { get; set; }

    public int RemainingMinutes { get; set; }

    public EarlyReleaseStatus Status { get; set; }

    public string RequestedByName { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? RejectionReason { get; set; }

    public string OriginalTimeFormatted =>
        $"{OriginalStart:HH:mm} – {OriginalEnd:HH:mm}";
    public string ReleaseWindowFormatted =>
        $"{RequestedReleaseFrom:HH:mm} – {OriginalEnd:HH:mm} ({RemainingMinutes} min)";
    public string StatusBadgeClass => Status switch
    {
        EarlyReleaseStatus.Pending   => "bg-warning text-dark",
        EarlyReleaseStatus.Approved  => "bg-success",
        EarlyReleaseStatus.Rejected  => "bg-secondary",
        _                             => "bg-light text-dark"
    };
}

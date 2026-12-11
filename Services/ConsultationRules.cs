using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Services;

/// <summary>Pure business rules for clinical consultation records (unit-testable, no database).</summary>
public static class ConsultationRules
{
    public const int NotesMax = 4000, DiagnosisMax = 1000, PlanMax = 2000, PrescriptionMax = 2000, FollowUpMax = 1000, AddendumMax = 2000;

    /// <summary>A record can be written while the patient is in the clinic (checked in).</summary>
    public static bool CanWrite(AppointmentStatus status) => status == AppointmentStatus.CheckedIn;

    /// <summary>A finalized record is locked; content may only be extended by addenda.</summary>
    public static bool CanEditContent(bool isFinalized) => !isFinalized;
    public static bool CanAddAddendum(bool isFinalized) => isFinalized;

    /// <summary>Returns an error message when the record is not complete enough to finalize.</summary>
    public static string? ValidateForFinalize(string? clinicalNotes, string? diagnosis)
    {
        if (string.IsNullOrWhiteSpace(clinicalNotes)) return "Clinical notes are required to finalize the consultation.";
        if (string.IsNullOrWhiteSpace(diagnosis)) return "A diagnosis (or working assessment) is required to finalize the consultation.";
        return null;
    }

    public static string? ValidateLengths(string? notes, string? diagnosis, string? plan, string? rx, string? followUp)
    {
        if ((notes?.Length ?? 0) > NotesMax) return $"Clinical notes may not exceed {NotesMax} characters.";
        if ((diagnosis?.Length ?? 0) > DiagnosisMax) return $"Diagnosis may not exceed {DiagnosisMax} characters.";
        if ((plan?.Length ?? 0) > PlanMax) return $"Treatment plan may not exceed {PlanMax} characters.";
        if ((rx?.Length ?? 0) > PrescriptionMax) return $"Prescriptions may not exceed {PrescriptionMax} characters.";
        if ((followUp?.Length ?? 0) > FollowUpMax) return $"Follow-up instructions may not exceed {FollowUpMax} characters.";
        return null;
    }

    public static string? ValidateFollowUpDate(DateOnly? followUp, DateOnly todayInClinic)
        => followUp.HasValue && followUp.Value < todayInClinic ? "The follow-up date cannot be in the past." : null;

    /// <summary>An appointment may only be marked Completed once its clinical record is finalized.</summary>
    public static bool MayCompleteAppointment(bool hasFinalizedConsultation) => hasFinalizedConsultation;

    public static string? Norm(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

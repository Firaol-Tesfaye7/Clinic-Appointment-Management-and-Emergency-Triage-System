using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Appointments;

namespace ClinicAppointmentSystem.ViewModels.Doctor;

/// <summary>
/// Shown to a doctor when they view a patient's summary.
/// Contains only the patient's own data plus appointments with THIS doctor.
/// The doctor can only access this page for patients they have (or had) an appointment with.
/// </summary>
public class PatientSummaryViewModel
{
    // Patient identity (safe to show — same data visible in appointment details)
    public string PatientName   { get; set; } = string.Empty;
    public string Email         { get; set; } = string.Empty;
    public string? Gender       { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public string? PhoneNumber  { get; set; }

    // Medical info
    public string? BloodType           { get; set; }
    public string? Allergies           { get; set; }
    public string? ChronicConditions   { get; set; }
    public string? EmergencyContactName  { get; set; }
    public string? EmergencyContactPhone { get; set; }

    /// <summary>Appointments this patient has with THIS doctor (all statuses).</summary>
    public IList<AppointmentListItemViewModel> Appointments { get; set; } = [];

    /// <summary>Consultation records THIS doctor wrote for the patient.</summary>
    public IList<ConsultationHistoryItem> Consultations { get; set; } = [];
}

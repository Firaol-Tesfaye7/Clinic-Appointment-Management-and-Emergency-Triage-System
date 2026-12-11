using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;

namespace ClinicAppointmentSystem.ViewModels.Doctor;

/// <summary>Read model of a consultation record (shown to the owning doctor, and - once finalized - to the patient).</summary>
public class ConsultationViewModel
{
    public int AppointmentId { get; set; }
    public string AppointmentNumber { get; set; } = "";
    public AppointmentStatus AppointmentStatus { get; set; }
    public string PatientName { get; set; } = "";
    public string DoctorName { get; set; } = "";
    public DateOnly AppointmentDate { get; set; }
    public bool Exists { get; set; }
    public bool IsFinalized { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public bool CanWrite { get; set; }
    public string? ClinicalNotes { get; set; }
    public string? Diagnosis { get; set; }
    public string? TreatmentPlan { get; set; }
    public string? Prescriptions { get; set; }
    public string? FollowUpInstructions { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public IList<AddendumItem> Addenda { get; set; } = [];
}

public record AddendumItem(string Text, string AuthorName, DateTime CreatedAt);

/// <summary>Form posted by the doctor.</summary>
public class ConsultationInput
{
    public int AppointmentId { get; set; }
    [StringLength(ConsultationRules.NotesMax)] public string? ClinicalNotes { get; set; }
    [StringLength(ConsultationRules.DiagnosisMax)] public string? Diagnosis { get; set; }
    [StringLength(ConsultationRules.PlanMax)] public string? TreatmentPlan { get; set; }
    [StringLength(ConsultationRules.PrescriptionMax)] public string? Prescriptions { get; set; }
    [StringLength(ConsultationRules.FollowUpMax)] public string? FollowUpInstructions { get; set; }
    public DateOnly? FollowUpDate { get; set; }
}

/// <summary>One row of a patient's consultation history (shown to a doctor for patients they treat).</summary>
public record ConsultationHistoryItem(int AppointmentId, string AppointmentNumber, DateOnly Date, string? Diagnosis, bool IsFinalized);

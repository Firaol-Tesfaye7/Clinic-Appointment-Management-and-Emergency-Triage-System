using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.Models;

/// <summary>
/// The clinical record of one appointment (one consultation per appointment). Written by the assigned doctor only.
/// Lifecycle: draft (editable) -> finalized (locked). A finalized record is never edited or deleted;
/// later corrections are added as dated <see cref="ConsultationAddendum"/> entries so the original stays intact.
/// </summary>
public class Consultation
{
    public int Id { get; set; }

    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;

    public int PatientProfileId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public int DoctorProfileId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;

    /// <summary>Examination findings and clinical observations.</summary>
    public string? ClinicalNotes { get; set; }
    public string? Diagnosis { get; set; }
    public string? TreatmentPlan { get; set; }

    /// <summary>Prescribed medication as free text. No e-prescribing / pharmacy integration exists.</summary>
    public string? Prescriptions { get; set; }
    public string? FollowUpInstructions { get; set; }
    public DateOnly? FollowUpDate { get; set; }

    public bool IsFinalized { get; set; }
    public DateTime? FinalizedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    [Timestamp] public byte[]? RowVersion { get; set; }

    public ICollection<ConsultationAddendum> Addenda { get; set; } = new List<ConsultationAddendum>();
}

/// <summary>Append-only correction / follow-up note attached to a finalized consultation.</summary>
public class ConsultationAddendum
{
    public int Id { get; set; }
    public int ConsultationId { get; set; }
    public Consultation Consultation { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    public string AuthorUserId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

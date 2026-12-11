namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Records one set of vital-sign measurements taken during a triage case.
/// Multiple readings can be taken over time — every reading is preserved and
/// never overwritten. The first reading is created at submission time; later
/// readings are added by authorized clinical staff (Doctor or Receptionist)
/// during reassessment.
///
/// CLINICAL SAFETY NOTE:
///   This table stores raw measurements for reference by clinical staff.
///   No automated escalation or clinical decision is made from these readings.
///   All clinical judgements remain the responsibility of qualified healthcare staff.
/// </summary>
public class TriageVitalReading
{
    public int Id { get; set; }

    /// <summary>The triage case this reading belongs to.</summary>
    public int TriageCaseId { get; set; }
    public TriageCase TriageCase { get; set; } = null!;

    // ── Vital signs (all nullable — not all may be recorded at each reading) ──

    public decimal? TemperatureCelsius    { get; set; }
    public int?     PulseRate             { get; set; }
    public int?     BloodPressureSystolic  { get; set; }
    public int?     BloodPressureDiastolic { get; set; }
    public int?     RespiratoryRate        { get; set; }
    public int?     OxygenSaturation       { get; set; }

    /// <summary>Free-text observations recorded alongside the vitals.</summary>
    public string? ObservationNotes { get; set; }

    /// <summary>When this reading was recorded (UTC).</summary>
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    /// <summary>UserId of the staff member who recorded this reading.</summary>
    public string RecordedByUserId { get; set; } = string.Empty;

    /// <summary>Display name of the recording staff member (denormalized for history display).</summary>
    public string RecordedByName { get; set; } = string.Empty;
}

using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Triage;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Triage case lifecycle: submit, queue, take case, change priority, change status.
/// Controllers stay thin — they validate input and call this service.
/// </summary>
public interface ITriageService
{
    /// <summary>
    /// Registers a new triage case. Server recomputes suggested priority.
    /// When <paramref name="submittedByClinician"/> is false (front desk) any vital signs and priority in the model are
    /// discarded: the case gets a provisional priority (Critical only if a red flag is raised) for a nurse/doctor to confirm.
    /// </summary>
    Task<(bool Success, string? Error, int CaseId)>
        SubmitAsync(TriageSubmitViewModel vm, string submittedByUserId, string submittedByName, bool submittedByClinician);

    /// <summary>Returns the live queue ordered by priority then arrival time.</summary>
    Task<IList<TriageQueueItemViewModel>> GetQueueAsync();

    /// <summary>Returns full details of one triage case.</summary>
    Task<TriageCaseDetailsViewModel?> GetDetailsAsync(int caseId);

    /// <summary>Doctor takes a case: assigns self, sets InTreatment. RowVersion protected.</summary>
    Task<(bool Success, string? Error)>
        TakeCaseAsync(int caseId, string doctorUserId, string doctorName);

    /// <summary>Changes the assigned priority. Requires a reason if overriding suggestion.</summary>
    Task<(bool Success, string? Error)>
        ChangePriorityAsync(int caseId, TriagePriority newPriority, string reason,
                            string changedByUserId, string changedByName);

    /// <summary>Changes case status. Enforces valid transitions.</summary>
    Task<(bool Success, string? Error)>
        ChangeStatusAsync(int caseId, TriageCaseStatus newStatus,
                          string changedByUserId, string changedByName);

    /// <summary>
    /// Receptionist (pre-treatment stages) or assigned doctor (InTreatment) marks
    /// the patient as having left without being seen. Releases any open nurse
    /// assignment atomically and dispatches the audited status-changed event.
    /// </summary>
    Task<(bool Success, string? Error)>
        MarkLeftWithoutSeenAsync(int caseId, string changedByUserId, string changedByName, bool actorIsClinician);

    // ── Option A additions ────────────────────────────────────────────────────

    /// <summary>
    /// Saves a new vital-sign reading for a case. Does NOT overwrite existing readings.
    /// Multiple readings can be added per case (reassessment history).
    /// </summary>
    Task<(bool Success, string? Error)> AddVitalReadingAsync(
        int caseId,
        decimal? temp, int? pulse, int? systolic, int? diastolic,
        int? respRate, int? spo2, string? observationNotes,
        string recordedByUserId, string recordedByName);

    /// <summary>Returns all vital-sign readings for a case, ordered by RecordedAt ascending.</summary>
    Task<IList<TriageVitalReading>> GetVitalHistoryAsync(int caseId);

    /// <summary>
    /// Saves treatment observations. Only the assigned doctor may do this while InTreatment.
    /// </summary>
    Task<(bool Success, string? Error)> SaveTreatmentNotesAsync(
        int caseId, string notes, string doctorUserId);

    /// <summary>
    /// Reassigns a triage case to a different doctor.
    /// Authorized: the currently assigned doctor only (clinical hand-over).
    /// Requires a mandatory reason. Raises TriageCaseReassignedEvent after save.
    /// </summary>
    Task<(bool Success, string? Error)> ReassignCaseAsync(
        int caseId, int newDoctorProfileId,
        string reason, string reassignedByUserId, string reassignedByName);

    /// <summary>
    /// Searches for existing patients by name fragment or email prefix.
    /// Used in the Submit form AJAX search to avoid duplicates and find existing patients.
    /// Returns at most 10 results.
    /// </summary>
    Task<IList<PatientSearchResult>> SearchPatientsAsync(string query);
}

/// <summary>Lightweight patient search result for the AJAX endpoint.</summary>
public record PatientSearchResult(
    int ProfileId,
    string FullName,
    string Email,
    string? BloodType,
    DateTime? DateOfBirth,
    string? Allergies,
    string? ChronicConditions,
    string? PhoneNumber
);

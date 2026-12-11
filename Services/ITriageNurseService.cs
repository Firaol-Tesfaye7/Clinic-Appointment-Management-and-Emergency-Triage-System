using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.TriageNurse;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Triage Nurse workflow: nurse dashboard, availability, accept assignment,
/// assessment submission, and receptionist-side nurse assignment operations.
/// Keeps nurse assignment and doctor assignment as separate responsibilities.
/// </summary>
public interface ITriageNurseService
{
    // ── Receptionist side ──────────────────────────────────────────────────────

    /// <summary>Returns all patients awaiting nurse assignment (status AwaitingNurse).</summary>
    Task<IList<AwaitingNurseQueueItem>> GetAwaitingNurseAsync();

    /// <summary>Returns all active Triage Nurses with availability and workload.</summary>
    Task<IList<NurseAssignmentPanelItem>> GetAssignableNursesAsync();

    /// <summary>Assigns a patient/case to a nurse. Validates availability and workload.</summary>
    Task<(bool Success, string? Error)> AssignNurseAsync(
        int caseId, int nurseProfileId, string assignedByUserId, string assignedByName);

    /// <summary>Reassigns a case from its current nurse to a different nurse.</summary>
    Task<(bool Success, string? Error)> ReassignNurseAsync(
        int caseId, int newNurseProfileId, string reason,
        string reassignedByUserId, string reassignedByName);

    /// <summary>Releases a case back to the unassigned pool (removes nurse assignment).</summary>
    Task<(bool Success, string? Error)> ReleaseNurseAsync(
        int caseId, string reason, string releasedByUserId, string releasedByName);

    // ── Nurse side ─────────────────────────────────────────────────────────────

    /// <summary>Returns the nurse's dashboard: assigned patients and permitted unassigned cases.</summary>
    Task<NurseDashboardViewModel> GetNurseDashboardAsync(string nurseUserId);

    /// <summary>Nurse accepts an assigned case. Atomic, RowVersion protected.</summary>
    Task<(bool Success, string? Error)> AcceptAssignmentAsync(
        int caseId, string nurseUserId, string nurseName);

    /// <summary>Nurse submits the triage assessment. Moves the case to AwaitingDoctor.</summary>
    Task<(bool Success, string? Error)> SubmitAssessmentAsync(
        TriageAssessmentViewModel vm, string nurseUserId, string nurseName);

    /// <summary>Nurse records a reassessment (new vital reading) on a case.</summary>
    Task<(bool Success, string? Error)> AddReassessmentAsync(
        int caseId, TriageReassessmentViewModel vm, string nurseUserId, string nurseName);

    /// <summary>Updates the nurse's own availability status.</summary>
    Task<(bool Success, string? Error)> UpdateAvailabilityAsync(
        string nurseUserId, NurseAvailabilityStatus newStatus, string changedByUserId, string changedByName);

    /// <summary>Returns assessment history (vital readings) for a case.</summary>
    Task<IList<TriageVitalReading>> GetAssessmentHistoryAsync(int caseId);

    // ── Shift management ──────────────────────────────────────────────────────

    /// <summary>Starts/confirms a nurse's shift. Sets availability to Available.</summary>
    Task<(bool Success, string? Error)> StartShiftAsync(
        string nurseUserId, DateTime expectedEndTime, string startedByUserId, string startedByName);

    /// <summary>Ends the nurse's active shift. Requires handover notes if unfinished assignments exist.</summary>
    Task<(bool Success, string? Error, int UnfinishedCount)> EndShiftAsync(
        string nurseUserId, string? handoverNotes, int? handoverToNurseProfileId,
        string endedByUserId, string endedByName);

    /// <summary>Returns the active shift for a nurse, or null if none.</summary>
    Task<NurseShift?> GetActiveShiftAsync(string nurseUserId);

    /// <summary>Returns a view model for the end-shift form, including handover options.</summary>
    Task<EndShiftViewModel> GetEndShiftViewModelAsync(string nurseUserId);
}

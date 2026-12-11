using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Patient-safety rules that stop an emergency patient from being held up by the nurse-assignment step.
///
/// The normal route is Receptionist registers -> nurse assesses -> doctor queue. That route depends on a nurse being
/// on shift and a receptionist assigning one. A Critical patient must never wait for that, and a non-critical patient
/// must not be forgotten if nobody picks the case up. These rules make such cases visible to doctors and takeable by them.
/// Pure functions so they can be unit-tested without a database.
/// </summary>
public static class TriageEscalationRules
{
    /// <summary>A case nobody has started assessing for this long becomes takeable by a doctor.</summary>
    public const int NurseWaitEscalationMinutes = 10;

    /// <summary>
    /// A non-critical case may stay WithNurse for at most this long. After that the
    /// assessment-timeout background service releases the assignment, returns the
    /// case to AwaitingNurse and notifies the receptionist to reassign. Critical
    /// cases are exempt (doctors can always take them over at any nurse stage).
    /// </summary>
    public const int NurseAssessmentTimeoutMinutes = 15;

    /// <summary>True when the case belongs in the doctor-facing queue and a doctor may take it now.</summary>
    public static bool DoctorMayTake(TriageCaseStatus status, TriagePriority priority, DateTime arrivedAtUtc, DateTime nowUtc)
    {
        switch (status)
        {
            case TriageCaseStatus.AwaitingDoctor:
            case TriageCaseStatus.Waiting:
                return true;
            case TriageCaseStatus.AwaitingNurse:
                return priority == TriagePriority.Critical
                    || (nowUtc - arrivedAtUtc).TotalMinutes >= NurseWaitEscalationMinutes;
            case TriageCaseStatus.WithNurse:
                // A nurse is actively assessing: only a Critical patient may be taken over.
                return priority == TriagePriority.Critical;
            default:
                return false;
        }
    }

    /// <summary>True when the doctor is taking the case before the nurse stage finished (needs hand-over bookkeeping).</summary>
    public static bool BypassesNurseStage(TriageCaseStatus status)
        => status is TriageCaseStatus.AwaitingNurse or TriageCaseStatus.WithNurse;

    /// <summary>
    /// What the front desk (non-clinical staff) may record. Vital signs are discarded and the priority is only
    /// provisional: Critical when a red flag is raised (escalate-only), otherwise Normal until a nurse/doctor assesses.
    /// </summary>
    public static TriagePriority ProvisionalPriorityForFrontDesk(bool redFlag)
        => redFlag ? TriagePriority.Critical : TriagePriority.Normal;
}

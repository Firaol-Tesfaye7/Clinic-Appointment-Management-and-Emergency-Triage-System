using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Pure nurse-availability rules (unit-tested). A nurse may be given a new triage case when
/// Available, on an unexpired active shift, and below their configured MaxConcurrentCases.
/// (Previously this enforced a hard one-case limit, which made MaxConcurrentCases
/// unreachable — the rule now respects the configured maximum.)
/// </summary>
public static class NurseAssignmentRules
{
    public static readonly NurseAssignmentStatus[] ActiveStatuses =
        { NurseAssignmentStatus.Assigned, NurseAssignmentStatus.Accepted, NurseAssignmentStatus.AssessmentInProgress };

    public static bool IsActive(NurseAssignmentStatus s) => Array.IndexOf(ActiveStatuses, s) >= 0;

    public static bool IsShiftCurrent(DateTime? activeShiftExpectedEndUtc, DateTime nowUtc) =>
        activeShiftExpectedEndUtc.HasValue && activeShiftExpectedEndUtc.Value > nowUtc;

    public static string? CanReceiveAssignment(string nurseName, bool profileActive, bool userActive,
        NurseAvailabilityStatus availability, DateTime? activeShiftExpectedEndUtc, DateTime nowUtc,
        int activeAssignmentCount, int maxConcurrentCases)
    {
        if (!profileActive) return "The selected nurse was not found or is inactive.";
        if (!userActive) return "The selected nurse's account is deactivated.";
        if (!IsShiftCurrent(activeShiftExpectedEndUtc, nowUtc))
            return $"{nurseName} does not have a current active shift and cannot accept assignments.";
        if (availability == NurseAvailabilityStatus.Unavailable)
            return $"{nurseName} is currently unavailable and cannot accept new assignments.";
        if (availability != NurseAvailabilityStatus.Available)
            return $"{nurseName} is not available for a new assignment right now. Choose an available nurse.";
        if (maxConcurrentCases < 1) maxConcurrentCases = 1;
        if (activeAssignmentCount >= maxConcurrentCases)
            return $"{nurseName} has reached the maximum of {maxConcurrentCases} concurrent case(s). Choose an available nurse.";
        return null;
    }

    /// <summary>Availability a nurse returns to when their last unfinished assignment ends.</summary>
    public static NurseAvailabilityStatus AfterLastAssignmentEnds(NurseAvailabilityStatus current, bool shiftCurrent) =>
        current == NurseAvailabilityStatus.Unavailable ? current
        : shiftCurrent ? NurseAvailabilityStatus.Available : NurseAvailabilityStatus.Unavailable;

    /// <summary>Self-service availability changes allowed to a nurse.</summary>
    public static string? ValidateSelfChange(NurseAvailabilityStatus requested, int activeAssignmentCount,
        bool onShift, int maxConcurrentCases = 1)
    {
        if (requested == NurseAvailabilityStatus.Assigned)
            return "Invalid availability. Choose Available, Busy or Unavailable.";
        if (maxConcurrentCases < 1) maxConcurrentCases = 1;
        // A nurse still holding unfinished assignments cannot go Unavailable — they
        // must hand over first. They MAY return to Available while they still have
        // capacity for another case (MaxConcurrentCases), or take a break (Busy).
        if (activeAssignmentCount > 0 && requested == NurseAvailabilityStatus.Unavailable)
            return "You have unfinished assignments; hand them over before going unavailable.";
        if (requested == NurseAvailabilityStatus.Available && !onShift)
            return "Start your shift before becoming available.";
        if (requested == NurseAvailabilityStatus.Available && activeAssignmentCount >= maxConcurrentCases)
            return $"You already hold the maximum of {maxConcurrentCases} case(s); finish one first.";
        return null;
    }
}

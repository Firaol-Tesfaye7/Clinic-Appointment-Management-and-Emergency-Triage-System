using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.TriageNurse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Implements the Triage Nurse workflow: receptionist assignment, nurse acceptance,
/// assessment submission, reassessment, and availability management.
/// Nurse assignment and doctor assignment are kept as separate operations.
/// </summary>
public class TriageNurseService : ITriageNurseService
{
    private readonly ApplicationDbContext _db;
    private readonly IEventDispatcher _dispatcher;
    private readonly ILogger<TriageNurseService> _logger;

    public TriageNurseService(
        ApplicationDbContext db,
        IEventDispatcher dispatcher,
        ILogger<TriageNurseService> logger)
    {
        _db         = db;
        _dispatcher = dispatcher;
        _logger     = logger;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // RECEPTIONIST SIDE: awaiting queue, assignable nurses, assignment
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<IList<AwaitingNurseQueueItem>> GetAwaitingNurseAsync()
    {
        // Cases awaiting nurse assignment: AwaitingNurse status (registered patients
        // who entered the nurse queue) and Waiting cases that don't have a nurse
        // assigned yet (legacy/direct submissions that can also be assigned to a nurse).
        var cases = await _db.TriageCases
            .Include(t => t.Patient).ThenInclude(p => p.User)
            .Include(t => t.AssignedNurse).ThenInclude(n => n.User)
            .Where(t => t.Status == TriageCaseStatus.AwaitingNurse
                     || (t.Status == TriageCaseStatus.Waiting && t.AssignedNurseProfileId == null))
            .OrderBy(t => t.ArrivedAt)
            .ToListAsync();

        return cases.Select(t => new AwaitingNurseQueueItem
        {
            CaseId               = t.Id,
            CaseNumber           = t.CaseNumber,
            PatientName          = t.DisplayName,
            ChiefComplaint       = t.ChiefComplaint,
            ArrivedAt            = t.ArrivedAt,
            Status               = t.Status,
            AssignedNurseName    = t.AssignedNurse?.User != null
                                   ? t.AssignedNurse.User.FullName
                                   : null,
            AssignedNurseProfileId = t.AssignedNurseProfileId
        }).ToList();
    }

    public async Task<IList<NurseAssignmentPanelItem>> GetAssignableNursesAsync()
    {
        // All active Triage Nurses with their current workload and shift info.
        var nurses = await _db.NurseProfiles
            .Include(n => n.User)
            .Include(n => n.Department)
            .Include(n => n.Assignments)
            .Include(n => n.Shifts)
            .Where(n => n.IsActive && n.User.IsActive)
            .OrderBy(n => n.User.LastName).ThenBy(n => n.User.FirstName)
            .ToListAsync();

        var now = DateTime.UtcNow;

        return nurses.Select(n => new NurseAssignmentPanelItem
        {
            NurseProfileId     = n.Id,
            FullName           = n.User.FullName,
            Email              = n.User.Email,
            Specialization     = n.Department?.Name,
            Availability       = n.Availability,
            ActiveCaseCount    = n.Assignments.Count(a =>
                a.Status == NurseAssignmentStatus.Assigned
             || a.Status == NurseAssignmentStatus.Accepted
             || a.Status == NurseAssignmentStatus.AssessmentInProgress),
            MaxConcurrentCases = n.MaxConcurrentCases,
            // A nurse is "on shift" if they have an Active shift that hasn't been ended
            IsOnShift          = n.Shifts.Any(s => s.Status == NurseShiftStatus.Active
                                               && s.ActualEndTime == null && s.ExpectedEndTime > now),
            ShiftStartTime     = n.Shifts
                .Where(s => s.Status == NurseShiftStatus.Active && s.ActualEndTime == null)
                .Select(s => (DateTime?)s.ActualStartTime ?? s.ExpectedStartTime)
                .FirstOrDefault(),
            ShiftEndTime       = n.Shifts
                .Where(s => s.Status == NurseShiftStatus.Active && s.ActualEndTime == null)
                .Select(s => (DateTime?)s.ExpectedEndTime)
                .FirstOrDefault()
        }).ToList();
    }

    /// <summary>
    /// After an assignment is released/reassigned, the nurse returns to Available (or Unavailable if the shift
    /// is over) unless they still hold another unfinished assignment. Without this the previous nurse stayed stuck.
    /// </summary>
    private async Task RestoreAvailabilityAfterReleaseAsync(NurseProfile nurse, int? endedAssignmentId)
    {
        var others = await _db.NurseAssignments.CountAsync(a => a.NurseProfileId == nurse.Id
            && (endedAssignmentId == null || a.Id != endedAssignmentId)
            && (a.Status == NurseAssignmentStatus.Assigned || a.Status == NurseAssignmentStatus.Accepted
                || a.Status == NurseAssignmentStatus.AssessmentInProgress));
        if (others > 0) return;
        var shiftEnd = await _db.NurseShifts
            .Where(sh => sh.NurseProfileId == nurse.Id && sh.Status == NurseShiftStatus.Active && sh.ActualEndTime == null)
            .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
        nurse.Availability = NurseAssignmentRules.AfterLastAssignmentEnds(nurse.Availability,
            NurseAssignmentRules.IsShiftCurrent(shiftEnd, DateTime.UtcNow));
        nurse.UpdatedAt = DateTime.UtcNow;
    }

    public async Task<(bool Success, string? Error)> AssignNurseAsync(
        int caseId, int nurseProfileId, string assignedByUserId, string assignedByName)
    {
        // ── Validate the case ─────────────────────────────────────────────────
        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        // Case must be awaiting nurse or waiting without a nurse already assigned.
        if (triageCase.Status != TriageCaseStatus.AwaitingNurse
         && triageCase.Status != TriageCaseStatus.Waiting)
            return (false, "This case is no longer awaiting nurse assignment.");

        if (triageCase.AssignedNurseProfileId == nurseProfileId)
            return (false, "This case is already assigned to this nurse.");

        // ── Validate the nurse ─────────────────────────────────────────────────
        var nurse = await _db.NurseProfiles
            .Include(n => n.User)
            .Include(n => n.Assignments)
            .FirstOrDefaultAsync(n => n.Id == nurseProfileId && n.IsActive);

        if (nurse == null) return (false, "The selected nurse was not found or is inactive.");
        var nowUtc = DateTime.UtcNow;
        var shiftEnd = await _db.NurseShifts
            .Where(sh => sh.NurseProfileId == nurseProfileId && sh.Status == NurseShiftStatus.Active && sh.ActualEndTime == null)
            .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
        var activeCount = nurse.Assignments.Count(x => NurseAssignmentRules.IsActive(x.Status));
        var notAllowed = NurseAssignmentRules.CanReceiveAssignment(nurse.User.FullName, nurse.IsActive, nurse.User.IsActive,
            nurse.Availability, shiftEnd, nowUtc, activeCount, nurse.MaxConcurrentCases);
        if (notAllowed != null) return (false, notAllowed);

        int? fromNurseProfileId = triageCase.AssignedNurseProfileId;
        string? fromNurseName = null;

        if (fromNurseProfileId.HasValue)
        {
            var prevAssignment = await _db.NurseAssignments
                .Where(a => a.TriageCaseId == caseId
                         && a.NurseProfileId == fromNurseProfileId.Value
                         && (a.Status == NurseAssignmentStatus.Assigned
                          || a.Status == NurseAssignmentStatus.Accepted
                          || a.Status == NurseAssignmentStatus.AssessmentInProgress))
                .FirstOrDefaultAsync();

            if (prevAssignment != null)
            {
                prevAssignment.Status        = NurseAssignmentStatus.Released;
                prevAssignment.ReleasedAt    = DateTime.UtcNow;
                prevAssignment.ReleaseReason = "Reassigned to another nurse";
            }

            var prevNurse = await _db.NurseProfiles
                .Include(n => n.User)
                .FirstOrDefaultAsync(n => n.Id == fromNurseProfileId.Value);
            fromNurseName = prevNurse?.User.FullName;
            if (prevNurse != null) await RestoreAvailabilityAfterReleaseAsync(prevNurse, prevAssignment?.Id);
        }

        // ── Create the new assignment ──────────────────────────────────────────
        var oldAvailabilityForEvent = nurse.Availability;
        var assignment = new NurseAssignment
        {
            TriageCaseId      = caseId,
            NurseProfileId    = nurseProfileId,
            Status            = NurseAssignmentStatus.Assigned,
            AssignedByUserId  = assignedByUserId,
            AssignedAt        = DateTime.UtcNow
        };
        _db.NurseAssignments.Add(assignment);

        triageCase.AssignedNurseProfileId = nurseProfileId;
        triageCase.UpdatedAt               = DateTime.UtcNow;

        // If the case was in the old Waiting status, move it to AwaitingNurse
        // so the nurse-assignment workflow is now active.
        if (triageCase.Status == TriageCaseStatus.Waiting)
            triageCase.Status = TriageCaseStatus.AwaitingNurse;

        // Set nurse to Assigned status if currently Available
        if (nurse.Availability == NurseAvailabilityStatus.Available)
        {
            nurse.Availability = NurseAvailabilityStatus.Assigned;
            nurse.UpdatedAt    = DateTime.UtcNow;
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        // ── Raise events ───────────────────────────────────────────────────────
        await _dispatcher.DispatchAsync(new NurseAssignedEvent
        {
            CaseId           = caseId,
            CaseNumber       = triageCase.CaseNumber,
            PatientName      = triageCase.DisplayName,
            NurseProfileId   = nurseProfileId,
            NurseUserId      = nurse.UserId,
            NurseName        = nurse.User.FullName,
            AssignedByUserId = assignedByUserId,
            AssignedByName   = assignedByName
        });

        // Push availability change so receptionist panel updates
        await _dispatcher.DispatchAsync(new NurseAvailabilityChangedEvent
        {
            NurseProfileId  = nurse.Id,
            NurseUserId     = nurse.UserId,
            NurseName       = nurse.User.FullName,
            OldStatus       = oldAvailabilityForEvent,
            NewStatus       = nurse.Availability,
            ChangedByUserId = assignedByUserId,
            ChangedByName   = assignedByName
        });

        // If this was a reassignment, raise the reassignment event too
        if (fromNurseProfileId.HasValue)
        {
            await _dispatcher.DispatchAsync(new NurseAssignmentReassignedEvent
            {
                CaseId            = caseId,
                CaseNumber        = triageCase.CaseNumber,
                PatientName       = triageCase.DisplayName,
                Reason            = "Reassigned by receptionist",
                ReassignedByUserId= assignedByUserId,
                ReassignedByName  = assignedByName,
                FromNurseProfileId = fromNurseProfileId.Value,
                FromNurseName      = fromNurseName,
                ToNurseProfileId   = nurseProfileId,
                ToNurseName        = nurse.User.FullName
            });
        }

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> ReassignNurseAsync(
        int caseId, int newNurseProfileId, string reason,
        string reassignedByUserId, string reassignedByName)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "A reason is required to reassign a case.");

        return await AssignNurseInternalAsync(caseId, newNurseProfileId, reason,
            reassignedByUserId, reassignedByName);
    }

    /// <summary>Internal shared logic for AssignNurseAsync and ReassignNurseAsync.</summary>
    private async Task<(bool Success, string? Error)> AssignNurseInternalAsync(
        int caseId, int newNurseProfileId, string? reason,
        string assignedByUserId, string assignedByName)
    {
        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        if (triageCase.Status is TriageCaseStatus.Completed
                              or TriageCaseStatus.LeftWithoutBeingSeen)
            return (false, "Cannot reassign a closed case.");

        var newNurse = await _db.NurseProfiles
            .Include(n => n.User)
            .Include(n => n.Assignments)
            .FirstOrDefaultAsync(n => n.Id == newNurseProfileId && n.IsActive);

        if (newNurse == null) return (false, "The selected nurse was not found or is inactive.");
        var shiftEndUtc = await _db.NurseShifts
            .Where(sh => sh.NurseProfileId == newNurseProfileId && sh.Status == NurseShiftStatus.Active && sh.ActualEndTime == null)
            .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
        var activeNow = newNurse.Assignments.Count(x => NurseAssignmentRules.IsActive(x.Status)
                                                          && x.TriageCaseId != caseId);
        var notAllowed = NurseAssignmentRules.CanReceiveAssignment(newNurse.User.FullName, newNurse.IsActive,
            newNurse.User.IsActive, newNurse.Availability, shiftEndUtc, DateTime.UtcNow, activeNow, newNurse.MaxConcurrentCases);
        if (notAllowed != null) return (false, notAllowed);
        if (triageCase.AssignedNurseProfileId == newNurseProfileId)
            return (false, "This case is already assigned to this nurse.");

        int? fromNurseProfileId = triageCase.AssignedNurseProfileId;
        string? fromNurseName = null;

        if (fromNurseProfileId.HasValue)
        {
            var prevAssignment = await _db.NurseAssignments
                .Where(a => a.TriageCaseId == caseId
                         && a.NurseProfileId == fromNurseProfileId.Value
                         && (a.Status == NurseAssignmentStatus.Assigned
                          || a.Status == NurseAssignmentStatus.Accepted
                          || a.Status == NurseAssignmentStatus.AssessmentInProgress))
                .FirstOrDefaultAsync();

            if (prevAssignment != null)
            {
                prevAssignment.Status        = NurseAssignmentStatus.Released;
                prevAssignment.ReleasedAt    = DateTime.UtcNow;
                prevAssignment.ReleaseReason = reason ?? "Reassigned";
            }

            var prevNurse = await _db.NurseProfiles
                .Include(n => n.User)
                .FirstOrDefaultAsync(n => n.Id == fromNurseProfileId.Value);
            fromNurseName = prevNurse?.User.FullName;
            if (prevNurse != null) await RestoreAvailabilityAfterReleaseAsync(prevNurse, prevAssignment?.Id);
        }

        var assignment = new NurseAssignment
        {
            TriageCaseId      = caseId,
            NurseProfileId    = newNurseProfileId,
            Status            = NurseAssignmentStatus.Assigned,
            AssignedByUserId  = assignedByUserId,
            AssignedAt        = DateTime.UtcNow
        };
        _db.NurseAssignments.Add(assignment);

        triageCase.AssignedNurseProfileId = newNurseProfileId;
        triageCase.UpdatedAt               = DateTime.UtcNow;

        // A case already "WithNurse" must return to AwaitingNurse so the new nurse can accept it.
        if (triageCase.Status is TriageCaseStatus.Waiting or TriageCaseStatus.WithNurse)
            triageCase.Status = TriageCaseStatus.AwaitingNurse;
        if (newNurse.Availability == NurseAvailabilityStatus.Available)
        {
            newNurse.Availability = NurseAvailabilityStatus.Assigned;
            newNurse.UpdatedAt    = DateTime.UtcNow;
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        await _dispatcher.DispatchAsync(new NurseAssignedEvent
        {
            CaseId           = caseId,
            CaseNumber       = triageCase.CaseNumber,
            PatientName      = triageCase.DisplayName,
            NurseProfileId   = newNurseProfileId,
            NurseUserId      = newNurse.UserId,
            NurseName        = newNurse.User.FullName,
            AssignedByUserId = assignedByUserId,
            AssignedByName   = assignedByName
        });

        if (fromNurseProfileId.HasValue)
        {
            await _dispatcher.DispatchAsync(new NurseAssignmentReassignedEvent
            {
                CaseId             = caseId,
                CaseNumber          = triageCase.CaseNumber,
                PatientName         = triageCase.DisplayName,
                Reason              = reason ?? "Reassigned",
                ReassignedByUserId  = assignedByUserId,
                ReassignedByName    = assignedByName,
                FromNurseProfileId  = fromNurseProfileId.Value,
                FromNurseName        = fromNurseName,
                ToNurseProfileId     = newNurseProfileId,
                ToNurseName          = newNurse.User.FullName
            });
        }

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> ReleaseNurseAsync(
        int caseId, string reason, string releasedByUserId, string releasedByName)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "A reason is required to release a nurse assignment.");

        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");
        if (!triageCase.AssignedNurseProfileId.HasValue)
            return (false, "No nurse is assigned to this case.");

        var nurseProfileId = triageCase.AssignedNurseProfileId.Value;

        var activeAssignment = await _db.NurseAssignments
            .Where(a => a.TriageCaseId == caseId
                     && a.NurseProfileId == nurseProfileId
                     && (a.Status == NurseAssignmentStatus.Assigned
                      || a.Status == NurseAssignmentStatus.Accepted
                      || a.Status == NurseAssignmentStatus.AssessmentInProgress))
            .FirstOrDefaultAsync();

        if (activeAssignment != null)
        {
            activeAssignment.Status        = NurseAssignmentStatus.Released;
            activeAssignment.ReleasedAt    = DateTime.UtcNow;
            activeAssignment.ReleaseReason  = reason;
        }

        var fromNurse = await _db.NurseProfiles
            .Include(n => n.User)
            .FirstOrDefaultAsync(n => n.Id == nurseProfileId);

        triageCase.AssignedNurseProfileId = null;
        triageCase.UpdatedAt               = DateTime.UtcNow;

        // Move back to AwaitingNurse so the receptionist can reassign
        if (triageCase.Status == TriageCaseStatus.WithNurse)
            triageCase.Status = TriageCaseStatus.AwaitingNurse;

        await _db.SaveChangesAsync();

        await _dispatcher.DispatchAsync(new NurseAssignmentReassignedEvent
        {
            CaseId             = caseId,
            CaseNumber          = triageCase.CaseNumber,
            PatientName         = triageCase.DisplayName,
            Reason              = reason,
            ReassignedByUserId  = releasedByUserId,
            ReassignedByName    = releasedByName,
            FromNurseProfileId  = nurseProfileId,
            FromNurseName        = fromNurse?.User.FullName,
            ToNurseProfileId     = null,
            ToNurseName          = null
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // NURSE SIDE: dashboard, accept, assessment, reassessment, availability
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<NurseDashboardViewModel> GetNurseDashboardAsync(string nurseUserId)
    {
        var nurse = await _db.NurseProfiles
            .Include(n => n.Assignments)
            .Include(n => n.Shifts)
            .FirstOrDefaultAsync(n => n.UserId == nurseUserId);

        if (nurse == null)
            return new NurseDashboardViewModel();

        // Get active shift
        var activeShift = nurse.Shifts
            .FirstOrDefault(s => s.Status == NurseShiftStatus.Active && s.ActualEndTime == null);

        // Cases assigned to this nurse awaiting acceptance
        var assignedToMe = await _db.TriageCases
            .Include(t => t.Patient).ThenInclude(p => p.User)
            .Include(t => t.NurseAssignments)
            .Where(t => t.AssignedNurseProfileId == nurse.Id
                     && t.Status == TriageCaseStatus.AwaitingNurse)
            .OrderBy(t => t.ArrivedAt)
            .Select(t => new NurseCaseItem
            {
                CaseId            = t.Id,
                CaseNumber        = t.CaseNumber,
                PatientName       = t.DisplayName,
                ChiefComplaint    = t.ChiefComplaint,
                Status            = t.Status,
                SuggestedPriority = t.SuggestedPriority,
                AssignedPriority  = t.AssignedPriority,
                ArrivedAt          = t.ArrivedAt,
                AssignmentId       = t.NurseAssignments
                    .Where(a => a.NurseProfileId == nurse.Id
                             && a.Status == NurseAssignmentStatus.Assigned)
                    .Select(a => (int?)a.Id).FirstOrDefault()
            })
            .ToListAsync();

        // Cases the nurse is actively assessing
        var inProgress = await _db.TriageCases
            .Include(t => t.Patient).ThenInclude(p => p.User)
            .Where(t => t.AssignedNurseProfileId == nurse.Id
                     && t.Status == TriageCaseStatus.WithNurse)
            .OrderByDescending(t => t.NurseAcceptedAt)
            .Select(t => new NurseCaseItem
            {
                CaseId            = t.Id,
                CaseNumber        = t.CaseNumber,
                PatientName       = t.DisplayName,
                ChiefComplaint    = t.ChiefComplaint,
                Status            = t.Status,
                SuggestedPriority = t.SuggestedPriority,
                AssignedPriority  = t.AssignedPriority,
                ArrivedAt          = t.ArrivedAt,
                NurseAcceptedAt   = t.NurseAcceptedAt
            })
            .ToListAsync();

        // Unassigned pool is intentionally NOT populated for nurses.
        // Nurses can only see patients specifically assigned to them.
        // The receptionist handles the unassigned pool and makes assignments.

        var activeCount = nurse.Assignments.Count(a =>
            a.Status == NurseAssignmentStatus.Assigned
         || a.Status == NurseAssignmentStatus.Accepted
         || a.Status == NurseAssignmentStatus.AssessmentInProgress);

        // Count unread assignment notifications
        var unreadAssignmentCount = await _db.Notifications
            .CountAsync(n => n.UserId == nurseUserId
                          && !n.IsRead
                          && n.Title.Contains("Assignment"));

        return new NurseDashboardViewModel
        {
            AssignedToMe       = assignedToMe,
            InProgress         = inProgress,
            UnassignedPool     = new List<NurseCaseItem>(),
            MyAvailability     = nurse.Availability,
            NurseProfileId     = nurse.Id,
            ActiveCaseCount    = activeCount,
            MaxConcurrentCases = nurse.MaxConcurrentCases,
            IsOnShift          = activeShift != null,
            ActiveShiftId      = activeShift?.Id,
            ShiftStartTime     = activeShift?.ExpectedStartTime,
            ShiftEndTime       = activeShift?.ExpectedEndTime,
            ActualStartTime    = activeShift?.ActualStartTime,
            RemainingShiftDuration = activeShift != null
                ? activeShift.ExpectedEndTime - DateTime.UtcNow
                : null,
            UnreadAssignmentCount = unreadAssignmentCount
        };
    }

    public async Task<(bool Success, string? Error)> AcceptAssignmentAsync(
        int caseId, string nurseUserId, string nurseName)
    {
        var nurse = await _db.NurseProfiles
            .FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return (false, "Nurse profile not found.");
        if (nurse.Availability == NurseAvailabilityStatus.Unavailable)
            return (false, "You are currently unavailable and cannot accept assignments.");

        // Shift currency: a nurse whose expected shift end has passed cannot accept
        // new assignments (the expiry service may not have caught up yet).
        var shiftEnd = await _db.NurseShifts
            .Where(sh => sh.NurseProfileId == nurse.Id && sh.Status == NurseShiftStatus.Active && sh.ActualEndTime == null)
            .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
        if (!NurseAssignmentRules.IsShiftCurrent(shiftEnd, DateTime.UtcNow))
            return (false, "Your shift has ended or expired. Start a new shift before accepting assignments.");

        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);
        if (triageCase == null) return (false, "Triage case not found.");

        if (triageCase.AssignedNurseProfileId != nurse.Id)
            return (false, "This case is not assigned to you.");

        if (triageCase.Status != TriageCaseStatus.AwaitingNurse)
            return (false, "This case is no longer awaiting acceptance.");

        // Load the active assignment for RowVersion concurrency protection
        var assignment = await _db.NurseAssignments
            .Where(a => a.TriageCaseId == caseId
                     && a.NurseProfileId == nurse.Id
                     && a.Status == NurseAssignmentStatus.Assigned)
            .FirstOrDefaultAsync();

        if (assignment == null)
            return (false, "Assignment record not found.");

        // Workload check: count active cases EXCLUDING this one (it transitions
        // from Assigned to Accepted in this same call, so it must not count twice).
        var activeCount = await _db.NurseAssignments
            .CountAsync(a => a.NurseProfileId == nurse.Id
                         && a.Id != assignment.Id
                         && (a.Status == NurseAssignmentStatus.Assigned
                          || a.Status == NurseAssignmentStatus.Accepted
                          || a.Status == NurseAssignmentStatus.AssessmentInProgress));
        if (activeCount >= nurse.MaxConcurrentCases)
            return (false, $"You have reached your maximum of {nurse.MaxConcurrentCases} active cases.");

        // Atomically accept: update assignment + case in one SaveChanges
        assignment.Status      = NurseAssignmentStatus.Accepted;
        assignment.AcceptedAt  = DateTime.UtcNow;

        triageCase.Status         = TriageCaseStatus.WithNurse;
        triageCase.NurseAcceptedAt = DateTime.UtcNow;
        triageCase.UpdatedAt       = DateTime.UtcNow;

        // Set availability: after accepting, include this case in the count.
        var totalActive = activeCount + 1;
        nurse.Availability = totalActive < nurse.MaxConcurrentCases
            ? NurseAvailabilityStatus.Available
            : NurseAvailabilityStatus.Busy;
        nurse.UpdatedAt    = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This assignment was modified by another user. Please refresh and try again.");
        }

        await _dispatcher.DispatchAsync(new NurseAcceptedEvent
        {
            CaseId         = caseId,
            CaseNumber     = triageCase.CaseNumber,
            PatientName    = triageCase.DisplayName,
            NurseProfileId = nurse.Id,
            NurseUserId    = nurse.UserId,
            NurseName      = nurseName
        });

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> SubmitAssessmentAsync(
        TriageAssessmentViewModel vm, string nurseUserId, string nurseName)
    {
        var nurse = await _db.NurseProfiles
            .FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return (false, "Nurse profile not found.");

        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == vm.CaseId);
        if (triageCase == null) return (false, "Triage case not found.");

        // Only the assigned nurse can submit the assessment
        if (triageCase.AssignedNurseProfileId != nurse.Id)
            return (false, "Only the assigned nurse can submit the assessment for this case.");

        if (triageCase.Status != TriageCaseStatus.WithNurse)
            return (false, "The assessment can only be submitted while the case is with the nurse.");

        // Server recomputes suggested priority from the submitted vitals
        var suggested = TriagePriorityRules.Suggest(
            vm.TemperatureCelsius, vm.PulseRate,
            vm.BloodPressureSystolic, vm.BloodPressureDiastolic,
            vm.RespiratoryRate, vm.OxygenSaturation);

        if (!Enum.IsDefined(typeof(TriagePriority), (int)vm.AssignedPriority))
            return (false, "Invalid priority.");
        var vitalsError = VitalSignValidator.Validate(vm.TemperatureCelsius, vm.PulseRate,
            vm.BloodPressureSystolic, vm.BloodPressureDiastolic, vm.RespiratoryRate, vm.OxygenSaturation);
        if (vitalsError != null) return (false, vitalsError);
        var assigned = vm.AssignedPriority;
        var isOverridden = assigned != suggested;

        if (isOverridden && string.IsNullOrWhiteSpace(vm.PriorityOverrideReason))
            return (false, "A reason is required when overriding the suggested priority.");

        // ── Update the case with the assessment ────────────────────────────────
        triageCase.ChiefComplaint           = vm.ChiefComplaint;
        triageCase.Symptoms                  = vm.Symptoms;
        triageCase.TemperatureCelsius        = vm.TemperatureCelsius;
        triageCase.PulseRate                 = vm.PulseRate;
        triageCase.BloodPressureSystolic     = vm.BloodPressureSystolic;
        triageCase.BloodPressureDiastolic    = vm.BloodPressureDiastolic;
        triageCase.RespiratoryRate           = vm.RespiratoryRate;
        triageCase.OxygenSaturation          = vm.OxygenSaturation;
        triageCase.SuggestedPriority         = suggested;
        triageCase.AssignedPriority          = assigned;
        triageCase.IsOverridden               = isOverridden;
        triageCase.PriorityOverrideReason     = isOverridden ? vm.PriorityOverrideReason : null;
        triageCase.Status                    = TriageCaseStatus.AwaitingDoctor;
        triageCase.AssessmentCompletedAt     = DateTime.UtcNow;
        triageCase.UpdatedAt                 = DateTime.UtcNow;

        // ── Nurse assigns the patient to a specific doctor ──────────────────────
        // If the nurse selected a doctor, pre-assign the case so that doctor
        // is notified and can take the case directly. If no doctor is selected,
        // the case goes to the general doctor queue for any available doctor.
        DoctorProfile? assignedDoctor = null;
        if (vm.SelectedDoctorProfileId.HasValue)
        {
            assignedDoctor = await _db.DoctorProfiles
                .Include(d => d.User)
                .FirstOrDefaultAsync(d => d.Id == vm.SelectedDoctorProfileId.Value && d.IsActive);
            if (assignedDoctor != null)
            {
                triageCase.AssignedDoctorProfileId = assignedDoctor.Id;
            }
        }

        // ── Record the vital reading ───────────────────────────────────────────
        _db.TriageVitalReadings.Add(new TriageVitalReading
        {
            TriageCaseId             = vm.CaseId,
            TemperatureCelsius        = vm.TemperatureCelsius,
            PulseRate                 = vm.PulseRate,
            BloodPressureSystolic     = vm.BloodPressureSystolic,
            BloodPressureDiastolic    = vm.BloodPressureDiastolic,
            RespiratoryRate           = vm.RespiratoryRate,
            OxygenSaturation          = vm.OxygenSaturation,
            ObservationNotes          = vm.ClinicalObservations,
            RecordedAt               = DateTime.UtcNow,
            RecordedByUserId          = nurseUserId,
            RecordedByName            = nurseName
        });

        // ── Update the assignment status ──────────────────────────────────────
        var assignment = await _db.NurseAssignments
            .Where(a => a.TriageCaseId == vm.CaseId
                     && a.NurseProfileId == nurse.Id
                     && a.Status == NurseAssignmentStatus.Accepted)
            .FirstOrDefaultAsync();

        if (assignment != null)
        {
            assignment.Status               = NurseAssignmentStatus.AssessmentCompleted;
            assignment.AssessmentCompletedAt = DateTime.UtcNow;
        }

        // Check remaining active assignments. With capacity remaining the nurse
        // returns to Available (they may take another case); otherwise Busy.
        var remainingActive = await _db.NurseAssignments
            .CountAsync(a => a.NurseProfileId == nurse.Id
                         && (assignment == null || a.Id != assignment.Id)
                         && (a.Status == NurseAssignmentStatus.Assigned
                          || a.Status == NurseAssignmentStatus.Accepted
                          || a.Status == NurseAssignmentStatus.AssessmentInProgress));
        if (nurse.Availability != NurseAvailabilityStatus.Unavailable)
        {
            var currentShiftEnd = await _db.NurseShifts
                .Where(sh => sh.NurseProfileId == nurse.Id && sh.Status == NurseShiftStatus.Active && sh.ActualEndTime == null)
                .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
            nurse.Availability =
                remainingActive < nurse.MaxConcurrentCases
                    ? NurseAssignmentRules.AfterLastAssignmentEnds(nurse.Availability,
                        NurseAssignmentRules.IsShiftCurrent(currentShiftEnd, DateTime.UtcNow))
                    : NurseAvailabilityStatus.Busy;
            nurse.UpdatedAt = DateTime.UtcNow;
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        await _dispatcher.DispatchAsync(new NurseAssessmentCompletedEvent
        {
            CaseId          = vm.CaseId,
            CaseNumber      = triageCase.CaseNumber,
            PatientName     = triageCase.DisplayName,
            NurseProfileId  = nurse.Id,
            NurseUserId     = nurse.UserId,
            NurseName       = nurseName,
            AssignedPriority = assigned
        });

        // The NurseAssessmentCompletedEvent handlers push notifications to ALL doctors.
        // If a specific doctor was pre-assigned, they also need a targeted triage-level
        // (Danger/red) notification via their personal SignalR group. We do NOT write
        // a second Notification row (that would cause a duplicate); instead the existing
        // NurseAssessmentCompleted notification handler already covers them. The only
        // extra signal needed here is a SignalR push with the assignment context.
        if (assignedDoctor != null)
        {
            var isCritical = assigned == TriagePriority.Critical;
            await _dispatcher.DispatchAsync(new TriageCaseReassignedEvent
            {
                CaseId            = vm.CaseId,
                CaseNumber        = triageCase.CaseNumber,
                PatientName       = triageCase.DisplayName,
                Reason            = $"Assigned by nurse {nurseName} after assessment.",
                ReassignedByUserId = nurse.UserId,
                ReassignedByName  = nurseName,
                FromDoctorUserId  = null,
                FromDoctorName    = null,
                ToDoctorUserId    = assignedDoctor.UserId,
                ToDoctorName      = $"Dr. {assignedDoctor.User.FullName}"
            });
        }

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> AddReassessmentAsync(
        int caseId, TriageReassessmentViewModel vm, string nurseUserId, string nurseName)
    {
        var nurse = await _db.NurseProfiles
            .FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return (false, "Nurse profile not found.");

        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);
        if (triageCase == null) return (false, "Triage case not found.");

        // Only the assigned nurse or a doctor can record a reassessment
        if (triageCase.AssignedNurseProfileId != nurse.Id)
        {
            // Check if the user is a doctor assigned to the case
            var doctor = await _db.DoctorProfiles
                .FirstOrDefaultAsync(d => d.UserId == nurseUserId);
            if (doctor == null || doctor.Id != triageCase.AssignedDoctorProfileId)
                return (false, "Only the assigned nurse or doctor can record a reassessment.");
        }

        if (triageCase.Status is TriageCaseStatus.Completed or TriageCaseStatus.LeftWithoutBeingSeen)
            return (false, "Cannot add a reading to a closed case.");

        _db.TriageVitalReadings.Add(new TriageVitalReading
        {
            TriageCaseId             = caseId,
            TemperatureCelsius        = vm.TemperatureCelsius,
            PulseRate                 = vm.PulseRate,
            BloodPressureSystolic     = vm.BloodPressureSystolic,
            BloodPressureDiastolic    = vm.BloodPressureDiastolic,
            RespiratoryRate           = vm.RespiratoryRate,
            OxygenSaturation          = vm.OxygenSaturation,
            ObservationNotes          = vm.ObservationNotes,
            RecordedAt               = DateTime.UtcNow,
            RecordedByUserId          = nurseUserId,
            RecordedByName            = nurseName
        });

        await _db.SaveChangesAsync();

        // ── Audit: every reassessment (clinical data write) leaves a trail ────
        await _dispatcher.DispatchAsync(new TriageVitalReadingRecordedEvent
        {
            CaseId           = caseId,
            CaseNumber       = triageCase.CaseNumber,
            PatientName      = triageCase.DisplayName,
            IsReassessment   = true,
            RecordedByUserId = nurseUserId,
            RecordedByName   = nurseName
        });

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> UpdateAvailabilityAsync(
        string nurseUserId, NurseAvailabilityStatus newStatus, string changedByUserId, string changedByName)
    {
        var nurse = await _db.NurseProfiles
            .Include(n => n.User)
            .FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return (false, "Nurse profile not found.");

        // Prevent switching to Unavailable if the nurse has active assignments
        if (!Enum.IsDefined(typeof(NurseAvailabilityStatus), newStatus))
            return (false, "Invalid availability.");
        var activeCount = await _db.NurseAssignments
            .CountAsync(a => a.NurseProfileId == nurse.Id
                         && (a.Status == NurseAssignmentStatus.Assigned
                          || a.Status == NurseAssignmentStatus.Accepted
                          || a.Status == NurseAssignmentStatus.AssessmentInProgress));
        var shiftEnd = await _db.NurseShifts
            .Where(sh => sh.NurseProfileId == nurse.Id && sh.Status == NurseShiftStatus.Active && sh.ActualEndTime == null)
            .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
        var invalid = NurseAssignmentRules.ValidateSelfChange(newStatus, activeCount,
            NurseAssignmentRules.IsShiftCurrent(shiftEnd, DateTime.UtcNow), nurse.MaxConcurrentCases);
        if (invalid != null) return (false, invalid);
        var oldStatus = nurse.Availability;
        if (oldStatus == newStatus)
            return (false, "Your availability is already set to this status.");

        nurse.Availability = newStatus;
        nurse.UpdatedAt    = DateTime.UtcNow;
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "Your status changed at the same moment (for example a new assignment). Please refresh and try again.");
        }

        await _dispatcher.DispatchAsync(new NurseAvailabilityChangedEvent
        {
            NurseProfileId  = nurse.Id,
            NurseUserId     = nurse.UserId,
            NurseName       = nurse.User.FullName,
            OldStatus       = oldStatus,
            NewStatus       = newStatus,
            ChangedByUserId = changedByUserId,
            ChangedByName   = changedByName
        });

        return (true, null);
    }

    public async Task<IList<TriageVitalReading>> GetAssessmentHistoryAsync(int caseId)
    {
        return await _db.TriageVitalReadings
            .Where(v => v.TriageCaseId == caseId)
            .OrderBy(v => v.RecordedAt)
            .ToListAsync();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // SHIFT MANAGEMENT
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)> StartShiftAsync(
        string nurseUserId, DateTime expectedEndTime, string startedByUserId, string startedByName)
    {
        var nurse = await _db.NurseProfiles
            .Include(n => n.User)
            .FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return (false, "Nurse profile not found.");

        var now = DateTime.UtcNow;

        // Validate expected end time is in the future
        if (expectedEndTime <= now)
            return (false, "Expected end time must be in the future.");
        if (expectedEndTime > now.AddHours(16))
            return (false, "A shift cannot be longer than 16 hours.");

        // Prevent overlapping active shifts
        var existingActiveShift = await _db.NurseShifts
            .FirstOrDefaultAsync(s => s.NurseProfileId == nurse.Id
                                  && s.Status == NurseShiftStatus.Active
                                  && s.ActualEndTime == null);
        if (existingActiveShift != null)
            return (false, "You already have an active shift. Please end it before starting a new one.");

        // Create and start the shift
        var shift = new NurseShift
        {
            NurseProfileId     = nurse.Id,
            ExpectedStartTime   = now,
            ExpectedEndTime     = expectedEndTime,
            ActualStartTime     = now,
            Status              = NurseShiftStatus.Active,
            IsConfirmed         = true,
            CreatedAt           = now
        };
        _db.NurseShifts.Add(shift);

        // Set nurse to Available (they just started their shift)
        var oldAvailability = nurse.Availability;
        nurse.Availability = NurseAvailabilityStatus.Available;
        nurse.UpdatedAt    = now;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "A conflict occurred. Please try again.");
        }

        // Raise shift started event
        await _dispatcher.DispatchAsync(new NurseShiftStartedEvent
        {
            NurseProfileId    = nurse.Id,
            NurseUserId       = nurse.UserId,
            NurseName         = nurse.User.FullName,
            ExpectedStartTime = shift.ExpectedStartTime,
            ExpectedEndTime   = shift.ExpectedEndTime,
            ActualStartTime    = shift.ActualStartTime!.Value,
            StartedByUserId   = startedByUserId,
            StartedByName     = startedByName
        });

        // Also dispatch availability change so receptionist panel updates
        await _dispatcher.DispatchAsync(new NurseAvailabilityChangedEvent
        {
            NurseProfileId  = nurse.Id,
            NurseUserId      = nurse.UserId,
            NurseName        = nurse.User.FullName,
            OldStatus        = oldAvailability,
            NewStatus        = NurseAvailabilityStatus.Available,
            ChangedByUserId  = startedByUserId,
            ChangedByName    = startedByName
        });

        return (true, null);
    }

    public async Task<(bool Success, string? Error, int UnfinishedCount)> EndShiftAsync(
        string nurseUserId, string? handoverNotes, int? handoverToNurseProfileId,
        string endedByUserId, string endedByName)
    {
        var nurse = await _db.NurseProfiles
            .Include(n => n.User)
            .FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return (false, "Nurse profile not found.", 0);

        // Find the active shift
        var activeShift = await _db.NurseShifts
            .FirstOrDefaultAsync(s => s.NurseProfileId == nurse.Id
                                  && s.Status == NurseShiftStatus.Active
                                  && s.ActualEndTime == null);
        if (activeShift == null)
            return (false, "You do not have an active shift to end.", 0);

        // Count unfinished assignments
        var unfinishedAssignments = await _db.NurseAssignments
            .Where(a => a.NurseProfileId == nurse.Id
                     && (a.Status == NurseAssignmentStatus.Assigned
                      || a.Status == NurseAssignmentStatus.Accepted
                      || a.Status == NurseAssignmentStatus.AssessmentInProgress))
            .ToListAsync();

        var unfinishedCount = unfinishedAssignments.Count;
        var handoverEvents = new List<NurseAssignedEvent>();

        // If there are unfinished assignments, handover notes are mandatory
        if (unfinishedCount > 0)
        {
            if (string.IsNullOrWhiteSpace(handoverNotes))
                return (false, "Handover notes are required when you have unfinished assignments.", unfinishedCount);

            // If a handover nurse is specified, transfer the assignments
            if (handoverToNurseProfileId.HasValue)
            {
                var handoverNurse = await _db.NurseProfiles
                    .Include(n => n.User)
                    .FirstOrDefaultAsync(n => n.Id == handoverToNurseProfileId.Value && n.IsActive);
                if (handoverNurse == null)
                    return (false, "The selected handover nurse was not found or is inactive.", unfinishedCount);

                // Validate handover nurse has an active shift
                if (handoverNurse.Id == nurse.Id)
                    return (false, "You cannot hand over to yourself.", unfinishedCount);
                var handoverShiftEnd = await _db.NurseShifts
                    .Where(sh => sh.NurseProfileId == handoverNurse.Id && sh.Status == NurseShiftStatus.Active && sh.ActualEndTime == null)
                    .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
                if (!NurseAssignmentRules.IsShiftCurrent(handoverShiftEnd, DateTime.UtcNow) ||
                    handoverNurse.Availability == NurseAvailabilityStatus.Unavailable)
                    return (false, "The selected handover nurse is not on a current shift or is unavailable.", unfinishedCount);

                foreach (var assignment in unfinishedAssignments)
                {
                    assignment.Status             = NurseAssignmentStatus.Released;
                    assignment.ReleasedAt         = DateTime.UtcNow;
                    assignment.ReleaseReason       = $"Shift ended — handed over to {handoverNurse.User.FullName}";
                    assignment.HandoverNotes      = handoverNotes;
                    assignment.HandoverToNurseProfileId = handoverNurse.Id;

                    // Create new assignment for the handover nurse
                    _db.NurseAssignments.Add(new NurseAssignment
                    {
                        TriageCaseId      = assignment.TriageCaseId,
                        NurseProfileId    = handoverNurse.Id,
                        Status            = NurseAssignmentStatus.Assigned,
                        AssignedByUserId  = endedByUserId,
                        AssignedAt        = DateTime.UtcNow
                    });

                    // Update the triage case
                    var triageCase = await _db.TriageCases
                        .FirstOrDefaultAsync(c => c.Id == assignment.TriageCaseId);
                    if (triageCase != null)
                    {
                        triageCase.AssignedNurseProfileId = handoverNurse.Id;
                        triageCase.UpdatedAt = DateTime.UtcNow;
                        // The new nurse must be able to Accept: a case already "WithNurse" goes back to AwaitingNurse.
                        if (triageCase.Status == TriageCaseStatus.WithNurse)
                            triageCase.Status = TriageCaseStatus.AwaitingNurse;
                        handoverEvents.Add(new NurseAssignedEvent
                        {
                            CaseId = triageCase.Id, CaseNumber = triageCase.CaseNumber, PatientName = triageCase.DisplayName,
                            NurseProfileId = handoverNurse.Id, NurseUserId = handoverNurse.UserId, NurseName = handoverNurse.User.FullName,
                            AssignedByUserId = endedByUserId, AssignedByName = endedByName
                        });
                    }
                }

                // Notify the handover nurse about the transferred assignments
                if (handoverNurse.Availability == NurseAvailabilityStatus.Available)
                    handoverNurse.Availability = NurseAvailabilityStatus.Assigned;
            }
            // If no handover nurse specified, the assignments stay with the
            // original nurse's Released status and the cases go back to the pool
            else
            {
                foreach (var assignment in unfinishedAssignments)
                {
                    assignment.Status             = NurseAssignmentStatus.Released;
                    assignment.ReleasedAt         = DateTime.UtcNow;
                    assignment.ReleaseReason       = "Shift ended — no handover nurse designated";
                    assignment.HandoverNotes      = handoverNotes;

                    var triageCase = await _db.TriageCases
                        .FirstOrDefaultAsync(c => c.Id == assignment.TriageCaseId);
                    if (triageCase != null)
                    {
                        triageCase.AssignedNurseProfileId = null;
                        triageCase.UpdatedAt = DateTime.UtcNow;
                        if (triageCase.Status == TriageCaseStatus.WithNurse)
                            triageCase.Status = TriageCaseStatus.AwaitingNurse;
                    }
                }
            }
        }

        // End the shift
        var now = DateTime.UtcNow;
        activeShift.Status        = NurseShiftStatus.Ended;
        activeShift.ActualEndTime = now;
        activeShift.HandoverNotes = handoverNotes;
        activeShift.HandoverToNurseProfileId = handoverToNurseProfileId;
        activeShift.UpdatedAt     = now;

        // Set nurse to Unavailable
        var oldAvailability = nurse.Availability;
        nurse.Availability = NurseAvailabilityStatus.Unavailable;
        nurse.UpdatedAt    = now;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "A conflict occurred while ending the shift. Please try again.", unfinishedCount);
        }

        // Notify the receiving nurse(s) per case, only now that the transfer is committed.
        foreach (var ev in handoverEvents) await _dispatcher.DispatchAsync(ev);

        // Raise shift ended event
        string? handoverNurseName = null;
        if (handoverToNurseProfileId.HasValue)
        {
            var hn = await _db.NurseProfiles
                .Include(n => n.User)
                .FirstOrDefaultAsync(n => n.Id == handoverToNurseProfileId.Value);
            handoverNurseName = hn?.User.FullName;
        }

        await _dispatcher.DispatchAsync(new NurseShiftEndedEvent
        {
            NurseProfileId    = nurse.Id,
            NurseUserId       = nurse.UserId,
            NurseName         = nurse.User.FullName,
            ActualEndTime     = now,
            UnfinishedAssignmentCount = unfinishedCount,
            HasHandoverNotes  = !string.IsNullOrWhiteSpace(handoverNotes),
            HandoverToNurseProfileId = handoverToNurseProfileId,
            HandoverToNurseName = handoverNurseName,
            EndedByUserId     = endedByUserId,
            EndedByName       = endedByName
        });

        // Also dispatch availability change
        await _dispatcher.DispatchAsync(new NurseAvailabilityChangedEvent
        {
            NurseProfileId  = nurse.Id,
            NurseUserId     = nurse.UserId,
            NurseName       = nurse.User.FullName,
            OldStatus       = oldAvailability,
            NewStatus       = NurseAvailabilityStatus.Unavailable,
            ChangedByUserId = endedByUserId,
            ChangedByName   = endedByName
        });

        return (true, null, unfinishedCount);
    }

    public async Task<NurseShift?> GetActiveShiftAsync(string nurseUserId)
    {
        var nurse = await _db.NurseProfiles.FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return null;

        return await _db.NurseShifts
            .FirstOrDefaultAsync(s => s.NurseProfileId == nurse.Id
                                  && s.Status == NurseShiftStatus.Active
                                  && s.ActualEndTime == null);
    }

    public async Task<EndShiftViewModel> GetEndShiftViewModelAsync(string nurseUserId)
    {
        var nurse = await _db.NurseProfiles.FirstOrDefaultAsync(n => n.UserId == nurseUserId);
        if (nurse == null) return new EndShiftViewModel();

        var activeShift = await _db.NurseShifts
            .FirstOrDefaultAsync(s => s.NurseProfileId == nurse.Id
                                  && s.Status == NurseShiftStatus.Active
                                  && s.ActualEndTime == null);

        var unfinishedCount = await _db.NurseAssignments
            .CountAsync(a => a.NurseProfileId == nurse.Id
                         && (a.Status == NurseAssignmentStatus.Assigned
                          || a.Status == NurseAssignmentStatus.Accepted
                          || a.Status == NurseAssignmentStatus.AssessmentInProgress));

        // Get available nurses for handover (on shift, Available, not this nurse)
        var handoverNurses = await GetAssignableNursesAsync();
        var availableForHandover = handoverNurses
            .Where(n => n.NurseProfileId != nurse.Id && n.CanAssign)
            .ToList();

        return new EndShiftViewModel
        {
            ShiftId = activeShift?.Id ?? 0,
            UnfinishedAssignmentCount = unfinishedCount,
            AvailableNursesForHandover = availableForHandover
        };
    }
}

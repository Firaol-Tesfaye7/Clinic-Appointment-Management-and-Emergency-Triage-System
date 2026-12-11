using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Triage;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Triage case service. All DB mutations happen here.
/// Events are raised AFTER SaveChangesAsync succeeds.
/// No manual transactions — each action is a single SaveChanges (already atomic).
/// </summary>
public class TriageService : ITriageService
{
    private readonly ApplicationDbContext _db;
    private readonly IEventDispatcher _dispatcher;
    private readonly ILogger<TriageService> _logger;

    public TriageService(
        ApplicationDbContext db,
        IEventDispatcher dispatcher,
        ILogger<TriageService> logger)
    {
        _db         = db;
        _dispatcher = dispatcher;
        _logger     = logger;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // SUBMIT
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error, int CaseId)>
        SubmitAsync(TriageSubmitViewModel vm, string submittedByUserId, string submittedByName, bool submittedByClinician)
    {
        // ── Professional boundary: the front desk records identity + complaint, never clinical measurements/priority ──
        if (!submittedByClinician)
        {
            vm.TemperatureCelsius = null; vm.PulseRate = null;
            vm.BloodPressureSystolic = null; vm.BloodPressureDiastolic = null;
            vm.RespiratoryRate = null; vm.OxygenSaturation = null;
            vm.AssignedPriority = (TriagePriority_ViewModel)(int)TriageEscalationRules.ProvisionalPriorityForFrontDesk(vm.FrontDeskRedFlag);
            if (vm.FrontDeskRedFlag)
            {
                if (string.IsNullOrWhiteSpace(vm.OverrideReason))
                    return (false, "Describe why this looks like an emergency so the clinician knows what to expect.", 0);
                { var r = "Front-desk red flag: " + vm.OverrideReason.Trim(); vm.OverrideReason = r.Length > 500 ? r[..500] : r; }
            }
            else vm.OverrideReason = null;
        }

        // ── Validate patient info ─────────────────────────────────────────────
        int? patientProfileId = null;
        string? walkInName = null;

        if (!vm.IsWalkIn)
        {
            if (!vm.PatientProfileId.HasValue)
                return (false, "Please select a registered patient or check Walk-in.", 0);

            var patient = await _db.PatientProfiles
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.Id == vm.PatientProfileId.Value);

            if (patient == null)
                return (false, "Selected patient not found.", 0);

            patientProfileId = patient.Id;
            walkInName = patient.User.FullName;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(vm.WalkInName))
                return (false, "Walk-in patient name is required.", 0);
            walkInName = vm.WalkInName;
        }

        // ── Server recomputes the suggested priority (never trusts client) ─────
        var suggested = TriagePriorityRules.Suggest(
            vm.TemperatureCelsius, vm.PulseRate,
            vm.BloodPressureSystolic, vm.BloodPressureDiastolic,
            vm.RespiratoryRate, vm.OxygenSaturation);

        if (!Enum.IsDefined(typeof(TriagePriority), (int)vm.AssignedPriority))
            return (false, "Invalid priority.", 0);
        var vitalsError = VitalSignValidator.Validate(vm.TemperatureCelsius, vm.PulseRate,
            vm.BloodPressureSystolic, vm.BloodPressureDiastolic, vm.RespiratoryRate, vm.OxygenSaturation);
        if (vitalsError != null) return (false, vitalsError, 0);
        var assigned = (TriagePriority)vm.AssignedPriority;
        var isOverridden = assigned != suggested;

        if (isOverridden && string.IsNullOrWhiteSpace(vm.OverrideReason))
            return (false, "A reason is required when overriding the suggested priority.", 0);

        // ── Build the case ────────────────────────────────────────────────────
        var triageCase = new TriageCase
        {
            CaseNumber          = GenerateCaseNumber(),
            PatientProfileId    = patientProfileId,
            WalkInName          = vm.IsWalkIn ? vm.WalkInName : null,
            WalkInAge           = vm.IsWalkIn ? vm.WalkInAge : null,
            WalkInGender        = vm.IsWalkIn ? vm.WalkInGender : null,
            ChiefComplaint      = vm.ChiefComplaint,
            Symptoms            = vm.Symptoms,
            TemperatureCelsius  = vm.TemperatureCelsius,
            PulseRate            = vm.PulseRate,
            BloodPressureSystolic = vm.BloodPressureSystolic,
            BloodPressureDiastolic = vm.BloodPressureDiastolic,
            RespiratoryRate     = vm.RespiratoryRate,
            OxygenSaturation    = vm.OxygenSaturation,
            SuggestedPriority   = suggested,
            AssignedPriority    = assigned,
            IsOverridden        = isOverridden,
            PriorityOverrideReason = isOverridden ? vm.OverrideReason : null,
            Status = TriageCaseStatus.AwaitingNurse, // must be assessed by an assigned nurse before reaching the doctor queue
            ArrivedAt = DateTime.UtcNow, // never trust a client-supplied arrival time (queue-jumping)
            SubmittedByUserId   = submittedByUserId,
            CreatedAt           = DateTime.UtcNow
        };

        _db.TriageCases.Add(triageCase);

        // Record the initial vital signs as the first vital reading.
        // This preserves the submission vitals in the history table so
        // subsequent reassessments can be compared against the original.
        if (vm.TemperatureCelsius.HasValue || vm.PulseRate.HasValue ||
            vm.BloodPressureSystolic.HasValue || vm.BloodPressureDiastolic.HasValue ||
            vm.RespiratoryRate.HasValue || vm.OxygenSaturation.HasValue)
        {
            _db.TriageVitalReadings.Add(new TriageVitalReading
            {
                TriageCase           = triageCase,   // EF will resolve the FK after insert
                TemperatureCelsius   = vm.TemperatureCelsius,
                PulseRate            = vm.PulseRate,
                BloodPressureSystolic  = vm.BloodPressureSystolic,
                BloodPressureDiastolic = vm.BloodPressureDiastolic,
                RespiratoryRate      = vm.RespiratoryRate,
                OxygenSaturation     = vm.OxygenSaturation,
                ObservationNotes     = "Initial assessment",
                RecordedAt           = triageCase.CreatedAt,
                RecordedByUserId     = submittedByUserId,
                RecordedByName       = submittedByName
            });
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "Something went wrong, please try again.", 0);
        }
        catch (DbUpdateException ex)
            when (IsCaseNumberUniqueViolation(ex))
        {
            _logger.LogError(ex, "[TriageService] CaseNumber collision in SubmitAsync.");
            _db.ChangeTracker.Clear();
            return (false, "Something went wrong, please try again.", 0);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "[TriageService] Unexpected DbUpdateException in SubmitAsync.");
            _db.ChangeTracker.Clear();
            return (false, "Something went wrong, please try again.", 0);
        }

        // ── Raise TriageCaseSubmitted AFTER commit ────────────────────────────
        await _dispatcher.DispatchAsync(new TriageCaseSubmittedEvent
        {
            CaseId            = triageCase.Id,
            CaseNumber        = triageCase.CaseNumber,
            PatientName       = walkInName ?? "Unknown",
            AssignedPriority  = triageCase.AssignedPriority,
            ChiefComplaint     = triageCase.ChiefComplaint,
            SubmittedByUserId  = submittedByUserId,
            SubmittedByName   = submittedByName
        });

        return (true, null, triageCase.Id);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // QUEUE
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<IList<TriageQueueItemViewModel>> GetQueueAsync()
    {
        // Single SQL query with ordering: priority ASC, then arrival time ASC.
        // The doctor queue includes Waiting (legacy/direct) and AwaitingDoctor
        // (nurse-completed assessment) cases. InTreatment stays for the "taken" view.
        // Safety net: a Critical patient still waiting for / with a nurse, and a patient nobody has picked up for
        // NurseWaitEscalationMinutes, are shown to doctors too, so the nurse-assignment step can never hide them.
        var now = DateTime.UtcNow;
        var escalationCutoff = now.AddMinutes(-TriageEscalationRules.NurseWaitEscalationMinutes);
        var cases = await _db.TriageCases
            .AsNoTracking()
            .Include(t => t.Patient).ThenInclude(p => p.User)
            .Include(t => t.AssignedDoctor).ThenInclude(d => d.User)
            .Include(t => t.AssignedNurse).ThenInclude(n => n.User)
            .Where(t => t.Status == TriageCaseStatus.AwaitingDoctor
                     || t.Status == TriageCaseStatus.InTreatment
                     || t.Status == TriageCaseStatus.Waiting
                     || ((t.Status == TriageCaseStatus.AwaitingNurse || t.Status == TriageCaseStatus.WithNurse)
                         && t.AssignedPriority == TriagePriority.Critical)
                     || (t.Status == TriageCaseStatus.AwaitingNurse && t.ArrivedAt <= escalationCutoff))
            .OrderBy(t => t.AssignedPriority)    // Critical (1) first
            .ThenBy(t => t.ArrivedAt)            // oldest first within same priority
            .ToListAsync();

        return cases.Select((t, index) => new TriageQueueItemViewModel
        {
            Id                  = t.Id,
            CaseNumber          = t.CaseNumber,
            PatientName         = t.DisplayName,
            Priority            = t.AssignedPriority,
            ChiefComplaint      = t.ChiefComplaint,
            Status              = t.Status,
            AssignedDoctorName  = t.AssignedDoctor?.User != null
                                  ? $"Dr. {t.AssignedDoctor.User.FullName}"
                                  : "",
            ArrivedAt           = t.ArrivedAt,
            CanTake             = TriageEscalationRules.DoctorMayTake(t.Status, t.AssignedPriority, t.ArrivedAt, now),
            IsEscalated         = TriageEscalationRules.BypassesNurseStage(t.Status),
            Rank                = index + 1
        }).ToList();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // DETAILS
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<TriageCaseDetailsViewModel?> GetDetailsAsync(int caseId)
    {
        var t = await _db.TriageCases
            .Include(c => c.Patient).ThenInclude(p => p.User)
            .Include(c => c.AssignedDoctor).ThenInclude(d => d.User)
            .Include(c => c.AssignedNurse).ThenInclude(n => n.User)
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (t == null) return null;

        var submitter = await _db.Users.FindAsync(t.SubmittedByUserId);

        // Load vital history and available doctors
        var vitalHistory = await _db.TriageVitalReadings
            .Where(v => v.TriageCaseId == caseId)
            .OrderBy(v => v.RecordedAt)
            .ToListAsync();

        var availableDoctors = await _db.DoctorProfiles
            .Include(d => d.User)
            .Where(d => d.IsActive)
            .OrderBy(d => d.User.LastName)
            .Select(d => new ClinicAppointmentSystem.ViewModels.Triage.DoctorOptionItem
            {
                ProfileId = d.Id,
                FullName  = $"Dr. {d.User.FirstName} {d.User.LastName}"
            })
            .ToListAsync();

        return new TriageCaseDetailsViewModel
        {
            Id                    = t.Id,
            CaseNumber            = t.CaseNumber,
            PatientName           = t.DisplayName,
            WalkInAge             = t.WalkInAge,
            WalkInGender          = t.WalkInGender,
            IsWalkIn              = t.PatientProfileId == null,
            ChiefComplaint        = t.ChiefComplaint,
            Symptoms              = t.Symptoms,
            TemperatureCelsius    = t.TemperatureCelsius,
            PulseRate             = t.PulseRate,
            BloodPressureSystolic = t.BloodPressureSystolic,
            BloodPressureDiastolic= t.BloodPressureDiastolic,
            RespiratoryRate       = t.RespiratoryRate,
            OxygenSaturation      = t.OxygenSaturation,
            SuggestedPriority     = t.SuggestedPriority,
            AssignedPriority      = t.AssignedPriority,
            IsOverridden          = t.IsOverridden,
            PriorityOverrideReason= t.PriorityOverrideReason,
            SuggestionExplanation = TriagePriorityRules.ExplainSuggestion(
                t.SuggestedPriority, t.TemperatureCelsius, t.PulseRate,
                t.BloodPressureSystolic, t.RespiratoryRate, t.OxygenSaturation),
            Status                = t.Status,
            ArrivedAt             = t.ArrivedAt,
            AttendedAt            = t.AttendedAt,
            ClosedAt              = t.ClosedAt,
            CreatedAt             = t.CreatedAt,
            AssignedDoctorName    = t.AssignedDoctor?.User != null
                                   ? $"Dr. {t.AssignedDoctor.User.FullName}"
                                   : null,
            AssignedDoctorProfileId = t.AssignedDoctorProfileId,
            AssignedNurseName     = t.AssignedNurse?.User != null
                                    ? t.AssignedNurse.User.FullName : null,
            AssessmentCompletedAt = t.AssessmentCompletedAt,
            SubmittedByName       = submitter?.FullName ?? "Unknown",
            TreatmentNotes        = t.TreatmentNotes,
            VitalHistory          = vitalHistory,
            AvailableDoctors      = availableDoctors
        };
    }

    // ══════════════════════════════════════════════════════════════════════════
    // TAKE CASE (doctor assigns self, Waiting -> InTreatment)
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)>
        TakeCaseAsync(int caseId, string doctorUserId, string doctorName)
    {
        var doctor = await _db.DoctorProfiles
            .FirstOrDefaultAsync(d => d.UserId == doctorUserId);
        if (doctor == null) return (false, "Doctor profile not found.");

        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");
        // A doctor may take a case whose nurse assessment is complete, and - so an emergency is never held up by the
        // nurse step - a Critical case at any pre-treatment stage or a case nobody picked up (TriageEscalationRules).
        if (!TriageEscalationRules.DoctorMayTake(triageCase.Status, triageCase.AssignedPriority, triageCase.ArrivedAt, DateTime.UtcNow))
            return (false, "This case is no longer available (already taken, closed, or still with the nurse for assessment).");

        var oldStatus = triageCase.Status;

        // Doctor takes the case before the nurse stage finished: close the open nurse assignment in the SAME save so the
        // case, the assignment and the nurse's availability stay consistent (the nurse's later submit is refused: status is no longer WithNurse).
        if (TriageEscalationRules.BypassesNurseStage(oldStatus))
        {
            await ReleaseActiveNurseAssignmentsAsync(
                caseId, "Doctor took over the case before nurse assessment finished (emergency escalation).");
            triageCase.AssignedNurseProfileId = null;
        }

        triageCase.Status                  = TriageCaseStatus.InTreatment;
        triageCase.AssignedDoctorProfileId = doctor.Id;
        triageCase.AttendedAt              = DateTime.UtcNow;
        triageCase.UpdatedAt               = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // RowVersion mismatch — another doctor took the case first
            _db.ChangeTracker.Clear();
            return (false, "This case was just taken by another doctor.");
        }

        // ── Raise TriageCaseStatusChanged AFTER commit ────────────────────────
        await _dispatcher.DispatchAsync(new TriageCaseStatusChangedEvent
        {
            CaseId          = caseId,
            CaseNumber      = triageCase.CaseNumber,
            PatientName     = triageCase.DisplayName,
            OldStatus       = oldStatus,
            NewStatus       = TriageCaseStatus.InTreatment,
            ChangedByUserId = doctorUserId,
            ChangedByName   = doctorName,
            DoctorName      = doctorName
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // CHANGE PRIORITY
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)>
        ChangePriorityAsync(int caseId, TriagePriority newPriority, string reason,
                            string changedByUserId, string changedByName)
    {
        if (!Enum.IsDefined(typeof(TriagePriority), newPriority))
            return (false, "Invalid priority.");
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "A reason is required to change priority.");

        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        // Cannot change priority on closed cases
        if (triageCase.Status is TriageCaseStatus.Completed
                              or TriageCaseStatus.LeftWithoutBeingSeen)
            return (false, "Cannot change priority on a closed case.");

        if (triageCase.Status == TriageCaseStatus.InTreatment)
        {
            var treating = await _db.DoctorProfiles.AnyAsync(d => d.UserId == changedByUserId && d.Id == triageCase.AssignedDoctorProfileId);
            if (!treating) return (false, "Only the doctor treating this case can change its priority.");
        }
        var oldPriority = triageCase.AssignedPriority;
        if (oldPriority == newPriority)
            return (false, "The new priority is the same as the current one.");

        triageCase.AssignedPriority      = newPriority;
        triageCase.IsOverridden           = newPriority != triageCase.SuggestedPriority;
        triageCase.PriorityOverrideReason = reason;
        triageCase.UpdatedAt              = DateTime.UtcNow;

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        // ── Raise TriagePriorityChanged AFTER commit ──────────────────────────
        await _dispatcher.DispatchAsync(new TriagePriorityChangedEvent
        {
            CaseId          = caseId,
            CaseNumber      = triageCase.CaseNumber,
            PatientName     = triageCase.DisplayName,
            OldPriority     = oldPriority,
            NewPriority     = newPriority,
            Reason          = reason,
            ChangedByUserId = changedByUserId,
            ChangedByName   = changedByName
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // CHANGE STATUS
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Valid status transitions:
    ///   Waiting → InTreatment, LeftWithoutBeingSeen
    ///   InTreatment → Completed, LeftWithoutBeingSeen
    ///   Completed → (terminal)
    ///   LeftWithoutBeingSeen → (terminal)
    /// </summary>
    public async Task<(bool Success, string? Error)>
        ChangeStatusAsync(int caseId, TriageCaseStatus newStatus,
                          string changedByUserId, string changedByName)
    {
        var triageCase = await _db.TriageCases
            .Include(c => c.AssignedDoctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        // Ownership: only the assigned doctor can change the status of an InTreatment case.
        // A Waiting case can be transitioned to LeftWithoutBeingSeen by any doctor/receptionist,
        // but InTreatment → Completed/LWBS requires the assigned doctor.
        if (triageCase.Status == TriageCaseStatus.InTreatment)
        {
            var doctor = await _db.DoctorProfiles
                .FirstOrDefaultAsync(d => d.UserId == changedByUserId);
            if (doctor == null || doctor.Id != triageCase.AssignedDoctorProfileId)
                return (false, "Only the assigned doctor can update the status of a case in treatment.");
        }

        if (newStatus == TriageCaseStatus.InTreatment)
            return (false, "Use 'Take case' to start treatment so the case is assigned to a doctor.");
        var oldStatus = triageCase.Status;
        var allowed = GetAllowedTriageTransitions(oldStatus);
        if (!allowed.Contains(newStatus))
            return (false, $"Transition from {oldStatus} to {newStatus} is not allowed.");

        // Closing a nurse-stage case as LeftWithoutBeingSeen: release the open
        // nurse assignment in the SAME save (the nurse's later submit is refused).
        if (newStatus == TriageCaseStatus.LeftWithoutBeingSeen
            && oldStatus is TriageCaseStatus.AwaitingNurse or TriageCaseStatus.WithNurse)
        {
            await ReleaseActiveNurseAssignmentsAsync(caseId, "Patient left without being seen.");
            triageCase.AssignedNurseProfileId = null;
        }

        triageCase.Status    = newStatus;
        triageCase.UpdatedAt = DateTime.UtcNow;

        if (newStatus is TriageCaseStatus.Completed or TriageCaseStatus.LeftWithoutBeingSeen)
            triageCase.ClosedAt = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        // ── Raise TriageCaseStatusChanged AFTER commit ────────────────────────
        await _dispatcher.DispatchAsync(new TriageCaseStatusChangedEvent
        {
            CaseId          = caseId,
            CaseNumber      = triageCase.CaseNumber,
            PatientName     = triageCase.DisplayName,
            OldStatus       = oldStatus,
            NewStatus       = newStatus,
            ChangedByUserId = changedByUserId,
            ChangedByName   = changedByName,
            DoctorName      = triageCase.AssignedDoctor?.User != null
                            ? $"Dr. {triageCase.AssignedDoctor.User.FullName}"
                            : null
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // OPTION A: VITAL READING, TREATMENT NOTES, REASSIGNMENT, PATIENT SEARCH
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Marks a case LeftWithoutBeingSeen. Reachable by RECEPTIONISTS for any
    /// pre-treatment stage (Waiting / AwaitingNurse / WithNurse / AwaitingDoctor)
    /// — patients walk out at any of those points — and by the assigned DOCTOR
    /// for a case in treatment. Open nurse assignments are released atomically
    /// with the status change, and the whole action is audited via
    /// TriageCaseStatusChangedEvent.
    /// </summary>
    public async Task<(bool Success, string? Error)>
        MarkLeftWithoutSeenAsync(int caseId, string changedByUserId, string changedByName, bool actorIsClinician)
    {
        var triageCase = await _db.TriageCases
            .Include(c => c.AssignedDoctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        if (triageCase.Status is TriageCaseStatus.Completed or TriageCaseStatus.LeftWithoutBeingSeen)
            return (false, "This case is already closed.");

        if (triageCase.Status == TriageCaseStatus.InTreatment)
        {
            if (!actorIsClinician)
                return (false, "Only a doctor can close a case that is in treatment.");
            var doctor = await _db.DoctorProfiles
                .FirstOrDefaultAsync(d => d.UserId == changedByUserId);
            if (doctor == null || doctor.Id != triageCase.AssignedDoctorProfileId)
                return (false, "Only the assigned doctor can update the status of a case in treatment.");
        }
        else if (triageCase.Status is not (TriageCaseStatus.Waiting
                                          or TriageCaseStatus.AwaitingNurse
                                          or TriageCaseStatus.WithNurse
                                          or TriageCaseStatus.AwaitingDoctor))
        {
            return (false,
                $"Cannot mark a case with status '{triageCase.Status}' as left without being seen.");
        }

        var oldStatus = triageCase.Status;

        if (oldStatus is TriageCaseStatus.AwaitingNurse or TriageCaseStatus.WithNurse)
        {
            await ReleaseActiveNurseAssignmentsAsync(caseId, "Patient left without being seen.");
            triageCase.AssignedNurseProfileId = null;
        }

        triageCase.Status    = TriageCaseStatus.LeftWithoutBeingSeen;
        triageCase.ClosedAt  = DateTime.UtcNow;
        triageCase.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        // ── Raise TriageCaseStatusChanged AFTER commit (audit trail) ─────────
        await _dispatcher.DispatchAsync(new TriageCaseStatusChangedEvent
        {
            CaseId          = caseId,
            CaseNumber      = triageCase.CaseNumber,
            PatientName     = triageCase.DisplayName,
            OldStatus       = oldStatus,
            NewStatus       = TriageCaseStatus.LeftWithoutBeingSeen,
            ChangedByUserId = changedByUserId,
            ChangedByName   = changedByName,
            DoctorName      = triageCase.AssignedDoctor?.User != null
                            ? $"Dr. {triageCase.AssignedDoctor.User.FullName}"
                            : null
        });

        return (true, null);
    }

    /// <summary>
    /// Releases every open (Assigned/Accepted/AssessmentInProgress) nurse
    /// assignment on a case and restores the freed nurse(s)' availability.
    /// Callers MUST set triageCase.AssignedNurseProfileId = null and save in the
    /// same SaveChanges so the case and the assignment stay consistent.
    /// </summary>
    private async Task ReleaseActiveNurseAssignmentsAsync(int caseId, string reason)
    {
        var open = await _db.NurseAssignments
            .Where(a => a.TriageCaseId == caseId
                     && (a.Status == NurseAssignmentStatus.Assigned
                      || a.Status == NurseAssignmentStatus.Accepted
                      || a.Status == NurseAssignmentStatus.AssessmentInProgress))
            .ToListAsync();

        foreach (var a in open)
        {
            a.Status        = NurseAssignmentStatus.Released;
            a.ReleasedAt    = DateTime.UtcNow;
            a.ReleaseReason = reason;

            var nurse = await _db.NurseProfiles.FirstOrDefaultAsync(n => n.Id == a.NurseProfileId);
            if (nurse == null) continue;

            var stillBusy = await _db.NurseAssignments.AnyAsync(x => x.NurseProfileId == nurse.Id
                && x.Id != a.Id
                && (x.Status == NurseAssignmentStatus.Assigned
                 || x.Status == NurseAssignmentStatus.Accepted
                 || x.Status == NurseAssignmentStatus.AssessmentInProgress));
            if (stillBusy) continue;

            var shiftEnd = await _db.NurseShifts
                .Where(sh => sh.NurseProfileId == nurse.Id
                          && sh.Status == NurseShiftStatus.Active
                          && sh.ActualEndTime == null)
                .Select(sh => (DateTime?)sh.ExpectedEndTime).FirstOrDefaultAsync();
            nurse.Availability = NurseAssignmentRules.AfterLastAssignmentEnds(
                nurse.Availability, NurseAssignmentRules.IsShiftCurrent(shiftEnd, DateTime.UtcNow));
            nurse.UpdatedAt = DateTime.UtcNow;
        }
    }

    public async Task<(bool Success, string? Error)> AddVitalReadingAsync(
        int caseId,
        decimal? temp, int? pulse, int? systolic, int? diastolic,
        int? respRate, int? spo2, string? observationNotes,
        string recordedByUserId, string recordedByName)
    {
        var triageCase = await _db.TriageCases
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        // Only allow new readings on active (non-terminal) cases
        if (triageCase.Status is TriageCaseStatus.Completed or TriageCaseStatus.LeftWithoutBeingSeen)
            return (false, "Cannot add a vital-sign reading to a closed case.");
        var vitalsErr = VitalSignValidator.Validate(temp, pulse, systolic, diastolic, respRate, spo2);
        if (vitalsErr != null) return (false, vitalsErr);
        if (temp == null && pulse == null && systolic == null && diastolic == null && respRate == null && spo2 == null)
            return (false, "Enter at least one vital sign.");
        if (observationNotes != null && observationNotes.Length > 4000)
            return (false, "Observation notes must be 4000 characters or fewer.");

        _db.TriageVitalReadings.Add(new TriageVitalReading
        {
            TriageCaseId             = caseId,
            TemperatureCelsius       = temp,
            PulseRate                = pulse,
            BloodPressureSystolic    = systolic,
            BloodPressureDiastolic   = diastolic,
            RespiratoryRate          = respRate,
            OxygenSaturation         = spo2,
            ObservationNotes         = observationNotes,
            RecordedAt               = DateTime.UtcNow,
            RecordedByUserId         = recordedByUserId,
            RecordedByName           = recordedByName
        });

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        // ── Audit: doctor vital readings leave a trail (event-driven) ────────
        await _dispatcher.DispatchAsync(new TriageVitalReadingRecordedEvent
        {
            CaseId           = caseId,
            CaseNumber       = triageCase.CaseNumber,
            PatientName      = triageCase.DisplayName,
            IsReassessment   = false,
            RecordedByUserId = recordedByUserId,
            RecordedByName   = recordedByName
        });

        return (true, null);
    }

    public async Task<IList<TriageVitalReading>> GetVitalHistoryAsync(int caseId)
    {
        return await _db.TriageVitalReadings
            .Where(v => v.TriageCaseId == caseId)
            .OrderBy(v => v.RecordedAt)
            .ToListAsync();
    }

    public async Task<(bool Success, string? Error)> SaveTreatmentNotesAsync(
        int caseId, string notes, string doctorUserId)
    {
        var triageCase = await _db.TriageCases
            .Include(c => c.AssignedDoctor)
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        // Only the assigned doctor may record treatment notes
        var doctor = await _db.DoctorProfiles
            .FirstOrDefaultAsync(d => d.UserId == doctorUserId);

        if (doctor == null || doctor.Id != triageCase.AssignedDoctorProfileId)
            return (false, "Only the assigned doctor may update treatment notes.");

        if (triageCase.Status != TriageCaseStatus.InTreatment)
            return (false, "Treatment notes can only be updated while the case is InTreatment.");
        if (notes.Length > 4000)
            return (false, "Treatment notes must be 4000 characters or fewer.");

        triageCase.TreatmentNotes = notes;
        triageCase.UpdatedAt = DateTime.UtcNow;
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> ReassignCaseAsync(
        int caseId, int newDoctorProfileId,
        string reason, string reassignedByUserId, string reassignedByName)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "A reason is required to reassign a case.");

        var triageCase = await _db.TriageCases
            .Include(c => c.AssignedDoctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return (false, "Triage case not found.");

        // Authorization: reassignment is a clinical hand-over, so only the currently assigned doctor may do it.
        // (Administrators are deliberately excluded: they hold no clinical responsibility.)
        {
            var doctor = await _db.DoctorProfiles
                .FirstOrDefaultAsync(d => d.UserId == reassignedByUserId);

            if (doctor == null || doctor.Id != triageCase.AssignedDoctorProfileId)
                return (false, "Only the assigned doctor may reassign this case.");
        }

        // Cannot reassign a terminal case
        if (triageCase.Status is TriageCaseStatus.Completed or TriageCaseStatus.LeftWithoutBeingSeen)
            return (false, "Cannot reassign a closed case.");
        if (triageCase.Status is not (TriageCaseStatus.InTreatment or TriageCaseStatus.AwaitingDoctor))
            return (false, "Only cases that have completed nurse assessment can be reassigned between doctors.");

        // Load the new doctor
        var newDoctor = await _db.DoctorProfiles
            .Include(d => d.User)
            .FirstOrDefaultAsync(d => d.Id == newDoctorProfileId && d.IsActive);

        if (newDoctor == null)
            return (false, "The selected doctor was not found or is not active.");

        if (newDoctor.Id == triageCase.AssignedDoctorProfileId)
            return (false, "The case is already assigned to this doctor.");

        // Capture previous doctor for event payload
        var fromDoctorUserId = triageCase.AssignedDoctor?.UserId;
        var fromDoctorName   = triageCase.AssignedDoctor?.User != null
            ? $"Dr. {triageCase.AssignedDoctor.User.FullName}"
            : null;

        triageCase.AssignedDoctorProfileId = newDoctor.Id;
        triageCase.Status                  = TriageCaseStatus.InTreatment; // ensure active
        triageCase.AttendedAt              ??= DateTime.UtcNow;
        triageCase.ReassignedReason        = reason;
        triageCase.ReassignedByUserId      = reassignedByUserId;
        triageCase.UpdatedAt               = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This case was modified by another user. Please refresh and try again.");
        }

        await _dispatcher.DispatchAsync(new TriageCaseReassignedEvent
        {
            CaseId             = caseId,
            CaseNumber         = triageCase.CaseNumber,
            PatientName        = triageCase.DisplayName,
            Reason             = reason,
            ReassignedByUserId = reassignedByUserId,
            ReassignedByName   = reassignedByName,
            FromDoctorUserId   = fromDoctorUserId,
            FromDoctorName     = fromDoctorName,
            ToDoctorUserId     = newDoctor.UserId,
            ToDoctorName       = $"Dr. {newDoctor.User.FullName}"
        });

        return (true, null);
    }

    public async Task<IList<PatientSearchResult>> SearchPatientsAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length < 2)
            return [];

        var q = query.Trim();

        return await _db.PatientProfiles
            .Include(p => p.User)
            .Where(p => (p.User.FirstName + " " + p.User.LastName).Contains(q)
                     || (p.User.Email != null && p.User.Email.Contains(q))
                     || (p.User.PhoneNumber != null && p.User.PhoneNumber.Contains(q)))
            .OrderBy(p => p.User.LastName).ThenBy(p => p.User.FirstName)
            .Take(10)
            .Select(p => new PatientSearchResult(
                p.Id,
                p.User.FirstName + " " + p.User.LastName,
                p.User.Email ?? "",
                p.BloodType,
                p.User.DateOfBirth,
                p.Allergies,
                p.ChronicConditions,
                p.User.PhoneNumber))
            .ToListAsync();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════════════

    private static string GenerateCaseNumber()
    {
        var ts  = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var rnd = Guid.NewGuid().ToString("N")[..6].ToUpper();
        return $"TRG-{ts}-{rnd}";
    }

    private static IEnumerable<TriageCaseStatus> GetAllowedTriageTransitions(TriageCaseStatus current)
        => current switch
        {
            // Pre-treatment stages can only be closed as LeftWithoutBeingSeen —
            // treatment starts via TakeCase (which assigns a doctor).
            TriageCaseStatus.Waiting       => [TriageCaseStatus.LeftWithoutBeingSeen],
            TriageCaseStatus.AwaitingNurse => [TriageCaseStatus.LeftWithoutBeingSeen],
            TriageCaseStatus.WithNurse      => [TriageCaseStatus.LeftWithoutBeingSeen],
            TriageCaseStatus.AwaitingDoctor => [TriageCaseStatus.LeftWithoutBeingSeen],
            TriageCaseStatus.InTreatment   => [TriageCaseStatus.Completed,
                                              TriageCaseStatus.LeftWithoutBeingSeen],
            _ => []  // Completed and LeftWithoutBeingSeen are terminal
        };

    private static bool IsCaseNumberUniqueViolation(DbUpdateException ex)
    {
        if (ex.InnerException is not SqlException sqlEx) return false;
        if (sqlEx.Number != 2601 && sqlEx.Number != 2627) return false;
        return sqlEx.Message.Contains("IX_TriageCases_CaseNumber",
                                      StringComparison.OrdinalIgnoreCase);
    }
}

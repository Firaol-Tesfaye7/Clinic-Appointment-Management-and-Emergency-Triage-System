namespace ClinicAppointmentSystem.Events;

// Make TriagePriority and TriageCaseStatus available without full qualification
using ClinicAppointmentSystem.Models;

// ═══════════════════════════════════════════════════════════════════════════════
// ALL DOMAIN EVENTS — one file for easy reference.
//
// Each event is an immutable record (init-only properties).
// They carry enough data so handlers don't need to re-query the database
// for the common case, but they include the entity Id so handlers can
// reload full detail if needed.
//
// TO ADD A NEW EVENT IN PHASE 4 OR 6:
//   1. Add a new record here implementing IDomainEvent.
//   2. Add handler classes in the Handlers/ folder.
//   3. Register the handler in the DI extension method (EventingExtensions.cs).
//   4. Call dispatcher.DispatchAsync(new YourEvent(...)) in the service.
//   Done — no changes to existing events or handlers.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Raised after a new appointment is successfully saved to the database.
/// Used for both a direct booking AND the new appointment created inside a reschedule.
/// </summary>
public record AppointmentBookedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId     { get; init; }
    public required string AppointmentNumber { get; init; }

    // Patient info
    public required string PatientUserId  { get; init; }
    public required string PatientName    { get; init; }

    // Doctor info
    public required string DoctorUserId   { get; init; }
    public required string DoctorName     { get; init; }

    /// <summary>
    /// The DoctorProfile.Id (not the user id). Used by the SignalR handler to push
    /// "slotTaken" to the per-doctor booking group (booking-doctor-{DoctorProfileId})
    /// so only booking pages viewing THIS doctor get the live slot-taken signal.
    /// </summary>
    public required int DoctorProfileId { get; init; }

    // Booking context
    public required string CreatedByUserId { get; init; }  // may be patient or receptionist
    public required string ServiceName    { get; init; }
    public required DateOnly AppointmentDate { get; init; }
    public required TimeOnly StartTime    { get; init; }

    /// <summary>
    /// Appointment end time = StartTime + service duration + schedule buffer.
    /// </summary>
    public required TimeOnly EndTime      { get; init; }

    /// <summary>
    /// True when this booking is the "new" half of a reschedule.
    /// Lets the notification handler say "Appointment Rescheduled" instead of "Appointment Booked".
    /// </summary>
    public bool IsReschedule { get; init; } = false;
}

/// <summary>
/// Raised after an appointment is cancelled and the slot is freed.
/// Used for a direct cancellation AND the old appointment inside a reschedule
/// (in that case Reason = "Rescheduled").
/// </summary>
public record AppointmentCancelledEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId       { get; init; }
    public required string AppointmentNumber { get; init; }

    public required string PatientUserId    { get; init; }
    public required string PatientName      { get; init; }

    public required string DoctorUserId     { get; init; }
    public required string DoctorName       { get; init; }

    /// <summary>
    /// The DoctorProfile.Id (not the user id). Used by the SignalR handler to push
    /// "slotFreed" to the per-doctor booking group (booking-doctor-{DoctorProfileId}).
    /// </summary>
    public required int DoctorProfileId { get; init; }

    public required string CancelledByUserId { get; init; }
    public required string? Reason          { get; init; }

    public required DateOnly AppointmentDate { get; init; }
    public required TimeOnly StartTime      { get; init; }

    /// <summary>
    /// End time of the freed slot. Carried so the booking-page JS can rebuild the
    /// option label ("HH:mm – HH:mm") and re-insert it in correct time order
    /// without an extra server round-trip.
    /// </summary>
    public required TimeOnly EndTime { get; init; }
}

/// <summary>
/// Raised when a doctor updates the appointment status
/// (Confirmed, CheckedIn, Completed, NoShow) or when the receptionist checks in.
/// </summary>
public record AppointmentStatusChangedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId       { get; init; }
    public required string AppointmentNumber { get; init; }

    public required string PatientUserId    { get; init; }
    public required string PatientName      { get; init; }

    public required string DoctorName       { get; init; }
    public required string ChangedByUserId  { get; init; }

    public required Models.AppointmentStatus OldStatus { get; init; }
    public required Models.AppointmentStatus NewStatus { get; init; }

    public required DateOnly AppointmentDate { get; init; }
    public required TimeOnly StartTime      { get; init; }
}

/// <summary>
/// Raised when a schedule is deleted while it still has active appointments.
/// Used by handlers to notify affected patients and flag their appointments.
/// </summary>
public record ScheduleChangedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int ScheduleId          { get; init; }
    public required string DoctorName       { get; init; }
    public required DateOnly ScheduleDate   { get; init; }
    public required string ChangedByUserId  { get; init; }
    public required string ChangeReason     { get; init; }

    /// <summary>
    /// The appointment ids that are affected (have active bookings on this schedule).
    /// Handlers iterate this list to notify each patient and flag each appointment.
    /// </summary>
    public required IReadOnlyList<int> AffectedAppointmentIds { get; init; }
}

/// <summary>
/// Raised immediately after a new patient account is created via self-registration
/// or receptionist registration.
/// </summary>
public record UserRegisteredEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required string UserId    { get; init; }
    public required string FullName  { get; init; }
    public required string Email     { get; init; }

    /// <summary>
    /// The user who triggered the registration. Null for self-registration
    /// (the patient created their own account). Set to the receptionist's id
    /// when a receptionist registers a patient — the audit handler uses this
    /// as the actor so the audit row attributes the action to the receptionist,
    /// not the new patient.
    /// </summary>
    public string? RegisteredByUserId { get; init; }

    /// <summary>
    /// True for self-registration (patient must verify email before login).
    /// False for receptionist/admin-created accounts (already confirmed).
    /// The NotificationHandler skips the welcome notification when this is true;
    /// the welcome is sent later by UserEmailConfirmedEvent after verification.
    /// </summary>
    public bool RequiresEmailConfirmation { get; init; } = false;
}

/// <summary>
/// Raised after a self-registered patient successfully verifies their email
/// address (enters the correct 6-digit code). The user's EmailConfirmed is set
/// to true and saved BEFORE this event is dispatched.
/// Handlers: audit (records the confirmation), notification (welcome), SignalR (live push).
/// </summary>
public record UserEmailConfirmedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required string UserId   { get; init; }
    public required string FullName { get; init; }
    public required string Email    { get; init; }
}

// ── PHASE 6: BACKGROUND SERVICE EVENTS ──────────────────────────────────────

/// <summary>
/// Raised by the background service when an appointment is within a reminder
/// window (24 h or 1 h) and no reminder has been sent yet for that window.
/// The ReminderWindowHours field tells handlers which window fired so they
/// can tailor the message ("tomorrow" vs "in 1 hour").
/// </summary>
public record AppointmentReminderDueEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId       { get; init; }
    public required string AppointmentNumber { get; init; }

    public required string PatientUserId    { get; init; }
    public required string PatientName      { get; init; }

    public required string DoctorUserId     { get; init; }
    public required string DoctorName       { get; init; }

    public required string ServiceName      { get; init; }

    public required DateOnly AppointmentDate { get; init; }
    public required TimeOnly StartTime      { get; init; }
    public required TimeOnly EndTime        { get; init; }

    /// <summary>
    /// Which reminder window fired (24 or 1).
    /// Handlers use this to produce "Your appointment is tomorrow" vs "in 1 hour".
    /// </summary>
    public required int ReminderWindowHours { get; init; }
}

/// <summary>
/// Raised by the background service when an appointment was not checked-in
/// before its end time + grace period elapsed.  The service has already set
/// Status = NoShow and saved before dispatching this event.
/// Actor = "System" (ChangedByUserId is null — background, no human actor).
/// </summary>
public record AppointmentMissedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId       { get; init; }
    public required string AppointmentNumber { get; init; }

    public required string PatientUserId    { get; init; }
    public required string PatientName      { get; init; }

    public required string DoctorUserId     { get; init; }
    public required string DoctorName       { get; init; }

    public required DateOnly AppointmentDate { get; init; }
    public required TimeOnly StartTime      { get; init; }
    public required TimeOnly EndTime        { get; init; }

    /// <summary>Null = background service (System actor). Never a human user id.</summary>
    public string? ChangedByUserId { get; init; } = null;
}

// ═══════════════════════════════════════════════════════════════════════════════
// PHASE 7: ADMIN ACTION EVENT
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Raised after an admin performs a management action (activate/deactivate user,
/// change role, create/edit doctor, department, service, etc.).
/// Only the audit handler is registered — no notifications or SignalR pushes.
/// Actor = the admin's UserId. Target = the entity affected.
/// </summary>
public record AdminActionPerformedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required string ActorUserId  { get; init; }
    public required string ActorName    { get; init; }

    /// <summary>Short action verb, e.g. "DeactivateUser", "ChangeRole", "CreateDoctor".</summary>
    public required string Action       { get; init; }

    /// <summary>Entity type, e.g. "ApplicationUser", "DoctorProfile", "Department".</summary>
    public required string EntityName   { get; init; }

    /// <summary>String form of the entity primary key.</summary>
    public required string EntityId     { get; init; }

    /// <summary>Human-readable description of what changed.</summary>
    public required string Description  { get; init; }
}

// ── PHASE 8: SCHEDULE APPROVAL EVENTS ─────────────────────────────────────────

/// <summary>
/// Raised after a doctor or receptionist submits a schedule request (Pending).
/// Notifies all admins so they can review and approve/decline.
/// </summary>
public record ScheduleRequestedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int    ScheduleId   { get; init; }
    public required int    DoctorProfileId { get; init; }
    public required string DoctorName   { get; init; }
    public required DateOnly ScheduleDate { get; init; }
    public required string RequestedByUserId { get; init; }
    public required string RequestedByName { get; init; }
}

/// <summary>
/// Raised after an admin approves a schedule request. Slots are generated
/// and the schedule is now bookable. Notifies the requesting doctor/receptionist.
/// </summary>
public record ScheduleApprovedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int    ScheduleId   { get; init; }
    public required string DoctorName   { get; init; }
    public required DateOnly ScheduleDate { get; init; }
    public required int    SlotCount    { get; init; }
    public required string ApprovedByUserId { get; init; }
    public required string ApprovedByName { get; init; }
    public required string RequestedByUserId { get; init; }
}

/// <summary>
/// Raised after an admin declines a schedule request. No slots are generated.
/// Notifies the requester with the decline reason.
/// </summary>
public record ScheduleDeclinedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int    ScheduleId   { get; init; }
    public required string DoctorName   { get; init; }
    public required DateOnly ScheduleDate { get; init; }
    public required string DeclineReason { get; init; }
    public required string DeclinedByUserId { get; init; }
    public required string DeclinedByName { get; init; }
    public required string RequestedByUserId { get; init; }
}

// ── OPTION A: TRIAGE REASSIGNMENT EVENT ──────────────────────────────────────

/// <summary>
/// Raised when an authorized staff member reassigns a triage case to a different
/// doctor. Notifies all staff. The previous and new doctor are both carried so
/// both receive targeted notifications.
/// </summary>
public record TriageCaseReassignedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int    CaseId             { get; init; }
    public required string CaseNumber         { get; init; }
    public required string PatientName        { get; init; }
    public required string Reason             { get; init; }
    public required string ReassignedByUserId { get; init; }
    public required string ReassignedByName   { get; init; }

    /// <summary>UserId of the doctor the case was taken FROM (may be null if unassigned).</summary>
    public string? FromDoctorUserId   { get; init; }
    public string? FromDoctorName     { get; init; }

    /// <summary>UserId of the doctor the case is being assigned TO.</summary>
    public required string ToDoctorUserId { get; init; }
    public required string ToDoctorName   { get; init; }
}

// ═══════════════════════════════════════════════════════════════════════════════
// PHASE 4 — TRIAGE EVENTS
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Raised after a triage case is submitted and saved to the database.
/// Notifies all doctors and receptionists. Critical cases get urgent wording.
/// </summary>
public record TriageCaseSubmittedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }       // display name (registered or walk-in)
    public required TriagePriority AssignedPriority { get; init; }
    public required string ChiefComplaint { get; init; }
    public required string SubmittedByUserId { get; init; }
    public required string SubmittedByName { get; init; }
    public bool IsCritical => AssignedPriority == TriagePriority.Critical;
}

/// <summary>
/// Raised when staff changes the priority of a triage case (with a reason).
/// Notifies all doctors and receptionists.
/// </summary>
public record TriagePriorityChangedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }
    public required TriagePriority OldPriority { get; init; }
    public required TriagePriority NewPriority { get; init; }
    public required string Reason { get; init; }
    public required string ChangedByUserId { get; init; }
    public required string ChangedByName { get; init; }
}

/// <summary>
/// Raised when a triage case status changes (taken, completed, left).
/// Notifies the assigned doctor and receptionists where relevant.
/// </summary>
public record TriageCaseStatusChangedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }
    public required TriageCaseStatus OldStatus { get; init; }
    public required TriageCaseStatus NewStatus { get; init; }
    public required string ChangedByUserId { get; init; }
    public required string ChangedByName { get; init; }
    public string? DoctorName { get; init; }  // assigned doctor, if any
}

// ═══════════════════════════════════════════════════════════════════════════════
// APPOINTMENT APPROVAL EVENTS
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Raised when a receptionist approves (confirms) a pending appointment request.
/// Notifies the patient and the assigned doctor.
/// </summary>
/// <summary>
/// Raised whenever a clinical vital-sign reading is recorded OUTSIDE an already-audited
/// flow: the doctor's AddVitalReading and nurse/doctor reassessments. The nurse's
/// full assessment is audited via NurseAssessmentCompletedEvent instead.
/// Handlers: audit only (clinical data was written — accountability trail).
/// </summary>
public record TriageVitalReadingRecordedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }
    public required bool IsReassessment { get; init; }
    public required string RecordedByUserId { get; init; }
    public required string RecordedByName { get; init; }
}

/// <summary>
/// Raised by the assessment-timeout background service when a non-critical case
/// has been WithNurse for longer than the assessment window. The case is returned
/// to AwaitingNurse (reassignment pool) and the receptionist must reassign it.
/// Critical cases NEVER time out this way — doctors can always take them over.
/// </summary>
public record NurseAssessmentTimedOutEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }
    public required int NurseProfileId { get; init; }
    public required string NurseUserId { get; init; }
    public required string NurseName { get; init; }
    public required TriagePriority AssignedPriority { get; init; }
    /// <summary>UTC time the nurse accepted the assignment.</summary>
    public required DateTime NurseAcceptedAt { get; init; }
}

/// <summary>
/// Notifies the patient and the assigned doctor.
/// </summary>
public record AppointmentApprovedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId { get; init; }
    public required string AppointmentNumber { get; init; }

    public required string PatientUserId { get; init; }
    public required string PatientName { get; init; }

    public required string DoctorUserId { get; init; }
    public required string DoctorName { get; init; }

    public required string ApprovedByUserId { get; init; }
    public required string ApprovedByName { get; init; }

    public required DateOnly AppointmentDate { get; init; }
    public required TimeOnly StartTime { get; init; }
    public decimal? ConsultationFee { get; init; }
}

/// <summary>
/// Raised when a receptionist rejects a pending appointment request.
/// Notifies the patient with the rejection reason.
/// </summary>
public record AppointmentRejectedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId { get; init; }
    public required string AppointmentNumber { get; init; }

    public required string PatientUserId { get; init; }
    public required string PatientName { get; init; }

    public required string DoctorName { get; init; }
    public required string RejectedByUserId { get; init; }
    public required string RejectedByName { get; init; }
    public required string Reason { get; init; }

    public required DateOnly AppointmentDate { get; init; }
    public required TimeOnly StartTime { get; init; }
}

/// <summary>
/// Raised when a receptionist records a payment for a checked-in appointment.
/// </summary>
public record AppointmentPaymentRecordedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int AppointmentId { get; init; }
    public required string AppointmentNumber { get; init; }
    public required string PatientUserId { get; init; }
    public required string PatientName { get; init; }
    public required decimal AmountPaid { get; init; }
    public required string RecordedByUserId { get; init; }
}

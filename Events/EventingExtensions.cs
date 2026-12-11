using ClinicAppointmentSystem.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicAppointmentSystem.Events;

/// <summary>
/// Extension method that registers the EventDispatcher and all handlers in DI.
///
/// HOW THE REGISTRATION WORKS:
///   Each handler is registered against the interface IEventHandler&lt;TEvent&gt;.
///   The dispatcher resolves IEnumerable&lt;IEventHandler&lt;TEvent&gt;&gt; from the container,
///   which returns ALL handlers for that event type in registration order.
///   Adding a new handler for Phase 4 (triage) only requires one new line here.
///
/// WHY NOT AUTO-SCAN WITH REFLECTION?
///   Auto-scanning (scanning all types in the assembly for IEventHandler<T>) is possible
///   but adds complexity and can include test or stub classes by accident.
///   Explicit registration is easy to read, easy to debug, and easy to explain
///   to an instructor. Every handler is visible in one place.
///
/// HANDLER EXECUTION ORDER within one event type = top-to-bottom registration order:
///   1. AuditLog  — writes the permanent record first
///   2. Notification — informs users
///   3. Flag (for ScheduleChanged) — marks appointments for staff
/// </summary>
public static class EventingExtensions
{
    public static IServiceCollection AddDomainEventing(this IServiceCollection services)
    {
        // ── Event dispatcher ───────────────────────────────────────────────────
        services.AddScoped<IEventDispatcher, EventDispatcher>();

        // ── AppointmentBooked handlers (run in this order) ────────────────────
        services.AddScoped<IEventHandler<AppointmentBookedEvent>,
            AuditLogHandler_AppointmentBooked>();
        services.AddScoped<IEventHandler<AppointmentBookedEvent>,
            NotificationHandler_AppointmentBooked>();
        services.AddScoped<IEventHandler<AppointmentBookedEvent>,
            SignalRHandler_AppointmentBooked>();

        // ── AppointmentCancelled handlers ─────────────────────────────────────
        services.AddScoped<IEventHandler<AppointmentCancelledEvent>,
            AuditLogHandler_AppointmentCancelled>();
        services.AddScoped<IEventHandler<AppointmentCancelledEvent>,
            NotificationHandler_AppointmentCancelled>();
        services.AddScoped<IEventHandler<AppointmentCancelledEvent>,
            SignalRHandler_AppointmentCancelled>();

        // ── AppointmentStatusChanged handlers ─────────────────────────────────
        services.AddScoped<IEventHandler<AppointmentStatusChangedEvent>,
            AuditLogHandler_AppointmentStatusChanged>();
        services.AddScoped<IEventHandler<AppointmentStatusChangedEvent>,
            NotificationHandler_AppointmentStatusChanged>();
        services.AddScoped<IEventHandler<AppointmentStatusChangedEvent>,
            SignalRHandler_AppointmentStatusChanged>();

        // ── ScheduleChanged handlers ──────────────────────────────────────────
        services.AddScoped<IEventHandler<ScheduleChangedEvent>,
            AuditLogHandler_ScheduleChanged>();
        services.AddScoped<IEventHandler<ScheduleChangedEvent>,
            NotificationHandler_ScheduleChanged>();
        services.AddScoped<IEventHandler<ScheduleChangedEvent>,
            ScheduleChangedFlagHandler>();
        services.AddScoped<IEventHandler<ScheduleChangedEvent>,
            SignalRHandler_ScheduleNotifications>();

        // ── UserRegistered handlers ───────────────────────────────────────────
        services.AddScoped<IEventHandler<UserRegisteredEvent>,
            AuditLogHandler_UserRegistered>();
        services.AddScoped<IEventHandler<UserRegisteredEvent>,
            NotificationHandler_UserRegistered>();
        services.AddScoped<IEventHandler<UserRegisteredEvent>,
            SignalRHandler_UserRegistered>();
        // Phase 8: email verification code sender (runs after the above)
        services.AddScoped<IEventHandler<UserRegisteredEvent>,
            EmailVerificationHandler>();

        // ── PHASE 8: UserEmailConfirmed ──────────────────────────────────────
        services.AddScoped<IEventHandler<UserEmailConfirmedEvent>,
            AuditLogHandler_UserEmailConfirmed>();
        services.AddScoped<IEventHandler<UserEmailConfirmedEvent>,
            NotificationHandler_UserEmailConfirmed>();
        services.AddScoped<IEventHandler<UserEmailConfirmedEvent>,
            SignalRHandler_UserEmailConfirmed>();

        // ── PHASE 4: Triage event handlers (run in this order: audit first, then notification) ──

        // TriageCaseSubmitted
        services.AddScoped<IEventHandler<TriageCaseSubmittedEvent>,
            AuditLogHandler_TriageCaseSubmitted>();
        services.AddScoped<IEventHandler<TriageCaseSubmittedEvent>,
            NotificationHandler_TriageCaseSubmitted>();
        services.AddScoped<IEventHandler<TriageCaseSubmittedEvent>,
            SignalRHandler_TriageCaseSubmitted>();
        // Per-user notification push (runs after the group push)
        services.AddScoped<IEventHandler<TriageCaseSubmittedEvent>,
            SignalRHandler_TriageNotifications>();

        // TriageVitalReadingRecorded (doctor readings + reassessments): audit only
        services.AddScoped<IEventHandler<TriageVitalReadingRecordedEvent>,
            AuditLogHandler_TriageVitalReadingRecorded>();

        // NurseAssessmentTimedOut (stalled assessment returned to the pool):
        // audit → notification → SignalR
        services.AddScoped<IEventHandler<NurseAssessmentTimedOutEvent>,
            AuditLogHandler_NurseAssessmentTimedOut>();
        services.AddScoped<IEventHandler<NurseAssessmentTimedOutEvent>,
            NotificationHandler_NurseAssessmentTimedOut>();
        services.AddScoped<IEventHandler<NurseAssessmentTimedOutEvent>,
            SignalRHandler_NurseAssessmentTimedOut>();

        // TriagePriorityChanged
        services.AddScoped<IEventHandler<TriagePriorityChangedEvent>,
            AuditLogHandler_TriagePriorityChanged>();
        services.AddScoped<IEventHandler<TriagePriorityChangedEvent>,
            NotificationHandler_TriagePriorityChanged>();
        services.AddScoped<IEventHandler<TriagePriorityChangedEvent>,
            SignalRHandler_TriagePriorityChanged>();

        // TriageCaseStatusChanged
        services.AddScoped<IEventHandler<TriageCaseStatusChangedEvent>,
            AuditLogHandler_TriageCaseStatusChanged>();
        services.AddScoped<IEventHandler<TriageCaseStatusChangedEvent>,
            NotificationHandler_TriageCaseStatusChanged>();
        services.AddScoped<IEventHandler<TriageCaseStatusChangedEvent>,
            SignalRHandler_TriageCaseStatusChanged>();

        // ── Option A: Triage reassignment ─────────────────────────────────────
        services.AddScoped<IEventHandler<TriageCaseReassignedEvent>,
            AuditLogHandler_TriageCaseReassigned>();
        services.AddScoped<IEventHandler<TriageCaseReassignedEvent>,
            NotificationHandler_TriageCaseReassigned>();
        services.AddScoped<IEventHandler<TriageCaseReassignedEvent>,
            SignalRHandler_TriageCaseReassigned>();

        // ── Appointment approval workflow ─────────────────────────────────────

        // AppointmentApproved: audit → notification → SignalR
        services.AddScoped<IEventHandler<AppointmentApprovedEvent>,
            AuditLogHandler_AppointmentApproved>();
        services.AddScoped<IEventHandler<AppointmentApprovedEvent>,
            NotificationHandler_AppointmentApproved>();
        services.AddScoped<IEventHandler<AppointmentApprovedEvent>,
            SignalRHandler_AppointmentApproved>();

        // AppointmentRejected: audit → notification → SignalR
        services.AddScoped<IEventHandler<AppointmentRejectedEvent>,
            AuditLogHandler_AppointmentRejected>();
        services.AddScoped<IEventHandler<AppointmentRejectedEvent>,
            NotificationHandler_AppointmentRejected>();
        services.AddScoped<IEventHandler<AppointmentRejectedEvent>,
            SignalRHandler_AppointmentRejected>();

        // AppointmentPaymentRecorded: audit only
        services.AddScoped<IEventHandler<AppointmentPaymentRecordedEvent>,
            AuditLogHandler_AppointmentPaymentRecorded>();

        // ── Triage Nurse workflow events ──────────────────────────────────────

        // NurseAssigned: audit → notification → SignalR
        services.AddScoped<IEventHandler<NurseAssignedEvent>,
            AuditLogHandler_NurseAssigned>();
        services.AddScoped<IEventHandler<NurseAssignedEvent>,
            NotificationHandler_NurseAssigned>();
        services.AddScoped<IEventHandler<NurseAssignedEvent>,
            SignalRHandler_NurseAssigned>();

        // NurseAccepted: audit → notification → SignalR
        services.AddScoped<IEventHandler<NurseAcceptedEvent>,
            AuditLogHandler_NurseAccepted>();
        services.AddScoped<IEventHandler<NurseAcceptedEvent>,
            NotificationHandler_NurseAccepted>();
        services.AddScoped<IEventHandler<NurseAcceptedEvent>,
            SignalRHandler_NurseAccepted>();

        // NurseAvailabilityChanged: audit → SignalR (no notification row needed)
        services.AddScoped<IEventHandler<NurseAvailabilityChangedEvent>,
            AuditLogHandler_NurseAvailabilityChanged>();
        services.AddScoped<IEventHandler<NurseAvailabilityChangedEvent>,
            SignalRHandler_NurseAvailabilityChanged>();

        // NurseAssessmentCompleted: audit → notification → SignalR
        services.AddScoped<IEventHandler<NurseAssessmentCompletedEvent>,
            AuditLogHandler_NurseAssessmentCompleted>();
        services.AddScoped<IEventHandler<NurseAssessmentCompletedEvent>,
            NotificationHandler_NurseAssessmentCompleted>();
        services.AddScoped<IEventHandler<NurseAssessmentCompletedEvent>,
            SignalRHandler_NurseAssessmentCompleted>();

        // NurseAssignmentReassigned: audit → notification (from-nurse) → SignalR
        services.AddScoped<IEventHandler<NurseAssignmentReassignedEvent>,
            AuditLogHandler_NurseAssignmentReassigned>();
        services.AddScoped<IEventHandler<NurseAssignmentReassignedEvent>,
            NotificationHandler_NurseAssignmentReassigned>();
        services.AddScoped<IEventHandler<NurseAssignmentReassignedEvent>,
            SignalRHandler_NurseAssignmentReassigned>();

        // ── Shift events ───────────────────────────────────────────────────────

        // NurseShiftStarted: audit → SignalR
        services.AddScoped<IEventHandler<NurseShiftStartedEvent>,
            AuditLogHandler_NurseShiftStarted>();
        services.AddScoped<IEventHandler<NurseShiftStartedEvent>,
            SignalRHandler_NurseShiftStarted>();

        // NurseShiftEnded: audit → notification → SignalR
        services.AddScoped<IEventHandler<NurseShiftEndedEvent>,
            AuditLogHandler_NurseShiftEnded>();
        services.AddScoped<IEventHandler<NurseShiftEndedEvent>,
            NotificationHandler_NurseShiftEnded>();
        services.AddScoped<IEventHandler<NurseShiftEndedEvent>,
            SignalRHandler_NurseShiftEnded>();

        // ── PHASE 6: Reminder and NoShow event handlers ───────────────────────

        // AppointmentReminderDue: audit → notification → SignalR live push
        services.AddScoped<IEventHandler<AppointmentReminderDueEvent>,
            AuditLogHandler_AppointmentReminderDue>();
        services.AddScoped<IEventHandler<AppointmentReminderDueEvent>,
            NotificationHandler_AppointmentReminderDue>();
        services.AddScoped<IEventHandler<AppointmentReminderDueEvent>,
            SignalRHandler_AppointmentReminderDue>();

        // ── AppointmentMissed: audit → notification (patient + doctor) → SignalR live push
        services.AddScoped<IEventHandler<AppointmentMissedEvent>,
            AuditLogHandler_AppointmentMissed>();
        services.AddScoped<IEventHandler<AppointmentMissedEvent>,
            NotificationHandler_AppointmentMissed>();
        services.AddScoped<IEventHandler<AppointmentMissedEvent>,
            SignalRHandler_AppointmentMissed>();

        // ── PHASE 7: Admin action — audit only ───────────────────────────────
        services.AddScoped<IEventHandler<AdminActionPerformedEvent>,
            AuditLogHandler_AdminAction>();

        // ── PHASE 8: Schedule approval events ────────────────────────────────

        // ScheduleRequested: audit → notification (all admins) → SignalR (admins)
        services.AddScoped<IEventHandler<ScheduleRequestedEvent>,
            AuditLogHandler_ScheduleRequested>();
        services.AddScoped<IEventHandler<ScheduleRequestedEvent>,
            NotificationHandler_ScheduleRequested>();
        services.AddScoped<IEventHandler<ScheduleRequestedEvent>,
            SignalRHandler_ScheduleRequested>();

        // ScheduleApproved: audit → notification (requester) → SignalR (requester)
        services.AddScoped<IEventHandler<ScheduleApprovedEvent>,
            AuditLogHandler_ScheduleApproved>();
        services.AddScoped<IEventHandler<ScheduleApprovedEvent>,
            NotificationHandler_ScheduleApproved>();
        services.AddScoped<IEventHandler<ScheduleApprovedEvent>,
            SignalRHandler_ScheduleApproved>();

        // ScheduleDeclined: audit → notification (requester with reason) → SignalR
        services.AddScoped<IEventHandler<ScheduleDeclinedEvent>,
            AuditLogHandler_ScheduleDeclined>();
        services.AddScoped<IEventHandler<ScheduleDeclinedEvent>,
            NotificationHandler_ScheduleDeclined>();
        services.AddScoped<IEventHandler<ScheduleDeclinedEvent>,
            SignalRHandler_ScheduleDeclined>();

        return services;
    }
}

using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Appointments;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// All appointment lifecycle operations live here.
/// Controllers stay thin — they only validate input and call this service.
/// </summary>
public interface IAppointmentService
{
    // ── Queries ───────────────────────────────────────────────────────────────

    /// <summary>All appointments for a specific patient (their own list).</summary>
    Task<IList<AppointmentListItemViewModel>> GetPatientAppointmentsAsync(string userId);

    /// <summary>All appointments for a specific doctor.</summary>
    Task<IList<AppointmentListItemViewModel>> GetDoctorAppointmentsAsync(int doctorProfileId);

    /// <summary>
    /// Daily schedule for a doctor on a given date (receptionist / doctor dashboard).
    /// </summary>
    Task<IList<AppointmentListItemViewModel>> GetDailyScheduleAsync(int doctorProfileId, DateOnly date);

    /// <summary>All upcoming appointments (for admin view).</summary>
    Task<IList<AppointmentListItemViewModel>> GetAllUpcomingAsync();

    /// <summary>Loads one appointment with all details.</summary>
    Task<AppointmentDetailsViewModel?> GetDetailsAsync(int appointmentId);

    // ── Commands ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Books an appointment.  Handles the 3-layer double-booking protection.
    /// Returns (success, friendlyErrorMessage, appointmentId).
    /// </summary>
    Task<(bool Success, string? Error, int AppointmentId)>
        BookAsync(BookAppointmentViewModel vm, string createdByUserId, bool bookedByStaff = false);

    /// <summary>
    /// Cancels an appointment.  Verifies ownership (patient may only cancel their own).
    /// Returns (success, errorMessage).
    /// </summary>
    Task<(bool Success, string? Error)>
        CancelAsync(int appointmentId, string requestingUserId, string? reason, bool isStaff);

    /// <summary>
    /// Reschedule = cancel the old appointment + book a new one in one transaction.
    /// The new start time is provided as a <see cref="TimeOnly"/> within the
    /// doctor's schedule for the same date.
    /// Returns (success, errorMessage, new appointmentId).
    /// </summary>
    Task<(bool Success, string? Error, int NewAppointmentId)>
        RescheduleAsync(int oldAppointmentId, TimeOnly newStartTime, string requestingUserId, DateOnly? requestedDate = null);

    /// <summary>
    /// Doctor updates appointment status and/or adds visit notes.
    /// Enforces the valid transition table.
    /// Returns (success, errorMessage).
    /// </summary>
    Task<(bool Success, string? Error)>
        UpdateStatusAsync(int appointmentId, AppointmentStatus newStatus,
                          string? doctorNotes, string doctorUserId);

    /// <summary>
    /// Receptionist checks in a patient (Confirmed → CheckedIn).
    /// Returns (success, errorMessage).
    /// </summary>
    Task<(bool Success, string? Error)>
        CheckInAsync(int appointmentId, string? receptionistNotes, string receptionistUserId);

    // ── Approval workflow ─────────────────────────────────────────────────────

    /// <summary>
    /// Returns all pending appointment requests awaiting receptionist review.
    /// </summary>
    Task<IList<AppointmentListItemViewModel>> GetPendingRequestsAsync();

    /// <summary>
    /// Returns all appointments needing receptionist action:
    /// Pending approval AND payments pending verification — combined in one list.
    /// </summary>
    Task<IList<AppointmentListItemViewModel>> GetAllPendingActionsAsync();

    /// <summary>
    /// Receptionist approves a pending appointment: Pending → Confirmed.
    /// For Cash: requires deposit to be recorded first (IsDepositPaid = true).
    /// For Online: requires successful payment verification first.
    /// Locks in the consultation fee at approval time.
    /// Returns (success, errorMessage).
    /// </summary>
    Task<(bool Success, string? Error)>
        ApproveAsync(int appointmentId, decimal consultationFee,
                     string receptionistUserId, string receptionistName);

    /// <summary>
    /// Receptionist rejects a pending appointment: Pending → Rejected.
    /// Requires a rejection reason.
    /// Returns (success, errorMessage).
    /// </summary>
    Task<(bool Success, string? Error)>
        RejectAsync(int appointmentId, string reason,
                    string receptionistUserId, string receptionistName);

    // ── Payment ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns the applicable consultation fee for a doctor + appointment type + payment method.
    /// Falls back to same doctor/type without payment method, then department default.
    /// Returns null when no fee is configured.
    /// </summary>
    Task<decimal?> GetConsultationFeeAsync(int doctorProfileId, AppointmentType appointmentType,
        AppointmentPaymentMethod paymentMethod = AppointmentPaymentMethod.Cash);

    /// <summary>
    /// Creates or retrieves the payment record for an appointment.
    /// Called when a patient submits booking with a payment method.
    /// Calculates deposit (20% cash / 100% online) server-side.
    /// Returns (success, error, paymentId).
    /// </summary>
    Task<(bool Success, string? Error, int PaymentId)>
        InitiatePaymentAsync(int appointmentId, AppointmentPaymentMethod method,
                             int? bankAccountId, string recordedByUserId);

    /// <summary>
    /// Records cash deposit payment (20%). Receptionist action.
    /// Sets IsDepositPaid = true. Does NOT confirm appointment automatically.
    /// Returns (success, error).
    /// </summary>
    Task<(bool Success, string? Error)>
        RecordCashDepositAsync(int appointmentId, decimal amountPaid,
                               string receptionistUserId, string? notes);

    /// <summary>
    /// Records remaining cash balance (80%) when patient arrives.
    /// Returns (success, error).
    /// </summary>
    Task<(bool Success, string? Error)>
        RecordRemainingPaymentAsync(int appointmentId, decimal amountPaid,
                                    string receptionistUserId, string? notes);

    /// <summary>
    /// Patient submits online payment evidence (transaction reference + optional screenshot).
    /// Sets Status = PendingVerification.
    /// Returns (success, error).
    /// </summary>
    Task<(bool Success, string? Error)>
        SubmitOnlinePaymentEvidenceAsync(int appointmentId, string transactionReference,
                                         string? evidenceFilePath, string? evidenceFileName,
                                         string patientUserId);

    /// <summary>
    /// Receptionist verifies an online payment — accepts or rejects.
    /// On accept: Status → Paid, AmountPaid = TotalFee.
    /// On reject: Status → Rejected, appointment remains Pending.
    /// Returns (success, error).
    /// </summary>
    Task<(bool Success, string? Error)>
        VerifyOnlinePaymentAsync(int appointmentId, bool approved,
                                  decimal? amountReceived, string? verificationNotes,
                                  string receptionistUserId, string receptionistName);

    /// <summary>Returns the payment record for an appointment, or null if none.</summary>
    Task<AppointmentPayment?> GetPaymentAsync(int appointmentId);

    /// <summary>Returns all appointments with online payments awaiting verification.</summary>
    Task<IList<AppointmentListItemViewModel>> GetPendingVerificationsAsync();

    // ── Early slot-release workflow ───────────────────────────────────────────

    /// <summary>All early-release requests (pending first) for the receptionist review screen.</summary>
    Task<IList<EarlyReleaseListItemViewModel>> GetEarlyReleaseRequestsAsync();

    /// <summary>True when a Pending early-release request exists for the appointment.</summary>
    Task<bool> HasPendingEarlyReleaseAsync(int appointmentId);

    /// <summary>
    /// Receptionist approves a pending release request. The appointment's EndTime
    /// is truncated to the requested release point, making the unused portion
    /// bookable. Records who approved and when.
    /// </summary>
    Task<(bool Success, string? Error)>
        ApproveEarlyReleaseAsync(int requestId, string receptionistUserId, string receptionistName);

    /// <summary>
    /// Receptionist rejects a pending release request. The appointment keeps its
    /// original full interval. Records who rejected, when and why.
    /// </summary>
    Task<(bool Success, string? Error)>
        RejectEarlyReleaseAsync(int requestId, string reason,
                                string receptionistUserId, string receptionistName);

    /// <summary>Returns all active bank accounts (for patient view).</summary>
    Task<IList<BankAccount>> GetActiveBankAccountsAsync();
}

using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Appointments;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.IO;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Appointment lifecycle service.
/// RULE: services only modify the database and raise events.
///       Side effects (notifications, audit, flags) live in handlers.
/// </summary>
public class AppointmentService : IAppointmentService
{
    /// <summary>
    /// Patients cannot reschedule or cancel when this many hours (or fewer)
    /// remain before the appointment's scheduled start time. EXACTLY 3 hours
    /// remaining is also blocked (the comparison is &lt;=). Staff (receptionist
    /// and admin) are exempt — they use the isStaff flag on CancelAsync and
    /// have their own workflows.
    /// </summary>
    public const int PatientChangeCutoffHours = 3;

    /// <summary>Shared message for the patient-facing 3-hour lock.</summary>
    public const string PatientChangeCutoffMessage =
        "Changes are no longer permitted because this appointment is within the " +
        "3-hour window before its start time. Please contact the clinic or the " +
        "reception desk if you need assistance.";

    private readonly ApplicationDbContext _db;
    private readonly IEventDispatcher _dispatcher;
    private readonly IClockService _clock;
    private readonly ILogger<AppointmentService> _logger;
    private readonly IPaymentEvidenceStorage _evidence;

    public AppointmentService(
        ApplicationDbContext db,
        IEventDispatcher dispatcher,
        IClockService clock,
        ILogger<AppointmentService> logger,
        IPaymentEvidenceStorage evidence)
    {
        _evidence   = evidence;
        _db         = db;
        _dispatcher = dispatcher;
        _clock      = clock;
        _logger     = logger;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // QUERIES
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<IList<AppointmentListItemViewModel>> GetPatientAppointmentsAsync(string userId)
    {
        var profile = await _db.PatientProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile == null) return [];
        return await BuildListQuery(_db.Appointments.Where(a => a.PatientProfileId == profile.Id));
    }

    public async Task<IList<AppointmentListItemViewModel>> GetDoctorAppointmentsAsync(int doctorProfileId)
        // Doctors only see confirmed+ appointments — never Pending or Rejected.
        => await BuildListQuery(_db.Appointments.Where(a =>
            a.DoctorProfileId == doctorProfileId
            && a.Status != AppointmentStatus.Pending
            && a.Status != AppointmentStatus.Rejected));

    public async Task<IList<AppointmentListItemViewModel>> GetDailyScheduleAsync(
        int doctorProfileId, DateOnly date)
        => await BuildListQuery(_db.Appointments.Where(a =>
            a.DoctorProfileId == doctorProfileId &&
            a.DoctorSchedule.ScheduleDate == date));

    public async Task<IList<AppointmentListItemViewModel>> GetAllUpcomingAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return await BuildListQuery(_db.Appointments.Where(a =>
            a.DoctorSchedule.ScheduleDate >= today &&
            a.Status != AppointmentStatus.Cancelled &&
            a.Status != AppointmentStatus.NoShow));
    }

    public async Task<AppointmentDetailsViewModel?> GetDetailsAsync(int appointmentId)
    {
        var a = await _db.Appointments
            .Include(x => x.Patient).ThenInclude(p => p.User)
            .Include(x => x.Doctor).ThenInclude(d => d.User)
            .Include(x => x.DoctorSchedule)
            .Include(x => x.MedicalService)
            .FirstOrDefaultAsync(x => x.Id == appointmentId);

        if (a == null) return null;

        var payment = await _db.AppointmentPayments
            .Where(p => p.AppointmentId == appointmentId)
            .OrderByDescending(p => p.RecordedAt)
            .FirstOrDefaultAsync();

        return new AppointmentDetailsViewModel
        {
            Id                 = a.Id,
            AppointmentNumber  = a.AppointmentNumber,
            Status             = a.Status,
            PatientName        = a.Patient.User.FullName,
            PatientEmail       = a.Patient.User.Email ?? "",
            PatientUserId      = a.Patient.UserId,
            DoctorName         = $"Dr. {a.Doctor.User.FullName}",
            ServiceName        = a.MedicalService.Name,
            Date               = a.DoctorSchedule.ScheduleDate,
            StartTime          = a.StartTime,
            EndTime            = a.EndTime,
            ReasonForVisit     = a.ReasonForVisit ?? "",
            AppointmentType   = a.AppointmentType,
            Symptoms          = a.Symptoms,
            DurationOfSymptoms = a.DurationOfSymptoms,
            PreviousVisit    = a.PreviousVisit,
            MedicalConditions = a.MedicalConditions,
            CurrentMedications = a.CurrentMedications,
            AllergyNotes      = a.AllergyNotes,
            AdditionalNotes   = a.AdditionalNotes,
            DoctorNotes        = a.DoctorNotes,
            ReceptionistNotes  = a.ReceptionistNotes,
            CancellationReason = a.CancellationReason,
            RejectionReason   = a.RejectionReason,
            ConsultationFee   = a.ConsultationFee,
            ReviewedByUserId   = a.ReviewedByUserId,
            ReviewedAt         = a.ReviewedAt,
            CheckedInAt        = a.CheckedInAt,
            CreatedAt          = a.CreatedAt,
            NeedsAttention     = a.NeedsAttention,
            ScheduleChangeNote = a.ScheduleChangeNote,
            Payment            = payment,
            SelectedPaymentMethod = a.SelectedPaymentMethod,
            WithinChangeCutoff =
                a.DoctorSchedule.ScheduleDate.ToDateTime(a.StartTime) - _clock.ClinicNow()
                <= TimeSpan.FromHours(PatientChangeCutoffHours)
        };
    }

    // ══════════════════════════════════════════════════════════════════════════
    // BOOK
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error, int AppointmentId)>
        BookAsync(BookAppointmentViewModel vm, string createdByUserId, bool bookedByStaff = false)
    {
        // ── Resolve patient ───────────────────────────────────────────────────
        PatientProfile? patient;
        if (bookedByStaff && !string.IsNullOrEmpty(vm.PatientUserId))
            patient = await _db.PatientProfiles
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == vm.PatientUserId);
        else
            patient = await _db.PatientProfiles
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == createdByUserId);

        if (patient == null) return (false, "Patient profile not found.", 0);

        // ── Resolve doctor ────────────────────────────────────────────────────
        var doctor = await _db.DoctorProfiles
            .Include(d => d.User)
            .FirstOrDefaultAsync(d => d.Id == vm.DoctorProfileId);
        if (doctor == null) return (false, "Doctor not found.", 0);
        if (!doctor.IsActive)
            return (false, "This doctor is no longer active. Please choose another doctor.", 0);

        // ── Resolve service ───────────────────────────────────────────────────
        var service = await _db.MedicalServices
            .FirstOrDefaultAsync(s => s.Id == vm.MedicalServiceId);
        if (service == null) return (false, "Medical service not found.", 0);
        if (!service.IsActive)
            return (false, "This service is no longer available. Please choose another service.", 0);
        if (service.DepartmentId != doctor.DepartmentId)
            return (false, "The selected service does not belong to this doctor's department.", 0);

        // Doctor-Service Assignment: the (doctor, service) pair must exist in
        // the admin-managed assignment table. Department match alone is not
        // enough — the admin decides which doctors provide which services.
        var isAssigned = await _db.DoctorServiceAssignments
            .AnyAsync(a => a.DoctorProfileId == vm.DoctorProfileId
                        && a.MedicalServiceId == vm.MedicalServiceId);
        if (!isAssigned)
            return (false, "The selected doctor does not provide this service. Please choose another doctor or service.", 0);
        if (!Enum.IsDefined(vm.PaymentMethod) || !Enum.IsDefined(vm.AppointmentType))
            return (false, "Invalid payment method or appointment type.", 0);
        if (vm.StartTime.Minute % 5 != 0 || vm.StartTime.Second != 0)
            return (false, "Please choose one of the listed appointment times.", 0);

        // ── Resolve the approved schedule for this doctor + date ──────────────
        var schedule = await _db.DoctorSchedules
            .FirstOrDefaultAsync(s => s.DoctorProfileId == vm.DoctorProfileId
                                   && s.ScheduleDate == vm.AppointmentDate
                                   && (s.ApprovalStatus == ScheduleApprovalStatus.Approved
                                    || s.ApprovalStatus == ScheduleApprovalStatus.AutoApproved));

        if (schedule == null)
            return (false, "No approved schedule is available for this doctor on the selected date.", 0);

        // Block bookings on unavailable schedules (doctor marked unavailable)
        if (!schedule.IsAvailable)
            return (false,
                "The doctor's schedule for that day has been marked unavailable. Please choose another date.", 0);

        // ── Compute end time and validate it fits the schedule window ─────────
        var endTime = vm.StartTime.AddMinutes(service.DurationMinutes + schedule.BufferMinutes);

        // [StartTime, EndTime) must fit within [schedule.StartTime, schedule.EndTime)
        if (vm.StartTime < schedule.StartTime || endTime > schedule.EndTime)
            return (false,
                "The selected start time does not fit within the doctor's available hours. Please choose another time.", 0);

        // Block bookings into the past (clinic local time, UTC+3, to avoid a
        // 3-hour error if we used DateTime.UtcNow directly). A start time equal
        // to "now" is allowed — same-day scheduling from the current time.
        var apptStartLocal = schedule.ScheduleDate.ToDateTime(vm.StartTime);
        if (_clock.ClinicNow() > apptStartLocal)
            return (false,
                "This appointment time has already passed. Please choose the current or a future time.", 0);

        // ── Overlap check against existing active appointments on this schedule ─
        var existing = await _db.Appointments
            .Where(a => a.DoctorScheduleId == schedule.Id
                     && (a.Status == AppointmentStatus.Pending
                      || a.Status == AppointmentStatus.Confirmed
                      || a.Status == AppointmentStatus.CheckedIn
                      || a.Status == AppointmentStatus.Completed))
            .Select(a => new { a.StartTime, a.EndTime })
            .ToListAsync();

        // overlap = apptStart < existingEnd AND apptEnd > existingStart
        if (existing.Any(x => vm.StartTime < x.EndTime && endTime > x.StartTime))
            return (false, "This time overlaps with an existing appointment. Please choose another time.", 0);

        // ── Build appointment ─────────────────────────────────────────────────

        // ── Fee + payment preconditions (nothing is saved until all pass) ──────
        var fee = await GetConsultationFeeAsync(doctor.Id, vm.AppointmentType, vm.PaymentMethod);
        if (fee is null or <= 0)
            return (false, "The consultation fee for this doctor has not been configured yet. Please contact the clinic.", 0);
        int? bankAccountId = null;
        if (vm.PaymentMethod == AppointmentPaymentMethod.Online)
        {
            var bank = await _db.BankAccounts.Where(b => b.IsActive && (vm.BankAccountId == null || b.Id == vm.BankAccountId))
                                             .OrderBy(b => b.Id).FirstOrDefaultAsync();
            if (bank == null) return (false, "Online payment is currently unavailable (no bank account configured). Please choose cash or contact the clinic.", 0);
            bankAccountId = bank.Id;
        }
        string? reference = null;
        if (!string.IsNullOrWhiteSpace(vm.TransactionReference))
        {
            reference = PaymentRules.NormalizeReference(vm.TransactionReference);
            if (reference.Length < 4 || reference.Length > 100)
                return (false, "Enter a valid transaction reference (4-100 characters).", 0);
            if (await _db.AppointmentPayments.AnyAsync(p => p.TransactionReference == reference))
                return (false, "This transaction reference has already been used for another payment.", 0);
        }
        string? storedEvidence = null, evidenceName = null;
        if (reference != null && vm.EvidenceFile is { Length: > 0 })
        {
            var (stored, evErr) = await _evidence.SaveAsync(vm.EvidenceFile);
            if (stored == null) return (false, evErr, 0);
            storedEvidence = stored;
            evidenceName = Path.GetFileName(vm.EvidenceFile.FileName);
            if (evidenceName.Length > 200) evidenceName = evidenceName[..200];
        }
        var date   = schedule.ScheduleDate;
        var apptNo = GenerateAppointmentNumber(date);

        var appointment = new Appointment
        {
            AppointmentNumber     = apptNo,
            Status                = AppointmentStatus.Pending,
            PatientProfileId      = patient.Id,
            DoctorProfileId       = vm.DoctorProfileId,
            DoctorScheduleId      = schedule.Id,
            StartTime             = vm.StartTime,
            EndTime               = endTime,
            MedicalServiceId      = vm.MedicalServiceId,
            ReasonForVisit        = vm.ReasonForVisit,
            AppointmentType       = vm.AppointmentType,
            Symptoms              = vm.Symptoms,
            DurationOfSymptoms    = vm.DurationOfSymptoms,
            PreviousVisit         = vm.PreviousVisit,
            MedicalConditions     = vm.MedicalConditions,
            CurrentMedications    = vm.CurrentMedications,
            AllergyNotes          = vm.AllergyNotes,
            AdditionalNotes       = vm.AdditionalNotes,
            SelectedPaymentMethod = vm.PaymentMethod,
            CreatedByUserId       = createdByUserId,
            CreatedAt             = DateTime.UtcNow
        };

        // Touch the schedule (set UpdatedAt) in the same SaveChanges so its
        // RowVersion changes — two concurrent bookings that both pass the overlap
        // check will conflict on save.
        schedule.UpdatedAt = DateTime.UtcNow;

        var payment = BuildPayment(0, vm.PaymentMethod, bankAccountId, fee.Value, createdByUserId);
        payment.Appointment = appointment;          // saved atomically with the appointment
        if (reference != null)
        {
            payment.TransactionReference = reference;
            payment.EvidenceFilePath = storedEvidence;
            payment.EvidenceFileName = evidenceName;
            payment.Status = AppointmentPaymentStatus.PendingVerification;
        }
        _db.Appointments.Add(appointment);
        _db.AppointmentPayments.Add(payment);

        // ── Save with concurrency protection ───────────────────────────────────
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // RowVersion mismatch on the touched schedule row — another booking
            // beat us to this window.
            _evidence.Delete(storedEvidence);
            _db.ChangeTracker.Clear();
            return (false, "This time was just booked. Please choose another time.", 0);
        }
        catch (DbUpdateException ex)
            when (IsAppointmentNumberUniqueViolation(ex))
        {
            // IX_Appointments_AppointmentNumber collision (astronomically unlikely).
            _logger.LogError(ex, "[AppointmentService] AppointmentNumber collision in BookAsync.");
            _evidence.Delete(storedEvidence);
            _db.ChangeTracker.Clear();
            return (false, "Something went wrong, please try again.", 0);
        }
        catch (DbUpdateException ex)
        {
            // Any other DbUpdateException — log and return a generic message.
            _logger.LogError(ex, "[AppointmentService] Unexpected DbUpdateException in BookAsync.");
            _evidence.Delete(storedEvidence);
            _db.ChangeTracker.Clear();
            return (false, "Something went wrong, please try again.", 0);
        }

        // ── Raise AppointmentBooked AFTER successful commit ───────────────────
        await _dispatcher.DispatchAsync(new AppointmentBookedEvent
        {
            AppointmentId    = appointment.Id,
            AppointmentNumber = appointment.AppointmentNumber,
            PatientUserId    = patient.UserId,
            PatientName      = patient.User.FullName,
            DoctorUserId     = doctor.UserId,
            DoctorName       = $"Dr. {doctor.User.FullName}",
            DoctorProfileId  = doctor.Id,
            CreatedByUserId  = createdByUserId,
            ServiceName      = service.Name,
            AppointmentDate  = date,
            StartTime        = vm.StartTime,
            EndTime          = endTime
        });

        // ── Initiate payment record (server-side fee calculation) ─────────────
        return (true, null, appointment.Id);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // CANCEL
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)>
        CancelAsync(int appointmentId, string requestingUserId, string? reason, bool isStaff)
    {
        var appointment = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.DoctorSchedule)
            .FirstOrDefaultAsync(a => a.Id == appointmentId);

        if (appointment == null) return (false, "Appointment not found.");

        if (!isStaff && appointment.Patient.UserId != requestingUserId)
            return (false, "You are not authorised to cancel this appointment.");

        // ── 3-hour lockout (patients only) ────────────────────────────────────
        // Blocking starts when 3 hours or less remain — exactly 3 hours remaining
        // is ALSO blocked (<=). Staff (isStaff) bypass this and keep full power.
        if (!isStaff)
        {
            var startLocal = appointment.DoctorSchedule.ScheduleDate
                .ToDateTime(appointment.StartTime);
            if (startLocal - _clock.ClinicNow()
                <= TimeSpan.FromHours(PatientChangeCutoffHours))
            {
                return (false, PatientChangeCutoffMessage);
            }
        }

        var cancellable = new[]
        {
            AppointmentStatus.Pending,
            AppointmentStatus.Confirmed,
            AppointmentStatus.CheckedIn
        };
        if (!cancellable.Contains(appointment.Status))
            return (false, $"Cannot cancel an appointment with status '{appointment.Status}'.");

        // Capture snapshot BEFORE changing state (for the event)
        var patientUserId = appointment.Patient.UserId;
        var patientName   = appointment.Patient.User.FullName;
        var doctorUserId  = appointment.Doctor.UserId;
        var doctorName    = $"Dr. {appointment.Doctor.User.FullName}";
        var apptDate      = appointment.DoctorSchedule.ScheduleDate;
        var startTime     = appointment.StartTime;
        var endTime       = appointment.EndTime;
        var apptNo        = appointment.AppointmentNumber;

        // ── Mutate and save (no slot to free — interval booking) ───────────────
        appointment.Status             = AppointmentStatus.Cancelled;
        appointment.CancellationReason = reason;
        appointment.UpdatedAt          = DateTime.UtcNow;

        // Clear schedule-change flag when the appointment is resolved
        appointment.NeedsAttention    = false;
        appointment.ScheduleChangeNote = null;

        await _db.SaveChangesAsync();

        // ── Raise AppointmentCancelled AFTER successful commit ────────────────
        await _dispatcher.DispatchAsync(new AppointmentCancelledEvent
        {
            AppointmentId    = appointmentId,
            AppointmentNumber = apptNo,
            PatientUserId    = patientUserId,
            PatientName      = patientName,
            DoctorUserId     = doctorUserId,
            DoctorName       = doctorName,
            DoctorProfileId  = appointment.DoctorProfileId,
            CancelledByUserId = requestingUserId,
            Reason           = reason,
            AppointmentDate  = apptDate,
            StartTime        = startTime,
            EndTime          = endTime
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // RESCHEDULE  — raises AppointmentCancelled + AppointmentBooked
    // ══════════════════════════════════════════════════════════════════════════
    //
    // BUG FIX: Previously used _db.Database.BeginTransactionAsync(), which
    // throws InvalidOperationException because EnableRetryOnFailure() configures
    // a SqlServerRetryingExecutionStrategy that does not support user-initiated
    // transactions. The fix wraps the entire operation in
    // _db.Database.CreateExecutionStrategy().ExecuteAsync(...), which lets the
    // strategy manage the transaction and retry the whole lambda on transient
    // failures.
    //
    // Events are collected inside the lambda and dispatched AFTER it returns,
    // so a retry never produces duplicate notifications or audit rows.
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error, int NewAppointmentId)>
        RescheduleAsync(int oldAppointmentId, TimeOnly newStartTime, string requestingUserId, DateOnly? requestedDate = null)
    {
        // Variables to carry data OUT of the execution-strategy lambda.
        AppointmentCancelledEvent? cancelledEvent = null;
        AppointmentBookedEvent?     bookedEvent   = null;
        int newAppointmentId = 0;

        var strategyResult = await _db.Database.CreateExecutionStrategy()
            .ExecuteAsync(async () =>
            {
                // ── Reset tracked entities at the start of each attempt ───────
                _db.ChangeTracker.Clear();

                // ── Load old appointment (fresh on each attempt) ───────────────
                var old = await _db.Appointments
                    .Include(a => a.Patient).ThenInclude(p => p.User)
                    .Include(a => a.Doctor).ThenInclude(d => d.User)
                    .Include(a => a.MedicalService)
                    .Include(a => a.DoctorSchedule)
                    .FirstOrDefaultAsync(a => a.Id == oldAppointmentId);

                if (old == null)
                    return (false, "Appointment not found.", 0, (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                // Ownership check: patient can only reschedule their own appointment
                if (old.Patient.UserId != requestingUserId)
                    return (false, "You are not authorised to reschedule this appointment.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                var reschedulable = new[] { AppointmentStatus.Pending, AppointmentStatus.Confirmed };
                if (!reschedulable.Contains(old.Status))
                    return (false, $"Cannot reschedule an appointment with status '{old.Status}'.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                // ── 3-hour lockout (reschedule is patient-initiated) ────────────
                // Exactly 3 hours remaining is also blocked (<=).
                if (old.DoctorSchedule.ScheduleDate.ToDateTime(old.StartTime) - _clock.ClinicNow()
                    <= TimeSpan.FromHours(PatientChangeCutoffHours))
                {
                    return (false, PatientChangeCutoffMessage, 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);
                }

                // Guard: doctor must still be active at time of reschedule.
                if (!old.Doctor.IsActive)
                    return (false, "The assigned doctor is no longer active. Please book a new appointment with another doctor.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                // ── Load the approved schedule for this doctor + date ──────────
                // Same doctor and same date as the old appointment — only the
                // start time changes.
                var scheduleDate = requestedDate ?? old.DoctorSchedule.ScheduleDate;
                if (newStartTime.Minute % 5 != 0)
                    return (false, "Please choose one of the listed appointment times.", 0, (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);
                var schedule = await _db.DoctorSchedules
                    .FirstOrDefaultAsync(s => s.DoctorProfileId == old.DoctorProfileId
                                          && s.ScheduleDate == scheduleDate
                                          && (s.ApprovalStatus == ScheduleApprovalStatus.Approved
                                           || s.ApprovalStatus == ScheduleApprovalStatus.AutoApproved));

                if (schedule == null)
                    return (false, "No approved schedule is available for this doctor on the appointment date.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                if (!schedule.IsAvailable)
                    return (false,
                        "The doctor's schedule for that day has been marked unavailable. Please choose another date.", 0,
                        (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                // ── Compute end time and validate the window ────────────────────
                var service = old.MedicalService;
                var endTime = newStartTime.AddMinutes(service.DurationMinutes + schedule.BufferMinutes);

                if (newStartTime < schedule.StartTime || endTime > schedule.EndTime)
                    return (false,
                        "The selected start time does not fit within the doctor's available hours. Please choose another time.", 0,
                        (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                // Block rescheduling into the past. The current time is allowed —
                // same-day rescheduling from "now" is valid.
                var apptStartLocal = schedule.ScheduleDate.ToDateTime(newStartTime);
                if (_clock.ClinicNow() > apptStartLocal)
                    return (false,
                        "This appointment time has already passed. Please choose the current or a future time.", 0,
                        (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                // ── Overlap check (exclude the old appointment being cancelled) ─
                var existing = await _db.Appointments
                    .Where(a => a.DoctorScheduleId == schedule.Id
                             && a.Id != old.Id
                             && (a.Status == AppointmentStatus.Pending
                              || a.Status == AppointmentStatus.Confirmed
                              || a.Status == AppointmentStatus.CheckedIn
                              || a.Status == AppointmentStatus.Completed))
                    .Select(a => new { a.StartTime, a.EndTime })
                    .ToListAsync();

                if (existing.Any(x => newStartTime < x.EndTime && endTime > x.StartTime))
                    return (false, "This time overlaps with an existing appointment. Please choose another time.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);

                // ── Capture snapshots for events BEFORE mutation ────────────────
                var patientUserId = old.Patient.UserId;
                var patientName   = old.Patient.User.FullName;
                var doctorUserId  = old.Doctor.UserId;
                var doctorName    = $"Dr. {old.Doctor.User.FullName}";
                var serviceName   = old.MedicalService.Name;
                var oldApptNo     = old.AppointmentNumber;
                var oldDate       = old.DoctorSchedule.ScheduleDate;
                var oldStart      = old.StartTime;
                var oldEnd        = old.EndTime;
                var newDate       = schedule.ScheduleDate;

                // ── Mutate: cancel old, book new (no slot to free) ─────────────
                old.Status             = AppointmentStatus.Cancelled;
                old.CancellationReason = "Rescheduled";
                old.UpdatedAt          = DateTime.UtcNow;

                // Clear schedule-change flag when the patient reschedules away
                old.NeedsAttention    = false;
                old.ScheduleChangeNote = null;

                var newAppt = new Appointment
                {
                    AppointmentNumber = GenerateAppointmentNumber(newDate),
                    // A confirmed appointment keeps its confirmation: its payment moves with it.
                    Status            = old.Status == AppointmentStatus.Confirmed ? AppointmentStatus.Confirmed : AppointmentStatus.Pending,
                    PatientProfileId  = old.PatientProfileId,
                    DoctorProfileId   = old.DoctorProfileId,
                    DoctorScheduleId  = schedule.Id,
                    StartTime         = newStartTime,
                    EndTime           = endTime,
                    MedicalServiceId  = old.MedicalServiceId,
                    ReasonForVisit    = old.ReasonForVisit,
                    AppointmentType   = old.AppointmentType,
                    Symptoms          = old.Symptoms,
                    DurationOfSymptoms = old.DurationOfSymptoms,
                    PreviousVisit     = old.PreviousVisit,
                    MedicalConditions = old.MedicalConditions,
                    CurrentMedications = old.CurrentMedications,
                    AllergyNotes      = old.AllergyNotes,
                    AdditionalNotes   = old.AdditionalNotes,
                    SelectedPaymentMethod = old.SelectedPaymentMethod,
                    ConsultationFee   = old.ConsultationFee,
                    ReviewedByUserId  = old.Status == AppointmentStatus.Confirmed ? old.ReviewedByUserId : null,
                    ReviewedAt        = old.Status == AppointmentStatus.Confirmed ? old.ReviewedAt : null,
                    CreatedByUserId   = requestingUserId,
                    CreatedAt         = DateTime.UtcNow
                };
                // Move the existing payment record (and any verified money) to the new appointment.
                var existingPayment = await _db.AppointmentPayments.FirstOrDefaultAsync(p => p.AppointmentId == old.Id);
                if (existingPayment != null) existingPayment.Appointment = newAppt;

                // Touch the schedule so its RowVersion changes in this SaveChanges.
                schedule.UpdatedAt = DateTime.UtcNow;
                _db.Appointments.Add(newAppt);

                // ── Save with double-booking protection ────────────────────────
                try
                {
                    await _db.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    // RowVersion mismatch — another request took the window first.
                    _db.ChangeTracker.Clear();
                    return (false, "This time was just booked. Please choose another time.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);
                }
                catch (DbUpdateException ex)
                    when (IsAppointmentNumberUniqueViolation(ex))
                {
                    _logger.LogError(ex, "[AppointmentService] AppointmentNumber collision in RescheduleAsync.");
                    _db.ChangeTracker.Clear();
                    return (false, "Something went wrong, please try again.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "[AppointmentService] Unexpected DbUpdateException in RescheduleAsync.");
                    _db.ChangeTracker.Clear();
                    return (false, "Something went wrong, please try again.", 0,
                            (AppointmentCancelledEvent?)null, (AppointmentBookedEvent?)null);
                }

                // ── Build events (NOT dispatched yet — collected for after the lambda) ──
                var cEvent = new AppointmentCancelledEvent
                {
                    AppointmentId    = old.Id,
                    AppointmentNumber = oldApptNo,
                    PatientUserId    = patientUserId,
                    PatientName      = patientName,
                    DoctorUserId     = doctorUserId,
                    DoctorName       = doctorName,
                    DoctorProfileId  = old.DoctorProfileId,
                    CancelledByUserId = requestingUserId,
                    Reason           = "Rescheduled",
                    AppointmentDate  = oldDate,
                    StartTime        = oldStart,
                    EndTime          = oldEnd
                };

                var bEvent = new AppointmentBookedEvent
                {
                    AppointmentId    = newAppt.Id,
                    AppointmentNumber = newAppt.AppointmentNumber,
                    PatientUserId    = patientUserId,
                    PatientName      = patientName,
                    DoctorUserId     = doctorUserId,
                    DoctorName       = doctorName,
                    DoctorProfileId  = old.DoctorProfileId,
                    CreatedByUserId  = requestingUserId,
                    ServiceName      = serviceName,
                    AppointmentDate  = newDate,
                    StartTime        = newStartTime,
                    EndTime          = endTime,
                    IsReschedule     = true
                };

                return (true, (string?)null, newAppt.Id, (AppointmentCancelledEvent?)cEvent, (AppointmentBookedEvent?)bEvent);
            });

        // ── Check the result from the execution strategy ─────────────────────
        if (!strategyResult.Item1)
            return (false, strategyResult.Item2, 0);

        // ── Dispatch events ONLY after the strategy completed successfully ───
        cancelledEvent = strategyResult.Item4;
        bookedEvent   = strategyResult.Item5;
        newAppointmentId = strategyResult.Item3;

        if (cancelledEvent != null)
            await _dispatcher.DispatchAsync(cancelledEvent);

        if (bookedEvent != null)
            await _dispatcher.DispatchAsync(bookedEvent);

        return (true, null, newAppointmentId);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // UPDATE STATUS
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)>
        UpdateStatusAsync(int appointmentId, AppointmentStatus newStatus,
                          string? doctorNotes, string doctorUserId)
    {
        var appointment = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.DoctorSchedule)
            .FirstOrDefaultAsync(a => a.Id == appointmentId);

        if (appointment == null) return (false, "Appointment not found.");
        if (appointment.Doctor.UserId != doctorUserId)
            return (false, "You are not the assigned doctor for this appointment.");

        var allowed = GetAllowedTransitions(appointment.Status);
        if (!allowed.Contains(newStatus))
            return (false, $"Transition from {appointment.Status} to {newStatus} is not allowed.");

        // Clinical documentation gate: a visit is only Completed once its consultation record is finalized.
        if (newStatus == AppointmentStatus.Completed)
        {
            var finalized = await _db.Consultations.AnyAsync(c => c.AppointmentId == appointmentId && c.IsFinalized);
            if (!ConsultationRules.MayCompleteAppointment(finalized))
                return (false, "Finalize the consultation record before completing the appointment.");
        }

        var oldStatus     = appointment.Status;
        var patientUserId = appointment.Patient.UserId;
        var patientName   = appointment.Patient.User.FullName;
        var doctorName    = $"Dr. {appointment.Doctor.User.FullName}";
        var apptDate      = appointment.DoctorSchedule.ScheduleDate;
        var startTime     = appointment.StartTime;

        appointment.Status    = newStatus;
        appointment.UpdatedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(doctorNotes))
            appointment.DoctorNotes = doctorNotes;

        if (newStatus is AppointmentStatus.Completed or AppointmentStatus.Cancelled or AppointmentStatus.NoShow)
        {
            // No slot to free — interval booking. Just clear the schedule-change flag.
            appointment.NeedsAttention    = false;
            appointment.ScheduleChangeNote = null;
        }

        await _db.SaveChangesAsync();

        // ── Raise AppointmentStatusChanged AFTER commit ───────────────────────
        await _dispatcher.DispatchAsync(new AppointmentStatusChangedEvent
        {
            AppointmentId    = appointmentId,
            AppointmentNumber = appointment.AppointmentNumber,
            PatientUserId    = patientUserId,
            PatientName      = patientName,
            DoctorName       = doctorName,
            ChangedByUserId  = doctorUserId,
            OldStatus        = oldStatus,
            NewStatus        = newStatus,
            AppointmentDate  = apptDate,
            StartTime        = startTime
        });

        // ── Early slot-release request ─────────────────────────────────────────
        // A doctor marking an appointment Checked In / Completed BEFORE its
        // scheduled end time never frees the slot directly — it creates (or
        // refreshes) a Pending request the receptionist must review.
        if (newStatus is AppointmentStatus.CheckedIn or AppointmentStatus.Completed)
        {
            await CreateOrUpdateEarlyReleaseRequestAsync(
                appointment, newStatus, doctorUserId, doctorName);
        }

        return (true, null);
    }

    /// <summary>
    /// Creates or refreshes the Pending early-release request for an appointment
    /// whose doctor acted before the scheduled end. The doctor's action alone
    /// NEVER changes the appointment's EndTime — only receptionist approval does.
    /// </summary>
    private async Task CreateOrUpdateEarlyReleaseRequestAsync(
        Appointment appointment, AppointmentStatus triggeringStatus,
        string doctorUserId, string doctorName)
    {
        var clinicNow = _clock.ClinicNow();
        var scheduledEnd = appointment.DoctorSchedule.ScheduleDate
            .ToDateTime(appointment.EndTime);
        if (clinicNow >= scheduledEnd) return; // not early — nothing to release

        // Clamp the release point into the appointment's own window.
        var releaseFrom = TimeOnly.FromDateTime(clinicNow);
        if (releaseFrom < appointment.StartTime) releaseFrom = appointment.StartTime;
        var remaining = (int)(appointment.EndTime - releaseFrom).TotalMinutes;
        if (remaining < 10) return; // too small to matter — avoid noise

        var pending = await _db.EarlyReleaseRequests
            .FirstOrDefaultAsync(r => r.AppointmentId == appointment.Id
                                   && r.Status == EarlyReleaseStatus.Pending);

        if (pending != null)
        {
            // A later qualifying action (e.g. Completed after an early Check-In)
            // supersedes the pending request's numbers.
            pending.RequestedReleaseFrom = releaseFrom;
            pending.RemainingMinutes      = remaining;
            pending.TriggeringStatus     = triggeringStatus;
            pending.RequestedByUserId    = doctorUserId;
            pending.RequestedByName      = doctorName;
            pending.RequestedAt          = DateTime.UtcNow;
        }
        else
        {
            // Rejected/Approved rows do not block a brand-new request.
            _db.EarlyReleaseRequests.Add(new EarlyReleaseRequest
            {
                AppointmentId        = appointment.Id,
                DoctorProfileId      = appointment.DoctorProfileId,
                PatientProfileId      = appointment.PatientProfileId,
                MedicalServiceId     = appointment.MedicalServiceId,
                DoctorScheduleId     = appointment.DoctorScheduleId,
                ScheduleDate         = appointment.DoctorSchedule.ScheduleDate,
                OriginalStart        = appointment.StartTime,
                OriginalEnd          = appointment.EndTime,
                RequestedReleaseFrom = releaseFrom,
                RemainingMinutes     = remaining,
                TriggeringStatus     = triggeringStatus,
                Status               = EarlyReleaseStatus.Pending,
                RequestedByUserId    = doctorUserId,
                RequestedByName      = doctorName,
                RequestedAt          = DateTime.UtcNow
            });
        }
        await _db.SaveChangesAsync();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // CHECK IN
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)>
        CheckInAsync(int appointmentId, string? receptionistNotes, string receptionistUserId)
    {
        var appointment = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.DoctorSchedule)
            .FirstOrDefaultAsync(a => a.Id == appointmentId);

        if (appointment == null) return (false, "Appointment not found.");
        // Only confirmed appointments can be checked in.
        // Pending appointments must first be approved by the receptionist.
        if (appointment.Status != AppointmentStatus.Confirmed)
            return (false, $"Cannot check in an appointment with status '{appointment.Status}'. Only Confirmed appointments can be checked in.");

        var oldStatus     = appointment.Status;
        var patientUserId = appointment.Patient.UserId;
        var patientName   = appointment.Patient.User.FullName;
        var doctorName    = $"Dr. {appointment.Doctor.User.FullName}";
        var apptDate      = appointment.DoctorSchedule.ScheduleDate;
        var startTime     = appointment.StartTime;

        appointment.Status            = AppointmentStatus.CheckedIn;
        appointment.CheckedInAt       = DateTime.UtcNow;
        appointment.ReceptionistNotes = receptionistNotes;
        appointment.UpdatedAt         = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        // ── Raise AppointmentStatusChanged (CheckedIn) AFTER commit ───────────
        await _dispatcher.DispatchAsync(new AppointmentStatusChangedEvent
        {
            AppointmentId    = appointmentId,
            AppointmentNumber = appointment.AppointmentNumber,
            PatientUserId    = patientUserId,
            PatientName      = patientName,
            DoctorName       = doctorName,
            ChangedByUserId  = receptionistUserId,
            OldStatus        = oldStatus,
            NewStatus        = AppointmentStatus.CheckedIn,
            AppointmentDate  = apptDate,
            StartTime        = startTime
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Generates a unique appointment reference without a DB round-trip.
    /// Format: APT-{yyyyMMddHHmmss}-{6 hex chars from Guid}
    /// Example: APT-20261101093524-A3F2B1
    /// </summary>
    private static string GenerateAppointmentNumber(DateOnly date)
    {
        var ts   = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var rnd  = Guid.NewGuid().ToString("N")[..6].ToUpper();
        return $"APT-{ts}-{rnd}";
    }

    /// <summary>
    /// Returns true only when the DbUpdateException is a unique-constraint violation
    /// on IX_Appointments_AppointmentNumber. Used to detect the (astronomically
    /// unlikely) timestamp+random number collision.
    /// </summary>
    private bool IsAppointmentNumberUniqueViolation(DbUpdateException ex)
    {
        if (ex.InnerException is not SqlException sqlEx) return false;
        if (sqlEx.Number != 2601 && sqlEx.Number != 2627) return false;
        return sqlEx.Message.Contains("IX_Appointments_AppointmentNumber",
                                      StringComparison.OrdinalIgnoreCase);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // EARLY SLOT-RELEASE REVIEW (receptionist)
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<IList<EarlyReleaseListItemViewModel>> GetEarlyReleaseRequestsAsync()
    {
        return await _db.EarlyReleaseRequests.AsNoTracking()
            .OrderBy(r => r.Status == EarlyReleaseStatus.Pending ? 0 : 1)
            .ThenByDescending(r => r.RequestedAt)
            .Select(r => new EarlyReleaseListItemViewModel
            {
                Id                  = r.Id,
                AppointmentId       = r.AppointmentId,
                AppointmentNumber   = r.Appointment.AppointmentNumber,
                PatientName         = r.Appointment.Patient.User.FirstName + " "
                                    + r.Appointment.Patient.User.LastName,
                DoctorName          = "Dr. " + r.Appointment.Doctor.User.FirstName + " "
                                    + r.Appointment.Doctor.User.LastName,
                ServiceName         = r.Appointment.MedicalService.Name,
                AppointmentStatus  = r.Appointment.Status,
                TriggeringStatus    = r.TriggeringStatus,
                ScheduleDate        = r.ScheduleDate,
                OriginalStart       = r.OriginalStart,
                OriginalEnd         = r.OriginalEnd,
                RequestedReleaseFrom = r.RequestedReleaseFrom,
                RemainingMinutes    = r.RemainingMinutes,
                Status              = r.Status,
                RequestedByName     = r.RequestedByName,
                RequestedAt         = r.RequestedAt,
                ReviewedByName      = r.ReviewedByName,
                ReviewedAt          = r.ReviewedAt,
                RejectionReason     = r.RejectionReason
            })
            .ToListAsync();
    }

    public async Task<bool> HasPendingEarlyReleaseAsync(int appointmentId)
        => await _db.EarlyReleaseRequests.AnyAsync(r =>
            r.AppointmentId == appointmentId && r.Status == EarlyReleaseStatus.Pending);

    public async Task<(bool Success, string? Error)>
        ApproveEarlyReleaseAsync(int requestId, string receptionistUserId, string receptionistName)
    {
        var request = await _db.EarlyReleaseRequests
            .FirstOrDefaultAsync(r => r.Id == requestId);
        if (request == null) return (false, "Release request not found.");
        if (request.Status != EarlyReleaseStatus.Pending)
            return (false, "This request has already been reviewed.");

        var appointment = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId);
        if (appointment == null) return (false, "The appointment no longer exists.");

        // The appointment must still be in a doctor-actioned state.
        if (appointment.Status != AppointmentStatus.CheckedIn
            && appointment.Status != AppointmentStatus.Completed)
            return (false,
                "The appointment is no longer Checked In or Completed — " +
                "the release request cannot be approved.");

        var newEnd = request.RequestedReleaseFrom;
        if (newEnd <= appointment.StartTime)
            return (false,
                "The release point is not after the appointment's start. Reject the request instead.");

        // Only the receptionist's approval actually frees the time:
        // truncate the appointment's EndTime so the slot/overlap queries no
        // longer reserve [newEnd, OriginalEnd). The original values stay
        // recorded on the request for accountability.
        request.Status           = EarlyReleaseStatus.Approved;
        request.ReviewedByUserId = receptionistUserId;
        request.ReviewedByName   = receptionistName;
        request.ReviewedAt       = DateTime.UtcNow;

        appointment.EndTime   = newEnd;
        appointment.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Appointment RowVersion changed — someone else touched it.
            _db.ChangeTracker.Clear();
            return (false,
                "The appointment changed while approving. Please refresh and try again.");
        }

        return (true, null);
    }

    public async Task<(bool Success, string? Error)>
        RejectEarlyReleaseAsync(int requestId, string reason,
                                string receptionistUserId, string receptionistName)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "A rejection reason is required.");
        if (reason.Length > 500)
            return (false, "Rejection reason must be 500 characters or fewer.");

        var request = await _db.EarlyReleaseRequests
            .FirstOrDefaultAsync(r => r.Id == requestId);
        if (request == null) return (false, "Release request not found.");
        if (request.Status != EarlyReleaseStatus.Pending)
            return (false, "This request has already been reviewed.");

        // Rejection: the appointment keeps its original full interval —
        // nothing is released, no booking can take the time.
        request.Status           = EarlyReleaseStatus.Rejected;
        request.RejectionReason  = reason.Trim();
        request.ReviewedByUserId = receptionistUserId;
        request.ReviewedByName   = receptionistName;
        request.ReviewedAt       = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return (true, null);
    }

    private static IEnumerable<AppointmentStatus> GetAllowedTransitions(AppointmentStatus current)
        => current switch
        {
            // Doctors can only act on Confirmed+ appointments (never Pending or Rejected)
            AppointmentStatus.Confirmed => [AppointmentStatus.CheckedIn,
                                            AppointmentStatus.Completed,
                                            AppointmentStatus.NoShow,
                                            AppointmentStatus.Cancelled],
            AppointmentStatus.CheckedIn => [AppointmentStatus.Completed,
                                            AppointmentStatus.NoShow],
            _ => []  // Pending, Rejected, Cancelled, Completed, NoShow are terminal for doctors
        };

    // ══════════════════════════════════════════════════════════════════════════
    // PENDING REQUESTS
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<IList<AppointmentListItemViewModel>> GetPendingRequestsAsync()
    {
        return await BuildListQuery(
            _db.Appointments.Where(a => a.Status == AppointmentStatus.Pending));
    }

    public async Task<IList<AppointmentListItemViewModel>> GetAllPendingActionsAsync()
    {
        // All Pending appointments (waiting for payment evidence or approval)
        // UNION with any that have PendingVerification payments (evidence submitted, needs verify)
        // Ordered: PendingVerification first (payment submitted, action needed), then the rest
        var pendingApptIds = await _db.Appointments
            .Where(a => a.Status == AppointmentStatus.Pending)
            .Select(a => a.Id)
            .ToListAsync();

        return await BuildListQuery(
            _db.Appointments.Where(a => pendingApptIds.Contains(a.Id)));
    }

    // ══════════════════════════════════════════════════════════════════════════
    // APPROVE
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)>
        ApproveAsync(int appointmentId, decimal consultationFee,
                     string receptionistUserId, string receptionistName)
    {
        var appointment = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.DoctorSchedule)
            .FirstOrDefaultAsync(a => a.Id == appointmentId);

        if (appointment == null) return (false, "Appointment not found.");
        if (appointment.Status != AppointmentStatus.Pending)
            return (false, "This appointment is no longer pending and cannot be approved.");

        // ── Payment requirement check (rules in PaymentRules) ──────────────────
        //   Online: 100% verified.  Cash: the 20% advance verified/recorded (balance is collected at the clinic).
        var payment = await _db.AppointmentPayments.FirstOrDefaultAsync(p => p.AppointmentId == appointmentId);
        if (!PaymentRules.IsApprovable(payment))
            return (false, appointment.SelectedPaymentMethod == AppointmentPaymentMethod.Online
                ? "The online payment must be fully verified before approving this appointment."
                : "The 20% advance payment must be verified or recorded before approving this appointment.");
        consultationFee = payment!.TotalFee; // server-side fee only; never trust a posted amount

        // Validate the time slot is still available
        var schedule = appointment.DoctorSchedule;
        var existing = await _db.Appointments
            .Where(a => a.DoctorScheduleId == schedule.Id
                     && a.Id != appointment.Id
                     && (a.Status == AppointmentStatus.Confirmed
                      || a.Status == AppointmentStatus.CheckedIn
                      || a.Status == AppointmentStatus.Completed))
            .Select(a => new { a.StartTime, a.EndTime })
            .ToListAsync();

        if (existing.Any(x => appointment.StartTime < x.EndTime && appointment.EndTime > x.StartTime))
            return (false, "The requested time slot is no longer available. Please select a different slot.");

        var patientUserId = appointment.Patient.UserId;
        var patientName   = appointment.Patient.User.FullName;
        var doctorUserId  = appointment.Doctor.UserId;
        var doctorName    = $"Dr. {appointment.Doctor.User.FullName}";
        var apptDate      = schedule.ScheduleDate;
        var startTime     = appointment.StartTime;

        appointment.Status          = AppointmentStatus.Confirmed;
        appointment.ConsultationFee = consultationFee;
        appointment.ReviewedByUserId = receptionistUserId;
        appointment.ReviewedAt      = DateTime.UtcNow;
        appointment.UpdatedAt       = DateTime.UtcNow;

        schedule.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "The time slot was just taken. Please refresh and try again.");
        }

        await _dispatcher.DispatchAsync(new AppointmentApprovedEvent
        {
            AppointmentId    = appointmentId,
            AppointmentNumber = appointment.AppointmentNumber,
            PatientUserId    = patientUserId,
            PatientName      = patientName,
            DoctorUserId     = doctorUserId,
            DoctorName       = doctorName,
            ApprovedByUserId = receptionistUserId,
            ApprovedByName   = receptionistName,
            AppointmentDate  = apptDate,
            StartTime        = startTime,
            ConsultationFee  = consultationFee
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // REJECT
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<(bool Success, string? Error)>
        RejectAsync(int appointmentId, string reason,
                    string receptionistUserId, string receptionistName)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "A reason is required to reject an appointment.");

        var appointment = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.DoctorSchedule)
            .FirstOrDefaultAsync(a => a.Id == appointmentId);

        if (appointment == null) return (false, "Appointment not found.");
        if (appointment.Status != AppointmentStatus.Pending)
            return (false, "This appointment is no longer pending.");

        var patientUserId = appointment.Patient.UserId;
        var patientName   = appointment.Patient.User.FullName;
        var doctorName    = $"Dr. {appointment.Doctor.User.FullName}";
        var apptDate      = appointment.DoctorSchedule.ScheduleDate;
        var startTime     = appointment.StartTime;

        appointment.Status           = AppointmentStatus.Rejected;
        appointment.RejectionReason  = reason;
        appointment.ReviewedByUserId = receptionistUserId;
        appointment.ReviewedAt       = DateTime.UtcNow;
        appointment.UpdatedAt        = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        await _dispatcher.DispatchAsync(new AppointmentRejectedEvent
        {
            AppointmentId    = appointmentId,
            AppointmentNumber = appointment.AppointmentNumber,
            PatientUserId    = patientUserId,
            PatientName      = patientName,
            DoctorName       = doctorName,
            RejectedByUserId = receptionistUserId,
            RejectedByName   = receptionistName,
            Reason           = reason,
            AppointmentDate  = apptDate,
            StartTime        = startTime
        });

        return (true, null);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // CONSULTATION FEE
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<decimal?> GetConsultationFeeAsync(int doctorProfileId, AppointmentType appointmentType,
        AppointmentPaymentMethod paymentMethod = AppointmentPaymentMethod.Cash)
    {
        // 1. Doctor-specific fee for this payment method
        var doctorFee = await _db.ConsultationFeeConfigs
            .Where(c => c.DoctorProfileId == doctorProfileId
                     && c.AppointmentType == appointmentType
                     && c.PaymentMethod == paymentMethod
                     && c.IsActive)
            .Select(c => (decimal?)c.Fee)
            .FirstOrDefaultAsync();

        if (doctorFee.HasValue) return doctorFee;

        // 2. Doctor-specific fee ignoring payment method (any method)
        var doctorAnyFee = await _db.ConsultationFeeConfigs
            .Where(c => c.DoctorProfileId == doctorProfileId
                     && c.AppointmentType == appointmentType
                     && c.IsActive)
            .Select(c => (decimal?)c.Fee)
            .FirstOrDefaultAsync();

        if (doctorAnyFee.HasValue) return doctorAnyFee;

        // 3. Department-level default for this payment method
        var doctor = await _db.DoctorProfiles.FindAsync(doctorProfileId);
        if (doctor == null) return null;

        var deptFee = await _db.ConsultationFeeConfigs
            .Where(c => c.DepartmentId == doctor.DepartmentId
                     && c.DoctorProfileId == null
                     && c.AppointmentType == appointmentType
                     && c.PaymentMethod == paymentMethod
                     && c.IsActive)
            .Select(c => (decimal?)c.Fee)
            .FirstOrDefaultAsync();

        if (deptFee.HasValue) return deptFee;

        // 4. Department-level default any method
        return await _db.ConsultationFeeConfigs
            .Where(c => c.DepartmentId == doctor.DepartmentId
                     && c.DoctorProfileId == null
                     && c.AppointmentType == appointmentType
                     && c.IsActive)
            .Select(c => (decimal?)c.Fee)
            .FirstOrDefaultAsync();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // PAYMENT — Cash Deposit + Remaining, Online Submission + Verification
    // ══════════════════════════════════════════════════════════════════════════

    // Deposit percentage constant — never hardcoded elsewhere
    // ── Payments ────────────────────────────────────────────────────────────────
    // Rules live in PaymentRules (pure + unit-tested). Every mutating method:
    //   * guards state transitions, * relies on AppointmentPayment.RowVersion for
    //   concurrency (double submit / two receptionists), * dispatches an audit event.

    private async Task<(bool Success, string? Error)> SavePaymentAsync()
    {
        try { await _db.SaveChangesAsync(); return (true, null); }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false, "This payment was just updated by someone else. Please refresh the page and check its current status.");
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_AppointmentPayments_TransactionReference") == true)
        {
            _db.ChangeTracker.Clear();
            return (false, "This transaction reference has already been used for another payment.");
        }
    }

    private Task DispatchPaymentAudit(AppointmentPayment p, Appointment a, PatientProfile pt, decimal amount, string userId) =>
        _dispatcher.DispatchAsync(new AppointmentPaymentRecordedEvent
        {
            AppointmentId = a.Id,
            AppointmentNumber = a.AppointmentNumber,
            PatientUserId = pt.UserId,
            PatientName = pt.User.FullName,
            AmountPaid = amount,
            RecordedByUserId = userId
        });

    public async Task<(bool Success, string? Error, int PaymentId)>
        InitiatePaymentAsync(int appointmentId, AppointmentPaymentMethod method,
                             int? bankAccountId, string recordedByUserId)
    {
        var appointment = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment == null) return (false, "Appointment not found.", 0);

        var existing = await _db.AppointmentPayments.FirstOrDefaultAsync(p => p.AppointmentId == appointmentId);
        if (existing != null) return (true, null, existing.Id); // idempotent

        var fee = await GetConsultationFeeAsync(appointment.DoctorProfileId, appointment.AppointmentType, method);
        if (fee is null or <= 0)
            return (false, "No consultation fee has been configured for this doctor/department. Please contact the clinic.", 0);

        var payment = BuildPayment(appointmentId, method, bankAccountId, fee.Value, recordedByUserId);
        _db.AppointmentPayments.Add(payment);
        var (ok, err) = await SavePaymentAsync();
        return ok ? (true, null, payment.Id) : (false, err, 0);
    }

    private static AppointmentPayment BuildPayment(int appointmentId, AppointmentPaymentMethod method,
        int? bankAccountId, decimal fee, string recordedBy) => new()
    {
        AppointmentId = appointmentId,
        PaymentMethod = method,
        TotalFee = fee,
        DepositAmount = PaymentRules.DepositFor(fee, method),
        AmountPaid = 0m,
        IsDepositPaid = false,
        BankAccountId = method == AppointmentPaymentMethod.Online ? bankAccountId : null,
        Status = AppointmentPaymentStatus.Unpaid,
        RecordedByUserId = recordedBy,
        RecordedAt = DateTime.UtcNow
    };

    private async Task<AppointmentPayment?> LoadPaymentWithPeople(int appointmentId) =>
        await _db.AppointmentPayments
            .Include(p => p.Appointment).ThenInclude(a => a.Patient).ThenInclude(p => p.User)
            .Include(p => p.Appointment).ThenInclude(a => a.Doctor).ThenInclude(d => d.User)
            .Include(p => p.Appointment).ThenInclude(a => a.DoctorSchedule)
            .FirstOrDefaultAsync(p => p.AppointmentId == appointmentId);

    /// <summary>Receptionist records the 20% (or more) advance received in person.</summary>
    public async Task<(bool Success, string? Error)>
        RecordCashDepositAsync(int appointmentId, decimal amountPaid, string receptionistUserId, string? notes)
    {
        var payment = await LoadPaymentWithPeople(appointmentId);
        if (payment == null) return (false, "No payment record found for this appointment.");
        if (payment.PaymentMethod != AppointmentPaymentMethod.Cash) return (false, "This appointment uses online payment, not cash.");
        if (payment.Appointment.Status is AppointmentStatus.Cancelled or AppointmentStatus.Rejected or AppointmentStatus.Completed or AppointmentStatus.NoShow)
            return (false, "Payments cannot be recorded for a closed appointment.");
        if (payment.IsDepositPaid || payment.Status is AppointmentPaymentStatus.DepositPaid or AppointmentPaymentStatus.Paid or AppointmentPaymentStatus.PartiallyPaid)
            return (false, "The advance payment has already been recorded.");

        var invalid = PaymentRules.ValidateReceivedAmount(amountPaid, payment.DepositAmount, payment.TotalFee, payment.PaymentMethod);
        if (invalid != null) return (false, invalid);

        payment.IsDepositPaid = true;
        payment.DepositPaidAt = DateTime.UtcNow;
        payment.DepositRecordedByUserId = receptionistUserId;
        payment.AmountPaid = amountPaid;
        payment.Status = PaymentRules.StatusAfterAdvance(amountPaid, payment.TotalFee);
        payment.Notes = notes;
        payment.UpdatedAt = DateTime.UtcNow;
        var (ok, err) = await SavePaymentAsync();
        if (!ok) return (false, err);
        await DispatchPaymentAudit(payment, payment.Appointment, payment.Appointment.Patient, amountPaid, receptionistUserId);
        return (true, null);
    }

    /// <summary>Receptionist records the balance collected at the clinic. Partial amounts allowed; never exceeds the total.</summary>
    public async Task<(bool Success, string? Error)>
        RecordRemainingPaymentAsync(int appointmentId, decimal amountPaid, string receptionistUserId, string? notes)
    {
        var payment = await LoadPaymentWithPeople(appointmentId);
        if (payment == null) return (false, "No payment record found.");
        var invalid = PaymentRules.ValidateRemaining(payment, amountPaid);
        if (invalid != null) return (false, invalid);

        payment.AmountPaid += amountPaid;
        payment.Status = payment.AmountPaid + 0.005m >= payment.TotalFee
            ? AppointmentPaymentStatus.Paid : AppointmentPaymentStatus.PartiallyPaid;
        if (!string.IsNullOrEmpty(notes)) payment.Notes = notes;
        payment.UpdatedAt = DateTime.UtcNow;
        var (ok, err) = await SavePaymentAsync();
        if (!ok) return (false, err);
        await DispatchPaymentAudit(payment, payment.Appointment, payment.Appointment.Patient, amountPaid, receptionistUserId);
        return (true, null);
    }

    public async Task<(bool Success, string? Error)>
        SubmitOnlinePaymentEvidenceAsync(int appointmentId, string transactionReference,
                                         string? evidenceFilePath, string? evidenceFileName,
                                         string patientUserId)
    {
        var appointment = await _db.Appointments.Include(a => a.Patient).FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment == null) return (false, "Appointment not found.");
        if (appointment.Patient.UserId != patientUserId)
            return (false, "You are not authorized to submit payment for this appointment.");
        if (appointment.Status is AppointmentStatus.Cancelled or AppointmentStatus.Rejected or AppointmentStatus.Completed or AppointmentStatus.NoShow)
            return (false, "Payment cannot be submitted for a closed appointment.");

        var payment = await _db.AppointmentPayments.FirstOrDefaultAsync(p => p.AppointmentId == appointmentId);
        if (payment == null) return (false, "Payment record not found.");
        if (!PaymentRules.CanSubmitEvidence(payment.Status))
            return (false, payment.Status == AppointmentPaymentStatus.PendingVerification
                ? "Your payment evidence is already awaiting verification."
                : $"Cannot submit evidence for a payment with status '{payment.Status}'.");

        var reference = PaymentRules.NormalizeReference(transactionReference);
        if (reference.Length < 4 || reference.Length > 100) return (false, "Enter a valid transaction reference (4-100 characters).");
        if (await _db.AppointmentPayments.AnyAsync(p => p.TransactionReference == reference && p.Id != payment.Id))
            return (false, "This transaction reference has already been used for another payment.");

        payment.TransactionReference = reference;
        payment.EvidenceFilePath = evidenceFilePath ?? payment.EvidenceFilePath;
        payment.EvidenceFileName = evidenceFileName ?? payment.EvidenceFileName;
        payment.Status = AppointmentPaymentStatus.PendingVerification;
        payment.VerifiedByUserId = null;
        payment.VerifiedAt = null;
        payment.VerificationNotes = null;
        payment.UpdatedAt = DateTime.UtcNow;
        return await SavePaymentAsync();
    }

    /// <summary>
    /// Staff verification of submitted evidence. Approval requires the staff member to enter the amount
    /// actually received; it must satisfy PaymentRules (100% online / >= 20% cash). Nothing is marked paid otherwise.
    /// </summary>
    public async Task<(bool Success, string? Error)>
        VerifyOnlinePaymentAsync(int appointmentId, bool approved, decimal? amountReceived,
                                 string? verificationNotes, string receptionistUserId, string receptionistName)
    {
        var payment = await LoadPaymentWithPeople(appointmentId);
        if (payment == null) return (false, "Payment record not found.");
        if (payment.Status != AppointmentPaymentStatus.PendingVerification)
            return (false, "This payment is not pending verification.");

        var appointment = payment.Appointment;
        if (approved)
        {
            var invalid = PaymentRules.ValidateReceivedAmount(amountReceived ?? 0m, payment.DepositAmount, payment.TotalFee, payment.PaymentMethod);
            if (invalid != null) return (false, invalid);
            if (appointment.Status != AppointmentStatus.Pending)
                return (false, "The appointment is no longer pending, so this payment cannot be approved.");

            var schedule = appointment.DoctorSchedule;
            var conflicting = await _db.Appointments
                .Where(a => a.DoctorScheduleId == schedule.Id && a.Id != appointment.Id
                         && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.CheckedIn || a.Status == AppointmentStatus.Completed))
                .Select(a => new { a.StartTime, a.EndTime }).ToListAsync();
            if (conflicting.Any(x => appointment.StartTime < x.EndTime && appointment.EndTime > x.StartTime))
                return (false, "The requested time slot is no longer available. Nothing was marked as paid; reject this request and ask the patient to rebook.");

            payment.AmountPaid = amountReceived!.Value;
            payment.Status = PaymentRules.StatusAfterAdvance(payment.AmountPaid, payment.TotalFee);
            payment.IsDepositPaid = true;
            payment.DepositPaidAt = DateTime.UtcNow;
            payment.DepositRecordedByUserId = receptionistUserId;
            appointment.Status = AppointmentStatus.Confirmed;
            appointment.ConsultationFee = payment.TotalFee;
            appointment.ReviewedByUserId = receptionistUserId;
            appointment.ReviewedAt = DateTime.UtcNow;
            appointment.UpdatedAt = DateTime.UtcNow;
            schedule.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(verificationNotes))
                return (false, "Please give the reason for rejecting this payment.");
            payment.Status = AppointmentPaymentStatus.Rejected;
        }
        payment.VerifiedByUserId = receptionistUserId;
        payment.VerifiedAt = DateTime.UtcNow;
        payment.VerificationNotes = verificationNotes;
        payment.UpdatedAt = DateTime.UtcNow;

        var (ok, err) = await SavePaymentAsync();
        if (!ok) return (false, err);

        var patient = appointment.Patient;
        var doctorName = $"Dr. {appointment.Doctor.User.FullName}";
        var apptDate = appointment.DoctorSchedule.ScheduleDate;
        if (approved)
        {
            await DispatchPaymentAudit(payment, appointment, patient, payment.AmountPaid, receptionistUserId);
            await _dispatcher.DispatchAsync(new AppointmentApprovedEvent
            {
                AppointmentId = appointmentId, AppointmentNumber = appointment.AppointmentNumber,
                PatientUserId = patient.UserId, PatientName = patient.User.FullName,
                DoctorUserId = appointment.Doctor.UserId, DoctorName = doctorName,
                ApprovedByUserId = receptionistUserId, ApprovedByName = receptionistName,
                AppointmentDate = apptDate, StartTime = appointment.StartTime, ConsultationFee = payment.TotalFee
            });
        }
        else
        {
            await _dispatcher.DispatchAsync(new AppointmentRejectedEvent
            {
                AppointmentId = appointmentId, AppointmentNumber = appointment.AppointmentNumber,
                PatientUserId = patient.UserId, PatientName = patient.User.FullName, DoctorName = doctorName,
                RejectedByUserId = receptionistUserId, RejectedByName = receptionistName,
                Reason = $"Payment rejected: {verificationNotes}", AppointmentDate = apptDate, StartTime = appointment.StartTime
            });
        }
        return (true, null);
    }

    public async Task<AppointmentPayment?> GetPaymentAsync(int appointmentId)
        => await _db.AppointmentPayments
            .Include(p => p.BankAccount)
            .Where(p => p.AppointmentId == appointmentId)
            .FirstOrDefaultAsync();

    public async Task<IList<AppointmentListItemViewModel>> GetPendingVerificationsAsync()
    {
        return await BuildListQuery(
            _db.Appointments.Where(a =>
                _db.AppointmentPayments.Any(p =>
                    p.AppointmentId == a.Id &&
                    p.Status == AppointmentPaymentStatus.PendingVerification)));
    }

    public async Task<IList<BankAccount>> GetActiveBankAccountsAsync()
        => await _db.BankAccounts
            .Where(b => b.IsActive)
            .OrderBy(b => b.BankName)
            .ToListAsync();

    private async Task<IList<AppointmentListItemViewModel>> BuildListQuery(
        IQueryable<Appointment> query)
    {
        var list = await query
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.MedicalService)
            .Include(a => a.DoctorSchedule)
            .OrderByDescending(a => a.DoctorSchedule.ScheduleDate)
                .ThenBy(a => a.StartTime)
            .Select(a => new AppointmentListItemViewModel
            {
                Id                = a.Id,
                AppointmentNumber = a.AppointmentNumber,
                Status            = a.Status,
                PatientName       = a.Patient.User.FirstName + " " + a.Patient.User.LastName,
                DoctorName        = "Dr. " + a.Doctor.User.FirstName + " " + a.Doctor.User.LastName,
                ServiceName       = a.MedicalService.Name,
                Date              = a.DoctorSchedule.ScheduleDate,
                StartTime         = a.StartTime,
                EndTime           = a.EndTime,
                ReasonForVisit    = a.ReasonForVisit ?? "",
                CreatedAt         = a.CreatedAt,
                NeedsAttention    = a.NeedsAttention,
                ConsultationFee   = a.ConsultationFee,
                PaymentStatus     = _db.AppointmentPayments
                                       .Where(p => p.AppointmentId == a.Id)
                                       .Select(p => (AppointmentPaymentStatus?)p.Status)
                                       .FirstOrDefault(),
                PaymentMethod     = _db.AppointmentPayments
                                       .Where(p => p.AppointmentId == a.Id)
                                       .Select(p => (AppointmentPaymentMethod?)p.PaymentMethod)
                                       .FirstOrDefault(),
                TransactionReference = _db.AppointmentPayments
                                          .Where(p => p.AppointmentId == a.Id)
                                          .Select(p => p.TransactionReference)
                                          .FirstOrDefault()
            })
            .ToListAsync();

        // Post-process in memory: the 3-hour patient change cutoff flag.
        // Exactly 3 hours remaining is WITHIN the cutoff (<=).
        var cutoff = TimeSpan.FromHours(AppointmentService.PatientChangeCutoffHours);
        var now    = _clock.ClinicNow();
        foreach (var item in list)
        {
            item.WithinChangeCutoff =
                item.Date.ToDateTime(item.StartTime) - now <= cutoff;
        }
        return list;
    }
}

using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Appointments;
using ClinicAppointmentSystem.ViewModels.Receptionist;
using ClinicAppointmentSystem.ViewModels.Scheduling;
using ClinicAppointmentSystem.ViewModels.TriageNurse;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Receptionist-facing pages:
///  - Book appointments on behalf of patients
///  - Check patients in
///  - View daily schedule per doctor
///  - Cancel appointments on behalf of patients
/// All actions require the "Receptionist" role.
/// </summary>
[Authorize(Roles = "Receptionist")]
public class ReceptionistController : Controller
{
    private readonly IAppointmentService  _appointments;
    private readonly ISchedulingService   _scheduling;
    private readonly ITriageNurseService  _nurseService;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IEventDispatcher _dispatcher;
    private readonly IRegistrationService _registration;
    private readonly IEmailSender _emailSender;

    public ReceptionistController(
        IAppointmentService  appointments,
        ISchedulingService   scheduling,
        ITriageNurseService  nurseService,
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IEventDispatcher dispatcher,
        IRegistrationService registration,
        IEmailSender emailSender)
    {
        _registration = registration;
        _emailSender  = emailSender;
        _appointments = appointments;
        _scheduling   = scheduling;
        _nurseService = nurseService;
        _db           = db;
        _userManager  = userManager;
        _dispatcher   = dispatcher;
    }

    // ── DASHBOARD ─────────────────────────────────────────────────────────────

    public async Task<IActionResult> Index()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        // Show all doctors' appointments for today
        var todayAll = await _appointments.GetAllUpcomingAsync();
        var todayList = todayAll
            .Where(a => a.Date == today)
            .OrderBy(a => a.StartTime)
            .ToList();

        ViewBag.Today = today;
        return View(todayList);
    }

    // ── EARLY SLOT-RELEASE REVIEW ──────────────────────────────────────────────

    /// <summary>
    /// Doctor-raised early slot-release requests: the doctor finished (or
    /// checked a patient in) before the scheduled end time, and the unused
    /// portion of the slot may be freed — but ONLY after explicit receptionist
    /// approval. Rejection keeps the original reservation.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> EarlyReleases()
    {
        var list = await _appointments.GetEarlyReleaseRequestsAsync();
        return View(list);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveEarlyRelease(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var name   = User.Identity?.Name ?? "Receptionist";

        var (success, error) = await _appointments.ApproveEarlyReleaseAsync(id, userId, name);
        if (!success) TempData["Error"] = error;
        else          TempData["Success"] =
            "Release approved. The unused portion of the appointment time is now available for booking.";
        return RedirectToAction(nameof(EarlyReleases));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectEarlyRelease(int id, string reason)
    {
        var userId = _userManager.GetUserId(User)!;
        var name   = User.Identity?.Name ?? "Receptionist";

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "A rejection reason is required.";
            return RedirectToAction(nameof(EarlyReleases));
        }

        var (success, error) = await _appointments.RejectEarlyReleaseAsync(id, reason, userId, name);
        if (!success) TempData["Error"] = error;
        else          TempData["Success"] = "Release rejected. The original appointment time stays reserved.";
        return RedirectToAction(nameof(EarlyReleases));
    }

    // ── BOOK ON BEHALF OF PATIENT ─────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> Book()
    {
        var vm = new BookAppointmentViewModel();
        await PopulateBookingListsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Book(BookAppointmentViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            await PopulateBookingListsAsync(vm);
            return View(vm);
        }

        if (string.IsNullOrEmpty(vm.PatientUserId))
        {
            ModelState.AddModelError(nameof(vm.PatientUserId), "Please select a patient.");
            await PopulateBookingListsAsync(vm);
            return View(vm);
        }

        var userId = _userManager.GetUserId(User)!;
        var (success, error, appointmentId) = await _appointments.BookAsync(vm, userId, bookedByStaff: true);

        if (!success)
        {
            ModelState.AddModelError(string.Empty, error!);
            await PopulateBookingListsAsync(vm);
            return View(vm);
        }

        TempData["Success"] = "Appointment booked successfully!";
        return RedirectToAction(nameof(Details), new { id = appointmentId });
    }

    // ── DAILY SCHEDULE ────────────────────────────────────────────────────────

    public async Task<IActionResult> DailySchedule(int? doctorId, string? date)
    {
        var targetDate = date != null && DateOnly.TryParse(date, out var d)
            ? d : DateOnly.FromDateTime(DateTime.Today);

        IList<AppointmentListItemViewModel> list = [];

        if (doctorId.HasValue)
            list = await _appointments.GetDailyScheduleAsync(doctorId.Value, targetDate);

        ViewBag.DoctorList   = await GetDoctorSelectListAsync();
        ViewBag.SelectedDate = targetDate;
        ViewBag.DoctorId     = doctorId;

        return View(list);
    }

    // ── DETAILS + CHECK IN ────────────────────────────────────────────────────

    public async Task<IActionResult> Details(int id)
    {
        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();
        return View(details);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(int id, string? notes)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error) = await _appointments.CheckInAsync(id, notes, userId);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Patient checked in successfully.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── AJAX CHECK-IN (no page reload) ──────────────────────────────────────
    // Server-side role check: [Authorize(Roles = "Receptionist")] on the class.
    // Anti-forgery token required by [ValidateAntiForgeryToken].
    // Returns JSON so the JS updates the row in place without a full reload.

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckInAjax(int id, string? notes)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error) = await _appointments.CheckInAsync(id, notes, userId);

        return Json(new { success, error });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error) = await _appointments.CancelAsync(id, userId, reason, isStaff: true);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Appointment cancelled.";

        return RedirectToAction(nameof(Index));
    }

    // ── AJAX: same slot helpers as PatientController ──────────────────────────

    [HttpGet]
    public async Task<IActionResult> GetAvailableSlots(int doctorId, string date, int serviceDuration = 30)
    {
        if (!DateOnly.TryParse(date, out var d) || serviceDuration < 5 || serviceDuration > 480) return BadRequest();
        var times = await _scheduling.GetAvailableStartTimesAsync(doctorId, d, serviceDuration);
        return Json(times.Select(t => new
        {
            startTime = t.StartTime.ToString("HH:mm"),
            endTime   = t.EndTime.ToString("HH:mm"),
            label     = $"{t.StartTime:HH:mm} – {t.EndTime:HH:mm}"
        }));
    }

    // ── REGISTER NEW PATIENT ──────────────────────────────────────────────────
    // Receptionists create a patient account with a generated temporary password.
    // The password is shown ONCE on the confirmation page and never stored in
    // cleartext after that — Identity stores only the hash.

    [HttpGet]
    public IActionResult RegisterPatient() => View(new RegisterPatientViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterPatient(RegisterPatientViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        if (await _userManager.FindByEmailAsync(vm.Email) != null)
        {
            ModelState.AddModelError("Email", "An account with this email already exists.");
            return View(vm);
        }

        var phone = ClinicAppointmentSystem.ViewModels.Account.InputPatterns.NormalizePhone(vm.PhoneNumber);
        if (await _db.Users.AnyAsync(u => u.PhoneNumber == phone))
        {
            ModelState.AddModelError("PhoneNumber", "This phone number is already registered.");
            return View(vm);
        }

        // No usable password is ever created or shown. The account starts inactive-by-email: the patient
        // activates it through an e-mailed link (which also proves they own the address).
        var randomPassword = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)) + "aA1!";
        var user = new ApplicationUser
        {
            UserName       = vm.Email.Trim(),
            Email          = vm.Email.Trim(),
            FirstName      = vm.FirstName.Trim(),
            MiddleName     = vm.MiddleName.Trim(),
            LastName       = vm.LastName.Trim(),
            DateOfBirth    = vm.DateOfBirth,
            Gender         = vm.Gender,
            PhoneNumber    = phone,
            EmailConfirmed = false,
            IsActive       = true,
            CreatedAt      = DateTime.UtcNow
        };

        var strategy = _db.Database.CreateExecutionStrategy();
        string? failure = null;
        await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync();
            var result = await _userManager.CreateAsync(user, randomPassword);
            if (!result.Succeeded) { failure = string.Join(" ", result.Errors.Select(e => e.Description)); return; }
            await _userManager.AddToRoleAsync(user, SeedData.PatientRole);
            _db.PatientProfiles.Add(new PatientProfile
            {
                UserId                       = user.Id,
                PatientNumber                = await _registration.NextPatientNumberAsync(),
                BloodType                    = vm.BloodType,
                Allergies                    = vm.Allergies,
                ChronicConditions            = vm.ChronicConditions,
                CurrentMedications           = vm.CurrentMedications,
                EmergencyContactName         = vm.EmergencyContactName,
                EmergencyContactRelationship = vm.EmergencyContactRelationship,
                EmergencyContactPhone        = vm.EmergencyContactPhone,
                Address                      = vm.Address,
                CreatedAt                    = DateTime.UtcNow
            });
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_AspNetUsers_PhoneNumber") == true)
            { failure = "This phone number is already registered."; return; }
            await tx.CommitAsync();
        });
        if (failure != null)
        {
            ModelState.AddModelError("", failure);
            return View(vm);
        }

        // Audit: attributed to the receptionist, not the new patient.
        await _dispatcher.DispatchAsync(new UserRegisteredEvent
        {
            UserId             = user.Id,
            FullName           = user.FullName,
            Email              = user.Email!,
            RegisteredByUserId = _userManager.GetUserId(User)
        });

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var link  = Url.Action("ResetPassword", "Account", new { email = user.Email, token }, Request.Scheme)!;
        var sent  = await _emailSender.SendPasswordLinkEmailAsync(user.Email!, user.FullName, link, isActivation: true);

        TempData["NewPatientName"]   = user.FullName;
        TempData["NewPatientEmail"]  = user.Email;
        TempData["ActivationSent"]   = sent;
        return RedirectToAction(nameof(RegisterPatientConfirm));
    }

    [HttpGet]
    public IActionResult RegisterPatientConfirm()
    {
        // Guard: only reachable immediately after registration.
        if (TempData["NewPatientEmail"] == null)
            return RedirectToAction(nameof(Index));

        // Keep the TempData values accessible in the view (peeked so the redirect
        // to Index won't carry them forward).
        ViewBag.PatientName     = TempData["NewPatientName"];
        ViewBag.PatientEmail    = TempData["NewPatientEmail"];
        ViewBag.ActivationSent  = TempData["ActivationSent"] as bool? ?? false;
        return View();
    }

    // ── APPOINTMENT REQUESTS (unified: pending approval + pending verification) ──

    [HttpGet]
    public async Task<IActionResult> AppointmentRequests()
    {
        var list = await _appointments.GetAllPendingActionsAsync();
        return View(list);
    }

    // Keep old routes as redirects so any existing bookmarks still work
    [HttpGet]
    public IActionResult PendingApprovals() =>
        RedirectToAction(nameof(AppointmentRequests));

    [HttpGet]
    public IActionResult PendingVerifications() =>
        RedirectToAction(nameof(AppointmentRequests));

    [HttpGet]
    public async Task<IActionResult> ReviewAppointment(int id)
    {
        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();

        var fee = await _appointments.GetConsultationFeeAsync(
            (await _db.Appointments.FindAsync(id))!.DoctorProfileId,
            details.AppointmentType,
            details.SelectedPaymentMethod);

        var payment = await _appointments.GetPaymentAsync(id);

        var vm = new AppointmentApprovalViewModel
        {
            Details         = details,
            ConsultationFee = fee ?? 0m,
            Payment         = payment
        };
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveAppointment(int id, decimal consultationFee)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Receptionist";

        var (success, error) = await _appointments.ApproveAsync(id, consultationFee, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Appointment approved and patient notified.";

        return RedirectToAction(nameof(AppointmentRequests));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectAppointment(int id, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "A reason is required to reject an appointment.";
            return RedirectToAction(nameof(ReviewAppointment), new { id });
        }

        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Receptionist";

        var (success, error) = await _appointments.RejectAsync(id, reason, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Appointment declined and patient notified.";

        return RedirectToAction(nameof(AppointmentRequests));
    }

    // ── PAYMENT RECORDING ─────────────────────────────────────────────────────

    // ── Cash deposit (20%) ───────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> RecordDeposit(int id)
    {
        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();

        var payment = await _appointments.GetPaymentAsync(id);
        if (payment == null)
            return RedirectToAction(nameof(ReviewAppointment), new { id });

        ViewBag.Details = details;
        ViewBag.Payment = payment;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordDeposit(int id, decimal amountPaid, string? notes)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error) = await _appointments.RecordCashDepositAsync(
            id, amountPaid, userId, notes);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] =
                "Cash deposit recorded. You can now approve the appointment.";

        return RedirectToAction(nameof(ReviewAppointment), new { id });
    }

    // ── Remaining cash payment (80%) ─────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> RecordRemainingPayment(int id)
    {
        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();

        var payment = await _appointments.GetPaymentAsync(id);
        ViewBag.Details = details;
        ViewBag.Payment = payment;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordRemainingPayment(int id, decimal amountPaid, string? notes)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error) = await _appointments.RecordRemainingPaymentAsync(
            id, amountPaid, userId, notes);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Remaining payment recorded.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── Online payment verification queue (redirects to unified page) ──────────

    [HttpGet]
    public async Task<IActionResult> VerifyPayment(int id)
    {
        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();

        var payment = await _appointments.GetPaymentAsync(id);
        if (payment == null) return NotFound();

        ViewBag.Details = details;
        ViewBag.Payment = payment;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyPayment(int id, bool approved, decimal? amountReceived, string? verificationNotes)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Receptionist";

        var (success, error) = await _appointments.VerifyOnlinePaymentAsync(
            id, approved, amountReceived, verificationNotes, userId, name);

        if (!success)
            TempData["Error"] = error;
        else if (approved)
            TempData["Success"] =
                "Payment verified and appointment confirmed. The patient and doctor have been notified.";
        else
            TempData["Success"] = "Payment rejected. The patient has been notified and can resubmit.";

        return RedirectToAction(nameof(AppointmentRequests));
    }

    // ── Legacy RecordPayment (kept for backward-compat receipt access) ───────

    [HttpGet]
    public async Task<IActionResult> RecordPayment(int id)
    {
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> PaymentReceipt(int id)
    {
        var payment = await _db.AppointmentPayments
            .Include(p => p.Appointment)
                .ThenInclude(a => a.Patient).ThenInclude(p => p.User)
            .Include(p => p.Appointment)
                .ThenInclude(a => a.Doctor).ThenInclude(d => d.User)
            .Include(p => p.Appointment)
                .ThenInclude(a => a.DoctorSchedule)
            .Include(p => p.Appointment)
                .ThenInclude(a => a.MedicalService)
            .Include(p => p.BankAccount)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (payment == null) return NotFound();
        return View(payment);
    }

    // AJAX: get consultation fee for a doctor + appointment type + payment method
    [HttpGet]
    public async Task<IActionResult> GetFeePreview(int doctorProfileId, int appointmentType,
        int paymentMethod = 0)
    {
        var fee = await _appointments.GetConsultationFeeAsync(
            doctorProfileId,
            (AppointmentType)appointmentType,
            (AppointmentPaymentMethod)paymentMethod);
        return Json(new { fee = fee ?? 0m, found = fee.HasValue });
    }

    // ── NURSE ASSIGNMENT ──────────────────────────────────────────────────────
    // Receptionist views patients awaiting nurse assignment, picks an available
    // nurse, and assigns the case. This is a SEPARATE responsibility from doctor
    // assignment — the nurse does triage assessment, then the case enters the
    // doctor queue.

    [HttpGet]
    public async Task<IActionResult> NurseAssignment()
    {
        var awaiting = await _nurseService.GetAwaitingNurseAsync();
        var nurses   = await _nurseService.GetAssignableNursesAsync();

        var vm = new ReceptionistNurseAssignmentViewModel
        {
            AwaitingPatients = awaiting,
            AvailableNurses   = nurses
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignNurse(int caseId, int nurseProfileId)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Receptionist";

        var (success, error) = await _nurseService.AssignNurseAsync(caseId, nurseProfileId, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Patient assigned to nurse. The nurse has been notified.";

        return RedirectToAction(nameof(NurseAssignment));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReassignNurse(int caseId, int newNurseProfileId, string reason)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Receptionist";

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "A reason is required to reassign a nurse.";
            return RedirectToAction(nameof(NurseAssignment));
        }

        var (success, error) = await _nurseService.ReassignNurseAsync(caseId, newNurseProfileId, reason, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Case reassigned to a different nurse. Both nurses have been notified.";

        return RedirectToAction(nameof(NurseAssignment));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReleaseNurse(int caseId, string reason)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Receptionist";

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "A reason is required to release a nurse assignment.";
            return RedirectToAction(nameof(NurseAssignment));
        }

        var (success, error) = await _nurseService.ReleaseNurseAsync(caseId, reason, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Nurse assignment released. The patient is back in the assignment pool.";

        return RedirectToAction(nameof(NurseAssignment));
    }

    // ── AJAX: nurse assignment partial ─────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> NurseAssignmentPartial()
    {
        var awaiting = await _nurseService.GetAwaitingNurseAsync();
        var nurses   = await _nurseService.GetAssignableNursesAsync();

        var vm = new ReceptionistNurseAssignmentViewModel
        {
            AwaitingPatients = awaiting,
            AvailableNurses   = nurses
        };
        return PartialView("_NurseAssignmentPanel", vm);
    }

    // ── HELPERS ───────────────────────────────────────────────────────────────

    private async Task PopulateBookingListsAsync(BookAppointmentViewModel vm)
    {
        vm.DepartmentList = await _db.Departments
            .Where(d => d.IsActive).OrderBy(d => d.Name)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToListAsync();

        vm.DoctorList = await _db.DoctorProfiles
            .Include(d => d.User).Where(d => d.IsActive).OrderBy(d => d.User.LastName)
            .Select(d => new SelectListItem(
                $"Dr. {d.User.FirstName} {d.User.LastName} ({d.Specialization})",
                d.Id.ToString()))
            .ToListAsync();

        vm.ServiceList = await _db.MedicalServices
            .Where(s => s.IsActive).OrderBy(s => s.Name)
            .Select(s => new SelectListItem(
                $"{s.Name} ({s.DurationMinutes} min)",
                s.Id.ToString()))
            .ToListAsync();

        // Patients list — Receptionist picks the patient
        vm.PatientList = await _db.PatientProfiles
            .Include(p => p.User).OrderBy(p => p.User.LastName)
            .Select(p => new SelectListItem(
                $"{p.User.FirstName} {p.User.LastName} ({p.User.Email})",
                p.UserId))
            .ToListAsync();

        // Start times are populated via AJAX (GetAvailableSlots endpoint)
    }

    private async Task<List<SelectListItem>> GetDoctorSelectListAsync()
    {
        return await _db.DoctorProfiles
            .Include(d => d.User).Where(d => d.IsActive).OrderBy(d => d.User.LastName)
            .Select(d => new SelectListItem(
                $"Dr. {d.User.FirstName} {d.User.LastName}",
                d.Id.ToString()))
            .ToListAsync();
    }
}

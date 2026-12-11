using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Patient-facing pages: dashboard, appointment booking, viewing and cancelling own appointments.
/// All actions require the "Patient" role.
/// </summary>
[Authorize(Roles = "Patient")]
public class PatientController : Controller
{
    private readonly IAppointmentService  _appointments;
    private readonly ISchedulingService   _scheduling;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPaymentEvidenceStorage _evidence;
    private readonly IConsultationService _consultations;

    public PatientController(
        IAppointmentService  appointments,
        ISchedulingService   scheduling,
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IPaymentEvidenceStorage evidence,
        IConsultationService consultations)
    {
        _consultations = consultations;
        _evidence     = evidence;
        _appointments = appointments;
        _scheduling   = scheduling;
        _db           = db;
        _userManager  = userManager;
    }

    // ── DASHBOARD ─────────────────────────────────────────────────────────────

    public async Task<IActionResult> Index()
    {
        var userId = _userManager.GetUserId(User)!;
        var upcoming = await _appointments.GetPatientAppointmentsAsync(userId);
        // Show only upcoming (not cancelled/completed) on the dashboard
        var dashboard = upcoming
            .Where(a => a.Status != AppointmentStatus.Cancelled
                     && a.Status != AppointmentStatus.Completed
                     && a.Status != AppointmentStatus.NoShow)
            .ToList();
        return View(dashboard);
    }

    // ── MY APPOINTMENTS ───────────────────────────────────────────────────────

    public async Task<IActionResult> MyAppointments()
    {
        var userId = _userManager.GetUserId(User)!;
        var list = await _appointments.GetPatientAppointmentsAsync(userId);
        return View(list);
    }

    // ── BOOK: Step 1 — choose department & doctor ─────────────────────────────

    [HttpGet]
    public async Task<IActionResult> Book()
    {
        var vm = new BookAppointmentViewModel();
        await PopulateBookingListsAsync(vm);

        // Auto-retrieve patient information from the authenticated user
        var userId = _userManager.GetUserId(User)!;
        var profile = await _db.PatientProfiles
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == userId);

        if (profile != null)
        {
            vm.PatientProfileId    = profile.Id;
            vm.PatientDisplayName  = profile.User.FullName;
            vm.PatientPhoneNumber  = profile.User.PhoneNumber;
            vm.PatientDateOfBirth  = profile.User.DateOfBirth;
            vm.PatientGender       = profile.User.Gender;

            // Pre-fill medical info from profile
            vm.MedicalConditions   = profile.ChronicConditions;
            vm.CurrentMedications   = profile.CurrentMedications;
            vm.AllergyNotes        = profile.Allergies;
        }

        // Load active bank accounts for online payment section
        vm.ActiveBankAccounts = await _appointments.GetActiveBankAccountsAsync();

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Book(BookAppointmentViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            await PopulateBookingListsAsync(vm);
            await PopulatePatientInfoAsync(vm);
            return View(vm);
        }

        var userId = _userManager.GetUserId(User)!;
        var (success, error, appointmentId) = await _appointments.BookAsync(vm, userId);

        if (!success)
        {
            ModelState.AddModelError(string.Empty, error!);
            await PopulateBookingListsAsync(vm);
            await PopulatePatientInfoAsync(vm);
            return View(vm);
        }

        TempData["Success"] = vm.PaymentMethod == AppointmentPaymentMethod.Online
            ? "Appointment request submitted with online payment evidence. The receptionist will verify your payment."
            : "Appointment request submitted with deposit receipt. The receptionist will verify your deposit and confirm your appointment.";

        return RedirectToAction(nameof(Details), new { id = appointmentId });
    }

    // ── DETAILS ───────────────────────────────────────────────────────────────

    public async Task<IActionResult> Details(int id)
    {
        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();

        // Ownership: patient may only see their own appointment details
        var userId = _userManager.GetUserId(User)!;
        var profile = await _db.PatientProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile == null) return Forbid();

        var raw = await _db.Appointments.FindAsync(id);
        if (raw == null || raw.PatientProfileId != profile.Id) return Forbid();

        ViewBag.HasConsultation = await _db.Consultations.AnyAsync(c => c.AppointmentId == id && c.IsFinalized);
        return View(details);
    }

    // ── CONSULTATION SUMMARY (read-only, finalized records of the patient's own appointments) ──

    [HttpGet]
    public async Task<IActionResult> Consultation(int id)
    {
        var vm = await _consultations.GetFinalizedForPatientAsync(id, _userManager.GetUserId(User)!);
        if (vm == null) return NotFound();
        return View(vm);
    }

    // ── CANCEL ────────────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error) = await _appointments.CancelAsync(id, userId, reason, isStaff: false);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Appointment cancelled.";

        return RedirectToAction(nameof(MyAppointments));
    }

    // ── RESCHEDULE ────────────────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> Reschedule(int id)
    {
        var userId  = _userManager.GetUserId(User)!;
        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();

        // 3-hour lockout: patients cannot even open the reschedule form when
        // 3 hours or less remain before the start (exactly 3 hours included).
        if (details.WithinChangeCutoff)
        {
            TempData["Error"] = ClinicAppointmentSystem.Services.AppointmentService.PatientChangeCutoffMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var profile = await _db.PatientProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        var raw     = await _db.Appointments.FindAsync(id);
        if (raw == null || profile == null || raw.PatientProfileId != profile.Id)
            return Forbid();

        // Build a booking VM pre-filled with the same doctor/service
        var vm = new BookAppointmentViewModel
        {
            DoctorProfileId  = raw.DoctorProfileId,
            MedicalServiceId = raw.MedicalServiceId,
            ReasonForVisit   = raw.ReasonForVisit ?? ""
        };
        await PopulateBookingListsAsync(vm);

        ViewBag.OldAppointmentId = id;
        ViewBag.CurrentDetails   = details;
        ViewBag.ServiceDuration  = await _db.MedicalServices.Where(m => m.Id == raw.MedicalServiceId).Select(m => m.DurationMinutes).FirstOrDefaultAsync();
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reschedule(int oldId, BookAppointmentViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            await PopulateBookingListsAsync(vm);
            ViewBag.OldAppointmentId = oldId;
            ViewBag.ServiceDuration  = await _db.MedicalServices.Where(m => m.Id == vm.MedicalServiceId).Select(m => m.DurationMinutes).FirstOrDefaultAsync();
            return View(vm);
        }

        var userId = _userManager.GetUserId(User)!;
        var (success, error, newId) =
            await _appointments.RescheduleAsync(oldId, vm.StartTime, userId,
                vm.AppointmentDate == default ? null : vm.AppointmentDate);

        if (!success)
        {
            TempData["Error"] = error;
            await PopulateBookingListsAsync(vm);
            ViewBag.OldAppointmentId = oldId;
            ViewBag.ServiceDuration  = await _db.MedicalServices.Where(m => m.Id == vm.MedicalServiceId).Select(m => m.DurationMinutes).FirstOrDefaultAsync();
            return View(vm);
        }

        TempData["Success"] = "Appointment rescheduled successfully.";
        return RedirectToAction(nameof(Details), new { id = newId });
    }

    // ── AJAX: get consultation fee for a doctor + appointment type ────────────

    [HttpGet]
    public async Task<IActionResult> GetFeePreview(int doctorProfileId, int appointmentType,
        int paymentMethod = 0)
    {
        var fee = await _appointments.GetConsultationFeeAsync(
            doctorProfileId,
            (AppointmentType)appointmentType,
            (AppointmentPaymentMethod)paymentMethod);

        decimal deposit   = 0m;
        decimal remaining = 0m;
        if (fee.HasValue)
        {
            deposit   = paymentMethod == (int)AppointmentPaymentMethod.Cash
                ? Math.Round(fee.Value * 0.20m, 2)
                : fee.Value;
            remaining = fee.Value - deposit;
        }

        return Json(new
        {
            fee       = fee ?? 0m,
            found     = fee.HasValue,
            deposit,
            remaining
        });
    }

    // ── Submit online payment evidence (Patient) ──────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitPaymentEvidence(int id,
        string transactionReference,
        IFormFile? evidenceFile)
    {
        var userId = _userManager.GetUserId(User)!;

        if (string.IsNullOrWhiteSpace(transactionReference))
        {
            TempData["Error"] = "Transaction reference number is required.";
            return RedirectToAction(nameof(Details), new { id });
        }

        string? filePath = null;
        string? fileName = null;
        if (evidenceFile != null && evidenceFile.Length > 0)
        {
            var (stored, uploadError) = await _evidence.SaveAsync(evidenceFile);   // validates real file signature + size
            if (stored == null)
            {
                TempData["Error"] = uploadError;
                return RedirectToAction(nameof(Details), new { id });
            }
            filePath = stored;
            fileName = Path.GetFileName(evidenceFile.FileName);
            if (fileName.Length > 200) fileName = fileName[..200];
        }

        var (success, error) = await _appointments.SubmitOnlinePaymentEvidenceAsync(
            id, transactionReference, filePath, fileName, userId);

        if (!success && filePath != null) _evidence.Delete(filePath);
        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Payment evidence submitted. Your appointment is awaiting verification.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── AJAX: get bank account details ────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> GetBankAccountDetails(int bankAccountId)
    {
        var bank = await _db.BankAccounts
            .Where(b => b.Id == bankAccountId && b.IsActive)
            .Select(b => new
            {
                b.BankName,
                b.AccountHolderName,
                b.AccountNumber,
                b.BranchName,
                b.PaymentInstructions
            })
            .FirstOrDefaultAsync();

        if (bank == null) return NotFound();
        return Json(bank);
    }

    [HttpGet]
    public async Task<IActionResult> GetAvailableSlots(int doctorId, string date, int serviceDuration = 30)
    {
        if (!DateOnly.TryParse(date, out var d))
            return BadRequest("Invalid date.");

        if (serviceDuration < 5 || serviceDuration > 480) return BadRequest("Invalid duration.");
        var times = await _scheduling.GetAvailableStartTimesAsync(doctorId, d, serviceDuration);
        var result = times.Select(t => new
        {
            startTime = t.StartTime.ToString("HH:mm"),
            endTime   = t.EndTime.ToString("HH:mm"),
            label     = $"{t.StartTime:HH:mm} – {t.EndTime:HH:mm}"
        });
        return Json(result);
    }

    // ── HELPER ────────────────────────────────────────────────────────────────

    private async Task PopulateBookingListsAsync(BookAppointmentViewModel vm)
    {
        vm.DepartmentList = await _db.Departments
            .Where(d => d.IsActive)
            .OrderBy(d => d.Name)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToListAsync();

        // Load all active doctors (filtered client-side by department via AJAX)
        vm.DoctorList = await _db.DoctorProfiles
            .Include(d => d.User)
            .Where(d => d.IsActive && d.User.IsActive)
            .OrderBy(d => d.User.LastName)
            .Select(d => new SelectListItem(
                $"Dr. {d.User.FirstName} {d.User.LastName} ({d.Specialization})",
                d.Id.ToString()))
            .ToListAsync();

        // Load all active services (filtered client-side by department via AJAX)
        vm.ServiceList = await _db.MedicalServices
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new SelectListItem(
                $"{s.Name} ({s.DurationMinutes} min)",
                s.Id.ToString()))
            .ToListAsync();

        // Start times are loaded via AJAX
    }

    /// <summary>
    /// Re-populates read-only patient info from the authenticated user's profile
    /// when the view is re-rendered (e.g. after a validation error).
    /// </summary>
    private async Task PopulatePatientInfoAsync(BookAppointmentViewModel vm)
    {
        var userId = _userManager.GetUserId(User)!;
        var profile = await _db.PatientProfiles
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == userId);

        if (profile != null)
        {
            vm.PatientProfileId   = profile.Id;
            vm.PatientDisplayName = profile.User.FullName;
            vm.PatientPhoneNumber = profile.User.PhoneNumber;
            vm.PatientDateOfBirth = profile.User.DateOfBirth;
            vm.PatientGender      = profile.User.Gender;
        }

        vm.ActiveBankAccounts = await _appointments.GetActiveBankAccountsAsync();
    }
}

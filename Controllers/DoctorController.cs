using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ClinicAppointmentSystem.Data;
namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Doctor-facing pages: dashboard, view appointments, update status, add notes.
/// All actions require the "Doctor" role.
/// </summary>
[Authorize(Roles = "Doctor")]
public class DoctorController : Controller
{
    private readonly IAppointmentService _appointments;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IConsultationService _consultations;
    private readonly IPhiAccessAudit _audit;

    public DoctorController(
        IAppointmentService appointments,
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IConsultationService consultations,
        IPhiAccessAudit audit)
    {
        _appointments = appointments;
        _db           = db;
        _userManager  = userManager;
        _consultations = consultations;
        _audit        = audit;
    }

    // ── DASHBOARD ─────────────────────────────────────────────────────────────

    public async Task<IActionResult> Index()
    {
        var profile = await GetDoctorProfileAsync();
        if (profile == null) return Forbid();

        var today       = DateOnly.FromDateTime(DateTime.Today);
        var todayAppts  = await _appointments.GetDailyScheduleAsync(profile.Id, today);

        ViewBag.DoctorName = $"Dr. {profile.User.FullName}";
        ViewBag.Today      = today;
        return View(todayAppts);
    }

    // ── MY APPOINTMENTS ───────────────────────────────────────────────────────

    public async Task<IActionResult> MyAppointments(string? filter = null)
    {
        var profile = await GetDoctorProfileAsync();
        if (profile == null) return Forbid();

        var all = await _appointments.GetDoctorAppointmentsAsync(profile.Id);

        // Optional status filter
        if (!string.IsNullOrEmpty(filter) &&
            Enum.TryParse<AppointmentStatus>(filter, out var status))
        {
            all = all.Where(a => a.Status == status).ToList();
        }

        ViewBag.CurrentFilter = filter;
        return View(all);
    }

    // ── DETAILS + update ─────────────────────────────────────────────────────

    public async Task<IActionResult> Details(int id)
    {
        var profile = await GetDoctorProfileAsync();
        if (profile == null) return Forbid();

        var details = await _appointments.GetDetailsAsync(id);
        if (details == null) return NotFound();

        // Ownership: only the assigned doctor can see full detail
        var raw = await _db.Appointments.FindAsync(id);
        if (raw == null || raw.DoctorProfileId != profile.Id) return Forbid();

        return View(details);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(AppointmentDetailsViewModel model)
    {
        var userId = _userManager.GetUserId(User)!;

        var (success, error) = await _appointments.UpdateStatusAsync(
            model.Id,
            model.NewStatus ?? model.Status,
            model.NewDoctorNotes,
            userId);

        if (!success)
            TempData["Error"] = error;
        else
        {
            TempData["Success"] = "Appointment updated successfully.";
            // Tell the doctor when their early finish was recorded as a REQUEST
            // (the time is NOT freed yet — the receptionist must approve).
            if (await _appointments.HasPendingEarlyReleaseAsync(model.Id))
                TempData["Info"] =
                    "Your early finish was recorded as a slot-release request. " +
                    "The unused time is only released after the receptionist approves it.";
        }

        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    // ── DAILY SCHEDULE ────────────────────────────────────────────────────────

    public async Task<IActionResult> DailySchedule(string? date)
    {
        var profile = await GetDoctorProfileAsync();
        if (profile == null) return Forbid();

        var targetDate = date != null && DateOnly.TryParse(date, out var d)
            ? d
            : DateOnly.FromDateTime(DateTime.Today);

        var list = await _appointments.GetDailyScheduleAsync(profile.Id, targetDate);
        ViewBag.SelectedDate = targetDate;
        return View(list);
    }

    // ── PATIENT SUMMARY ───────────────────────────────────────────────────────
    // A doctor may view a patient's summary ONLY if they have (or had) at least
    // one appointment with that patient. This limits information access to
    // patients who are clinically relevant to this doctor.

    public async Task<IActionResult> PatientSummary(string patientUserId)
    {
        var doctorProfile = await GetDoctorProfileAsync();
        if (doctorProfile == null)
        {
            return RedirectToAction("AccessDenied", "Account");
        }

        // Care-relationship check: this doctor has (or had) an appointment with the patient, or is/was the
        // treating doctor of one of the patient's emergency cases.
        var hasRelationship =
            await _db.Appointments.AnyAsync(a => a.DoctorProfileId == doctorProfile.Id &&
                                                 a.Patient.UserId  == patientUserId)
         || await _db.TriageCases.AnyAsync(t => t.AssignedDoctorProfileId == doctorProfile.Id &&
                                                t.Patient != null && t.Patient.UserId == patientUserId);

        if (!hasRelationship)
        {
            // Redirect to the Access Denied page so the user sees a friendly
            // message instead of a bare 403 status.
            return RedirectToAction("AccessDenied", "Account");
        }

        // Load patient user + profile
        var patient = await _db.PatientProfiles
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == patientUserId);

        if (patient == null) return NotFound();

        // Only appointments with THIS doctor, matched by patient id (not by name).
        var patientAppts = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.DoctorSchedule)
            .Include(a => a.MedicalService)
            .Where(a => a.DoctorProfileId == doctorProfile.Id &&
                        a.Patient.UserId  == patientUserId)
            .OrderByDescending(a => a.DoctorSchedule.ScheduleDate)
                .ThenByDescending(a => a.StartTime)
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
                NeedsAttention    = a.NeedsAttention
            })
            .ToListAsync();

        var vm = new ClinicAppointmentSystem.ViewModels.Doctor.PatientSummaryViewModel
        {
            PatientName          = patient.User.FullName,
            Email                = patient.User.Email ?? "",
            Gender               = patient.User.Gender,
            DateOfBirth          = patient.User.DateOfBirth,
            PhoneNumber          = patient.User.PhoneNumber,
            BloodType            = patient.BloodType,
            Allergies            = patient.Allergies,
            ChronicConditions    = patient.ChronicConditions,
            EmergencyContactName  = patient.EmergencyContactName,
            EmergencyContactPhone = patient.EmergencyContactPhone,
            Appointments         = patientAppts,
            Consultations        = await _consultations.GetHistoryForDoctorAsync(doctorProfile.Id, patientUserId)
        };

        await _audit.RecordAsync(User, "PhiView.PatientSummary", "PatientProfile", patient.Id.ToString(),
            $"Viewed patient summary of {patient.PatientNumber ?? patient.Id.ToString()}.");
        return View(vm);
    }

    // ── CONSULTATION RECORD ───────────────────────────────────────────────────
    // Only the assigned doctor can open/write it; the service re-checks ownership, status and finalization.

    [HttpGet]
    public async Task<IActionResult> Consultation(int appointmentId)
    {
        var vm = await _consultations.GetForDoctorAsync(appointmentId, _userManager.GetUserId(User)!);
        if (vm == null) return Forbid();
        await _audit.RecordAsync(User, "PhiView.Consultation", "Appointment", appointmentId.ToString(),
            $"Opened consultation record of appointment {vm.AppointmentNumber}.");
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveConsultation(ClinicAppointmentSystem.ViewModels.Doctor.ConsultationInput input, string submitAction)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please correct the highlighted fields (a field is too long or invalid).";
            return RedirectToAction(nameof(Consultation), new { appointmentId = input.AppointmentId });
        }
        var finalize = string.Equals(submitAction, "finalize", StringComparison.OrdinalIgnoreCase);
        var (ok, error) = await _consultations.SaveAsync(input, finalize, _userManager.GetUserId(User)!);
        if (ok) TempData["Success"] = finalize ? "Consultation finalized and locked." : "Draft saved.";
        else TempData["Error"] = error;
        return RedirectToAction(nameof(Consultation), new { appointmentId = input.AppointmentId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAddendum(int appointmentId, string text)
    {
        var user = await _userManager.GetUserAsync(User);
        var (ok, error) = await _consultations.AddAddendumAsync(appointmentId, text, user!.Id, "Dr. " + user.FullName);
        if (ok) TempData["Success"] = "Addendum added."; else TempData["Error"] = error;
        return RedirectToAction(nameof(Consultation), new { appointmentId });
    }

    // ── HELPER ────────────────────────────────────────────────────────────────

    private async Task<DoctorProfile?> GetDoctorProfileAsync()
    {
        var userId = _userManager.GetUserId(User)!;
        return await _db.DoctorProfiles
            .Include(d => d.User)
            .FirstOrDefaultAsync(d => d.UserId == userId);
    }
}

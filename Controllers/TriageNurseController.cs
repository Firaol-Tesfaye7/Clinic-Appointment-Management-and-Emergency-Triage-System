using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.TriageNurse;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Triage Nurse dashboard and assessment workflow.
/// Access restricted to the TriageNurse role for nurse-specific actions,
/// and Receptionist for assignment operations.
/// </summary>
[Authorize(Roles = "TriageNurse,Receptionist,Admin")]
public class TriageNurseController : Controller
{
    private readonly ITriageNurseService _nurseService;
    private readonly ITriageService _triage;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPhiAccessAudit _audit;

    public TriageNurseController(
        ITriageNurseService nurseService,
        ITriageService triage,
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IPhiAccessAudit audit)
    {
        _nurseService = nurseService;
        _triage       = triage;
        _db           = db;
        _userManager  = userManager;
        _audit        = audit;
    }

    // ── NURSE DASHBOARD (TriageNurse only) ───────────────────────────────────

    [Authorize(Roles = "TriageNurse")]
    public async Task<IActionResult> Index()
    {
        var userId = _userManager.GetUserId(User)!;
        var dashboard = await _nurseService.GetNurseDashboardAsync(userId);

        // Pass availability options for the dropdown
        ViewBag.AvailabilityOptions = Enum.GetValues<NurseAvailabilityStatus>()
            .Select(s => new SelectListItem(s.ToString(), ((int)s).ToString()))
            .ToList();

        return View(dashboard);
    }

    // ── ACCEPT ASSIGNMENT (TriageNurse only) ─────────────────────────────────

    [Authorize(Roles = "TriageNurse")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Accept(int caseId)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Nurse";

        var (success, error) = await _nurseService.AcceptAssignmentAsync(caseId, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Assignment accepted. You can now begin the triage assessment.";

        return RedirectToAction(nameof(Assessment), new { caseId });
    }

    // ── ASSESSMENT FORM (TriageNurse only) ────────────────────────────────────

    [Authorize(Roles = "TriageNurse")]
    [HttpGet]
    public async Task<IActionResult> Assessment(int caseId)
    {
        var userId = _userManager.GetUserId(User)!;

        // Load the case to populate the form
        var triageCase = await _db.TriageCases
            .Include(t => t.Patient).ThenInclude(p => p.User)
            .Include(t => t.AssignedNurse).ThenInclude(n => n.User)
            .FirstOrDefaultAsync(c => c.Id == caseId);

        if (triageCase == null) return NotFound();

        // Only the assigned nurse can access the assessment
        var nurse = await _db.NurseProfiles.FirstOrDefaultAsync(n => n.UserId == userId);
        if (nurse == null || triageCase.AssignedNurseProfileId != nurse.Id)
        {
            TempData["Error"] = "This case is not assigned to you.";
            return RedirectToAction(nameof(Index));
        }

        // Must be in WithNurse status (accepted)
        if (triageCase.Status != TriageCaseStatus.WithNurse)
        {
            TempData["Error"] = "You must accept this assignment before recording the assessment.";
            return RedirectToAction(nameof(Index));
        }

        // PHI access audit — the nurse is opening clinical patient data
        // (vitals, symptoms, history), mirroring the doctor's Details audit.
        var auditUser = await _userManager.GetUserAsync(User);
        await _audit.RecordAsync(User, "PhiView.TriageAssessment", "TriageCase", caseId.ToString(),
            $"Nurse {auditUser?.FullName ?? "unknown"} opened the triage assessment for case {triageCase.CaseNumber}.");

        // Load vital history
        var vitalHistory = await _triage.GetVitalHistoryAsync(caseId);

        var vm = new TriageAssessmentViewModel
        {
            CaseId            = caseId,
            CaseNumber        = triageCase.CaseNumber,
            PatientName       = triageCase.DisplayName,
            ChiefComplaint    = triageCase.ChiefComplaint,
            Symptoms          = triageCase.Symptoms,
            TemperatureCelsius = triageCase.TemperatureCelsius,
            PulseRate         = triageCase.PulseRate,
            BloodPressureSystolic = triageCase.BloodPressureSystolic,
            BloodPressureDiastolic = triageCase.BloodPressureDiastolic,
            RespiratoryRate   = triageCase.RespiratoryRate,
            OxygenSaturation  = triageCase.OxygenSaturation,
            SuggestedPriority = triageCase.SuggestedPriority,
            AssignedPriority  = triageCase.AssignedPriority
        };

        ViewBag.VitalHistory = vitalHistory;
        ViewBag.PriorityOptions = Enum.GetValues<TriagePriority>()
            .Select(p => new SelectListItem($"{p} ({(int)p})", ((int)p).ToString()))
            .ToList();

        // Load active doctors grouped by department for the nurse to assign
        var doctors = await _db.DoctorProfiles
            .Include(d => d.User)
            .Include(d => d.Department)
            .Where(d => d.IsActive && d.User.IsActive)
            .OrderBy(d => d.Department.Name)
            .ThenBy(d => d.User.LastName)
            .Select(d => new DoctorOptionForNurse
            {
                DoctorProfileId = d.Id,
                FullName = $"Dr. {d.User.FirstName} {d.User.LastName}",
                Specialization = d.Specialization,
                DepartmentName = d.Department.Name,
                DepartmentId = d.DepartmentId
            })
            .ToListAsync();

        ViewBag.Doctors = doctors;

        return View(vm);
    }

    [Authorize(Roles = "TriageNurse")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assessment(TriageAssessmentViewModel vm)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Nurse";

        if (!ModelState.IsValid)
        {
            ViewBag.VitalHistory = await _triage.GetVitalHistoryAsync(vm.CaseId);
            ViewBag.PriorityOptions = Enum.GetValues<TriagePriority>()
                .Select(p => new SelectListItem($"{p} ({(int)p})", ((int)p).ToString()))
                .ToList();
            ViewBag.Doctors = await _db.DoctorProfiles
                .Include(d => d.User).Include(d => d.Department)
                .Where(d => d.IsActive && d.User.IsActive)
                .OrderBy(d => d.Department.Name).ThenBy(d => d.User.LastName)
                .Select(d => new DoctorOptionForNurse
                {
                    DoctorProfileId = d.Id,
                    FullName = $"Dr. {d.User.FirstName} {d.User.LastName}",
                    Specialization = d.Specialization,
                    DepartmentName = d.Department.Name,
                    DepartmentId = d.DepartmentId
                }).ToListAsync();
            return View(vm);
        }

        var (success, error) = await _nurseService.SubmitAssessmentAsync(vm, userId, name);

        if (!success)
        {
            ModelState.AddModelError(string.Empty, error!);
            ViewBag.VitalHistory = await _triage.GetVitalHistoryAsync(vm.CaseId);
            ViewBag.PriorityOptions = Enum.GetValues<TriagePriority>()
                .Select(p => new SelectListItem($"{p} ({(int)p})", ((int)p).ToString()))
                .ToList();
            ViewBag.Doctors = await _db.DoctorProfiles
                .Include(d => d.User).Include(d => d.Department)
                .Where(d => d.IsActive && d.User.IsActive)
                .OrderBy(d => d.Department.Name).ThenBy(d => d.User.LastName)
                .Select(d => new DoctorOptionForNurse
                {
                    DoctorProfileId = d.Id,
                    FullName = $"Dr. {d.User.FirstName} {d.User.LastName}",
                    Specialization = d.Specialization,
                    DepartmentName = d.Department.Name,
                    DepartmentId = d.DepartmentId
                }).ToListAsync();
            return View(vm);
        }

        if (vm.SelectedDoctorProfileId.HasValue)
            TempData["Success"] = "Triage assessment submitted. The patient has been assigned to the selected doctor and is now in the doctor queue.";
        else
            TempData["Success"] = "Triage assessment submitted. The patient is now in the doctor queue.";
        return RedirectToAction(nameof(Index));
    }

    // ── REASSESSMENT (TriageNurse) ────────────────────────────────────────────

    [Authorize(Roles = "TriageNurse")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddReassessment(int caseId, TriageReassessmentViewModel vm)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Nurse";

        vm.CaseId = caseId;
        var (success, error) = await _nurseService.AddReassessmentAsync(caseId, vm, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Reassessment recorded.";

        return RedirectToAction(nameof(Assessment), new { caseId });
    }

    // ── UPDATE AVAILABILITY (TriageNurse) ─────────────────────────────────────

    [Authorize(Roles = "TriageNurse")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAvailability(UpdateAvailabilityViewModel vm)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Nurse";

        var (success, error) = await _nurseService.UpdateAvailabilityAsync(
            userId, vm.NewStatus, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = $"Availability updated to {vm.NewStatus}.";

        return RedirectToAction(nameof(Index));
    }

    // ── SHIFT MANAGEMENT (TriageNurse) ──────────────────────────────────────────

    [Authorize(Roles = "TriageNurse")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartShift(StartShiftViewModel vm)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Nurse";

        vm.ExpectedEndTime = DateTime.SpecifyKind(vm.ExpectedEndTime, DateTimeKind.Utc); // browser sends the UTC instant
        // Server-side timestamp validation: ExpectedEndTime must be in the future
        // The service handles this but we also validate here for a friendly message
        if (vm.ExpectedEndTime <= DateTime.UtcNow)
        {
            TempData["Error"] = "Expected end time must be in the future.";
            return RedirectToAction(nameof(Index));
        }

        var (success, error) = await _nurseService.StartShiftAsync(userId, vm.ExpectedEndTime, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Shift started. You are now Available for assignments.";

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "TriageNurse")]
    [HttpGet]
    public async Task<IActionResult> EndShift()
    {
        var userId = _userManager.GetUserId(User)!;
        var vm = await _nurseService.GetEndShiftViewModelAsync(userId);

        // If no active shift, redirect back
        if (vm.ShiftId == 0)
        {
            TempData["Error"] = "You do not have an active shift to end.";
            return RedirectToAction(nameof(Index));
        }

        return View(vm);
    }

    [Authorize(Roles = "TriageNurse")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EndShift(EndShiftViewModel vm)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Nurse";

        // If there are unfinished assignments, handover notes are required
        if (vm.UnfinishedAssignmentCount > 0 && string.IsNullOrWhiteSpace(vm.HandoverNotes))
        {
            ModelState.AddModelError("HandoverNotes", "Handover notes are required when you have unfinished assignments.");
            vm.AvailableNursesForHandover = (await _nurseService.GetEndShiftViewModelAsync(userId)).AvailableNursesForHandover;
            return View(vm);
        }

        var (success, error, unfinishedCount) = await _nurseService.EndShiftAsync(
            userId, vm.HandoverNotes, vm.HandoverToNurseProfileId, userId, name);

        if (!success)
        {
            TempData["Error"] = error;
            vm.AvailableNursesForHandover = (await _nurseService.GetEndShiftViewModelAsync(userId)).AvailableNursesForHandover;
            return View(vm);
        }

        if (unfinishedCount > 0)
            TempData["Success"] = $"Shift ended. {unfinishedCount} assignment(s) were handed over.";
        else
            TempData["Success"] = "Shift ended. All assignments were completed.";

        return RedirectToAction(nameof(Index));
    }

    // ── AJAX: nurse dashboard partial ─────────────────────────────────────────

    [Authorize(Roles = "TriageNurse")]
    [HttpGet]
    public async Task<IActionResult> DashboardPartial()
    {
        var userId = _userManager.GetUserId(User)!;
        var dashboard = await _nurseService.GetNurseDashboardAsync(userId);
        return PartialView("_NurseDashboard", dashboard);
    }
}

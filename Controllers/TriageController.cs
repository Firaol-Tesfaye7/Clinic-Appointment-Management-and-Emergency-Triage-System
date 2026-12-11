using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Triage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Triage module: submit cases, view queue, take cases, change priority/status.
/// Access: Receptionist (register/escalate + see the queue), Doctor (clinical actions).
///         Admin and Patient: none (non-clinical roles have no triage access). TriageNurse: no access to this controller.
///         Nurses access triage through TriageNurseController only.
/// Patient: no access to queue.
/// </summary>
[Authorize(Roles = "Receptionist,Doctor")]
public class TriageController : Controller
{
    private readonly ITriageService _triage;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPhiAccessAudit _audit;

    public TriageController(
        ITriageService triage,
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IPhiAccessAudit audit)
    {
        _triage     = triage;
        _db         = db;
        _userManager = userManager;
        _audit      = audit;
    }

    // ── QUEUE (all roles) ──────────────────────────────────────────────────────

    public async Task<IActionResult> Queue()
    {
        var queue = await _triage.GetQueueAsync();
        return View(queue);
    }

    // ── QUEUE PARTIAL (AJAX endpoint for live updates) ───────────────────────
    // Returns just the table HTML so the queue page can refresh without a full reload.
    // Same [Authorize(Roles)] as Queue — no client can bypass server-side checks.

    [HttpGet]
    public async Task<IActionResult> QueuePartial()
    {
        var queue = await _triage.GetQueueAsync();
        return PartialView("_QueueTable", queue);
    }

    // ── SUBMIT (Receptionist + Doctor) ─────────────────────────────────────────

    [Authorize(Roles = "Receptionist,Doctor")]
    [HttpGet]
    public async Task<IActionResult> Submit()
    {
        var vm = new TriageSubmitViewModel();
        return View(vm);
    }

    [Authorize(Roles = "Receptionist,Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(TriageSubmitViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            return View(vm);
        }

        // Walk-in validation
        if (vm.IsWalkIn && string.IsNullOrWhiteSpace(vm.WalkInName))
        {
            ModelState.AddModelError(nameof(vm.WalkInName), "Walk-in name is required.");
            return View(vm);
        }

        if (!vm.IsWalkIn && !vm.PatientProfileId.HasValue)
        {
            ModelState.AddModelError(nameof(vm.PatientProfileId), "Please select a patient.");
            return View(vm);
        }

        var userId  = _userManager.GetUserId(User)!;
        var user    = await _userManager.FindByIdAsync(userId);
        var fullName = user?.FullName ?? "Staff";

        var (success, error, caseId) =
            await _triage.SubmitAsync(vm, userId, fullName, submittedByClinician: User.IsInRole("Doctor"));

        if (!success)
        {
            ModelState.AddModelError(string.Empty, error!);
            return View(vm);
        }

        TempData["Success"] = "Emergency case registered. A nurse will be assigned; a clinician is alerted immediately for flagged emergencies.";
        // The front desk has no access to clinical case details: send them back to the queue.
        return User.IsInRole("Doctor")
            ? RedirectToAction(nameof(Details), new { id = caseId })
            : RedirectToAction(nameof(Queue));
    }

    // ── DETAILS (all roles — but TriageNurse restricted to assigned cases) ────

    // Clinical case details (symptoms, vitals, notes) are visible to doctors only. Any doctor may open any emergency case
    // (emergency access must never be blocked by an ownership check) - every view is written to the audit trail instead.
    [Authorize(Roles = "Doctor")]
    public async Task<IActionResult> Details(int id)
    {
        var details = await _triage.GetDetailsAsync(id);
        if (details == null) return NotFound();

        await _audit.RecordAsync(User, "PhiView.TriageCase", "TriageCase", id.ToString(),
            $"Viewed triage case {details.CaseNumber}.");
        return View(details);
    }

    // ── TAKE CASE (Doctor only) ──────────────────────────────────────────────

    [Authorize(Roles = "Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TakeCase(int id)
    {
        var userId  = _userManager.GetUserId(User)!;
        var user    = await _userManager.FindByIdAsync(userId);
        var doctorName = $"Dr. {user?.FullName}";

        var (success, error) = await _triage.TakeCaseAsync(id, userId, doctorName);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "You have taken this case.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── CHANGE PRIORITY (Doctor only) ────────────────────────────────────────
    // Spec: only the treating Doctor may change triage priority.
    // Receptionist submits the case and can override at submission time,
    // but reassigning priority after submission is a clinical judgment.

    [Authorize(Roles = "Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePriority(TriageCaseDetailsViewModel model)
    {
        if (!model.NewPriority.HasValue)
        {
            TempData["Error"] = "Please select a new priority.";
            return RedirectToAction(nameof(Details), new { id = model.Id });
        }

        if (string.IsNullOrWhiteSpace(model.ChangePriorityReason))
        {
            TempData["Error"] = "A reason is required to change priority.";
            return RedirectToAction(nameof(Details), new { id = model.Id });
        }

        var userId  = _userManager.GetUserId(User)!;
        var user    = await _userManager.FindByIdAsync(userId);
        var fullName = user?.FullName ?? "Staff";

        var (success, error) = await _triage.ChangePriorityAsync(
            model.Id, model.NewPriority.Value, model.ChangePriorityReason,
            userId, fullName);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Priority updated.";

        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    // ── CHANGE STATUS (Doctor only) ──────────────────────────────────────────

    [Authorize(Roles = "Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeStatus(TriageCaseDetailsViewModel model)
    {
        if (!model.NewStatus.HasValue)
        {
            TempData["Error"] = "Please select a new status.";
            return RedirectToAction(nameof(Details), new { id = model.Id });
        }

        var userId  = _userManager.GetUserId(User)!;
        var user    = await _userManager.FindByIdAsync(userId);
        var fullName = user?.FullName ?? "Doctor";

        var (success, error) = await _triage.ChangeStatusAsync(
            model.Id, model.NewStatus.Value, userId, fullName);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Status updated.";

        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    // ── MARK LEFT WITHOUT BEING SEEN (Receptionist + Doctor) ─────────────────
    // Patients walk out at any pre-treatment stage. Receptionists may close the
    // case there (validation + audit are server-side in MarkLeftWithoutSeenAsync);
    // a case already InTreatment can only be closed by the assigned doctor.

    [Authorize(Roles = "Receptionist,Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkLeftWithoutSeen(int id)
    {
        var userId   = _userManager.GetUserId(User)!;
        var user     = await _userManager.FindByIdAsync(userId);
        var fullName = user?.FullName ?? "Staff";

        var (success, error) = await _triage.MarkLeftWithoutSeenAsync(
            id, userId, fullName, actorIsClinician: User.IsInRole("Doctor"));

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Case closed: patient left without being seen.";

        // Back to where the caller came from — the queue for receptionists,
        // details for doctors.
        return User.IsInRole("Doctor")
            ? RedirectToAction(nameof(Details), new { id })
            : RedirectToAction(nameof(Queue));
    }

    // ── AJAX: suggest priority from vitals ────────────────────────────────────

    [Authorize(Roles = "Doctor")]
    [HttpGet]
    public IActionResult SuggestPriority(
        decimal? temp, int? pulse, int? systolic, int? diastolic,
        int? respRate, int? spo2)
    {
        var priority = TriagePriorityRules.Suggest(temp, pulse, systolic, diastolic, respRate, spo2);
        var explanation = TriagePriorityRules.ExplainSuggestion(
            priority, temp, pulse, systolic, respRate, spo2);
        return Json(new { priority = (int)priority, name = priority.ToString(), explanation });
    }

    // ── OPTION A: ADD VITAL READING ────────────────────────────────────────────

    [Authorize(Roles = "Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddVitalReading(int id,
        decimal? temp, int? pulse, int? systolic, int? diastolic,
        int? respRate, int? spo2, string? observationNotes)
    {
        var userId = _userManager.GetUserId(User)!;
        var user   = await _userManager.FindByIdAsync(userId);
        var name   = user?.FullName ?? "Staff";

        var (success, error) = await _triage.AddVitalReadingAsync(
            id, temp, pulse, systolic, diastolic, respRate, spo2,
            observationNotes, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Vital-sign reading recorded.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── OPTION A: SAVE TREATMENT NOTES ────────────────────────────────────────

    [Authorize(Roles = "Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTreatmentNotes(int id, string notes)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error) = await _triage.SaveTreatmentNotesAsync(id, notes, userId);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Treatment notes saved.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── OPTION A: REASSIGN CASE ────────────────────────────────────────────────

    [Authorize(Roles = "Doctor")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReassignCase(int id, int newDoctorProfileId, string reassignReason)
    {
        var userId   = _userManager.GetUserId(User)!;
        var user     = await _userManager.FindByIdAsync(userId);
        var name     = user?.FullName ?? "Staff";

        var (success, error) = await _triage.ReassignCaseAsync(
            id, newDoctorProfileId, reassignReason, userId, name);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Case reassigned.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── OPTION A: AJAX PATIENT SEARCH ─────────────────────────────────────────

    [HttpGet]
    [Authorize(Roles = "Doctor,Receptionist")]
    public async Task<IActionResult> SearchPatients(string q)
    {
        var results = await _triage.SearchPatientsAsync(q ?? "");
        // Minimum necessary: the front desk needs to identify the patient, not read medical history.
        var clinical = User.IsInRole("Doctor");
        return Json(results.Select(r => new
        {
            profileId        = r.ProfileId,
            fullName         = r.FullName,
            email            = r.Email,
            bloodType        = clinical ? r.BloodType : null,
            dob              = r.DateOfBirth?.ToString("dd MMM yyyy"),
            allergies        = clinical ? r.Allergies : null,
            chronicConditions = clinical ? r.ChronicConditions : null,
            phoneNumber      = r.PhoneNumber
        }));
    }

        // ── HELPER ─────────────────────────────────────────────────────────────────
    // NOTE: the patient selector is filled by the AJAX search (SearchPatients);
    // no full patient list is loaded here — that was a wasted query on every
    // GET and validation-failure re-render.
}

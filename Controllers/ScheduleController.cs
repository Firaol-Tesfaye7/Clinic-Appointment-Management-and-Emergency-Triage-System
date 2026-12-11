using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Manages doctor schedules and time-slot generation.
/// Admin: create (auto-approved), approve/decline requests, view all, mark unavailable, delete.
/// Doctors: view own schedules, request schedules, cancel own pending requests.
/// Patients access schedules read-only via PatientController AJAX endpoints.
/// Receptionists: view approved schedules and details only — cannot request or manage schedules.
/// </summary>
[Authorize(Roles = "Admin,Doctor")]
public class ScheduleController : Controller
{
    private readonly ISchedulingService  _scheduling;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IClockService _clock;

    public ScheduleController(
        ISchedulingService   scheduling,
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IClockService clock)
    {
        _scheduling  = scheduling;
        _db          = db;
        _userManager = userManager;
        _clock       = clock;
    }

    // ── LIST ──────────────────────────────────────────────────────────────────
    // Admin sees ALL schedules (Pending/Approved/Declined) so they can review.
    // Receptionist and Doctor see only Approved/AutoApproved schedules.

    public async Task<IActionResult> Index()
    {
        var all = await _scheduling.GetAllSchedulesAsync();

        var schedules = User.IsInRole("Admin")
            ? all
            : all.Where(s => s.ApprovalStatus == ScheduleApprovalStatus.Approved
                           || s.ApprovalStatus == ScheduleApprovalStatus.AutoApproved)
                 .ToList();

        return View(schedules);
    }

    // ── CREATE (Admin only — auto-approved with slots) ─────────────────────────

    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create()
    {
        var vm = new CreateScheduleViewModel();
        vm.DoctorList = await GetDoctorListAsync();
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(CreateScheduleViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            vm.DoctorList = await GetDoctorListAsync();
            return View(vm);
        }

        var (success, error, schedule) = await _scheduling.CreateScheduleWithSlotsAsync(vm);

        if (!success)
        {
            ModelState.AddModelError(string.Empty, error!);
            vm.DoctorList = await GetDoctorListAsync();
            return View(vm);
        }

        TempData["Success"] = "Schedule created (auto-approved) and available for booking.";
        return RedirectToAction(nameof(Details), new { id = schedule.Id });
    }

    // ── REQUEST (Doctor only — creates Pending, no slots) ─────────────────────

    [HttpGet]
    [Authorize(Roles = "Doctor")]
    public async Task<IActionResult> Request()
    {
        // Doctors can only request for themselves.
        var vm = new CreateScheduleViewModel();
        var userId = _userManager.GetUserId(User)!;

        var profile = await _db.DoctorProfiles.FirstOrDefaultAsync(d => d.UserId == userId);
        if (profile == null) return Forbid();
        ViewBag.DoctorProfileId = profile.Id;
        ViewBag.DoctorName = $"Dr. {profile.User?.FullName}";

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Doctor")]
    public async Task<IActionResult> Request(CreateScheduleViewModel vm)
    {
        var userId = _userManager.GetUserId(User)!;

        // Doctors can only request for themselves — never accept a doctor id from the form.
        var profile = await _db.DoctorProfiles
            .Include(d => d.User)
            .FirstOrDefaultAsync(d => d.UserId == userId);
        if (profile == null) return Forbid();

        var (success, error, schedule) = await _scheduling.RequestScheduleAsync(
            profile.Id, vm.ScheduleDate, vm.StartTime, vm.EndTime,
            vm.BufferMinutes, vm.Notes, userId, profile.User.FullName);

        if (!success)
        {
            ModelState.AddModelError(string.Empty, error!);
            return View(vm);
        }

        TempData["Success"] =
            "Schedule request submitted. An administrator will review it shortly.";
        return RedirectToAction(nameof(Details), new { id = schedule!.Id });
    }

    // ── PENDING REQUESTS LIST (Admin only) ─────────────────────────────────────

    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Pending()
    {
        var pending = await _scheduling.GetPendingSchedulesAsync();
        return View(pending);
    }

    // ── APPROVE (Admin only) ───────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Approve(int id)
    {
        var adminId   = _userManager.GetUserId(User)!;
        var adminUser = await _userManager.FindByIdAsync(adminId);
        var adminName = adminUser?.FullName ?? adminId;

        var (success, error) = await _scheduling.ApproveScheduleAsync(
            id, adminId, adminName);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Schedule approved. Time slots have been generated.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── DECLINE (Admin only) ──────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Decline(int id, string declineReason)
    {
        var adminId   = _userManager.GetUserId(User)!;
        var adminUser = await _userManager.FindByIdAsync(adminId);
        var adminName = adminUser?.FullName ?? adminId;

        var (success, error) = await _scheduling.DeclineScheduleAsync(
            id, declineReason, adminId, adminName);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Schedule request declined.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── CANCEL REQUEST (the requester only) ────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelRequest(int id)
    {
        var userId = _userManager.GetUserId(User)!;

        var (success, error) = await _scheduling.CancelScheduleRequestAsync(id, userId);

        if (!success)
            TempData["Error"] = error;
        else
            TempData["Success"] = "Schedule request cancelled.";

        return RedirectToAction(nameof(Index));
    }

    // ── DETAILS (Admin + Doctor only) ──────────────────────────────────────────
    // Admin: full access with patient names.
    // Doctor: own schedules only (checked via DoctorProfile.UserId == current user).

    public async Task<IActionResult> Details(int id)
    {
        var schedule = await _scheduling.GetScheduleByIdAsync(id);
        if (schedule == null) return NotFound();

        var userId = _userManager.GetUserId(User)!;
        var isAdmin  = User.IsInRole("Admin");
        var isDoctor = User.IsInRole("Doctor");

        // Doctors can only view their own schedules.
        if (isDoctor && schedule.Doctor.UserId != userId)
            return RedirectToAction("AccessDenied", "Account");

        var showPatientNames = isAdmin;

        var clinicNow = _clock.ClinicNow();
        var slotDate   = schedule.ScheduleDate;

        var vm = new ScheduleDetailViewModel
        {
            ScheduleId          = schedule.Id,
            DoctorName          = $"Dr. {schedule.Doctor.User.FullName}",
            Specialization      = schedule.Doctor.Specialization,
            ScheduleDate        = schedule.ScheduleDate,
            StartTime           = schedule.StartTime,
            EndTime             = schedule.EndTime,
            SlotDurationMinutes = schedule.SlotDurationMinutes,
            BufferMinutes       = schedule.BufferMinutes,
            Notes               = schedule.Notes,
            IsAvailable         = schedule.IsAvailable,
            ApprovalStatus      = schedule.ApprovalStatus,
            RequestedByUserId   = schedule.RequestedByUserId,
            DeclineReason       = schedule.DeclineReason,
            CanReview           = User.IsInRole("Admin"),
            CanCancel           = schedule.RequestedByUserId == _userManager.GetUserId(User),
            Intervals           = BuildTimeline(schedule, clinicNow, showPatientNames)
        };

        return View(vm);
    }

    // ── MARK UNAVAILABLE (Admin only) ─────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> MarkUnavailable(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var (success, error, affected) = await _scheduling.MarkUnavailableAsync(id, userId);

        if (!success)
        {
            TempData["Error"] = error;
        }
        else if (affected.Count > 0)
        {
            // Cap at 5 to avoid TempData cookie overflow (4KB limit)
            const int cap = 5;
            var display = affected.Take(cap).Select(a =>
                $"{a.AppointmentNumber} — {a.PatientName} at {a.StartTime:HH:mm} ({a.Status})");
            var more = affected.Count > cap ? $" and {affected.Count - cap} more" : "";
            TempData["Success"] =
                $"Schedule marked unavailable. {affected.Count} patient(s) notified and appointments flagged: " +
                string.Join("; ", display) + more;
        }
        else
        {
            TempData["Success"] = "Schedule marked unavailable. No active appointments were affected.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── DELETE ────────────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]   // only Admin can delete schedules
    public async Task<IActionResult> Delete(int id)
    {
        var (success, error, affected) = await _scheduling.DeleteScheduleAsync(id);

        if (!success)
        {
            TempData["Error"] = error +
                (affected.Any()
                    ? " Affected appointments: " + string.Join(", ", affected)
                    : "");
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "Schedule deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ── HELPER ────────────────────────────────────────────────────────────────

    private async Task<List<SelectListItem>> GetDoctorListAsync()
    {
        return await _db.DoctorProfiles
            .Include(d => d.User)
            .Where(d => d.IsActive)
            .OrderBy(d => d.User.LastName)
            .Select(d => new SelectListItem(
                $"Dr. {d.User.FirstName} {d.User.LastName} ({d.Specialization})",
                d.Id.ToString()))
            .ToListAsync();
    }

    /// <summary>
    /// Builds the day timeline for the details view.
    /// Computes free intervals by subtracting booked appointments from the schedule window.
    /// GREEN = free future, RED = booked, BLUE = free past, GREY = unavailable.
    /// </summary>
    private static List<IntervalViewModel> BuildTimeline(
        DoctorSchedule schedule, DateTime clinicNow, bool showPatientNames)
    {
        var result = new List<IntervalViewModel>();
        var scheduleDate = schedule.ScheduleDate;

        if (!schedule.IsAvailable)
        {
            result.Add(new IntervalViewModel
            {
                StartTime = schedule.StartTime,
                EndTime   = schedule.EndTime,
                Color     = "grey",
                Label     = "Unavailable"
            });
            return result;
        }

        // Collect active (non-cancelled, non-noshow) appointments ordered by start time.
        var booked = schedule.Appointments
            .Where(a => a.Status != AppointmentStatus.Cancelled
                     && a.Status != AppointmentStatus.NoShow)
            .OrderBy(a => a.StartTime)
            .ToList();

        // Walk the window, emitting free intervals between booked ones.
        var cursor = schedule.StartTime;

        foreach (var appt in booked)
        {
            if (cursor < appt.StartTime)
            {
                // Free interval before this appointment
                var freeStart = cursor;
                var freeEnd   = appt.StartTime;
                var isFuture  = scheduleDate.ToDateTime(freeEnd) > clinicNow;
                result.Add(new IntervalViewModel
                {
                    StartTime = freeStart,
                    EndTime   = freeEnd,
                    Color     = isFuture ? "green" : "blue",
                    Label     = isFuture ? "Available" : "Past (unused)"
                });
            }

            // Booked interval
            result.Add(new IntervalViewModel
            {
                StartTime         = appt.StartTime,
                EndTime           = appt.EndTime,
                Color             = "red",
                Label             = "Booked",
                PatientName       = showPatientNames ? appt.Patient?.User?.FullName : null,
                AppointmentId     = appt.Id,
                AppointmentNumber = showPatientNames ? appt.AppointmentNumber : null,
                AppointmentStatus = appt.Status
            });
            cursor = appt.EndTime;
        }

        // Trailing free time after the last appointment
        if (cursor < schedule.EndTime)
        {
            var isFuture = scheduleDate.ToDateTime(schedule.EndTime) > clinicNow;
            result.Add(new IntervalViewModel
            {
                StartTime = cursor,
                EndTime   = schedule.EndTime,
                Color     = isFuture ? "green" : "blue",
                Label     = isFuture ? "Available" : "Past (unused)"
            });
        }

        return result;
    }
}

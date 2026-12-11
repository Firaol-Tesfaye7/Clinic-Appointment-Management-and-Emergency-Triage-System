using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Read-only dropdown data for the booking forms, shared by Patients (self-booking) and Receptionists (booking on behalf).
/// Kept separate from PatientController because [Authorize] attributes on a controller and its actions are cumulative:
/// a Receptionist could never pass PatientController's class-level Patient requirement.
/// </summary>
[Authorize(Roles = "Patient,Receptionist")]
public class BookingLookupController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ISchedulingService _scheduling;
    public BookingLookupController(ApplicationDbContext db, ISchedulingService scheduling) { _db = db; _scheduling = scheduling; }

    [HttpGet]
    public async Task<IActionResult> GetDoctorsByDepartment(int departmentId)
    {
        var doctors = await _db.DoctorProfiles.AsNoTracking()
            .Where(d => d.IsActive && d.User.IsActive && d.DepartmentId == departmentId)
            .OrderBy(d => d.User.LastName)
            .Select(d => new { doctorProfileId = d.Id, fullName = "Dr. " + d.User.FirstName + " " + d.User.LastName + " (" + d.Specialization + ")" })
            .ToListAsync();
        return Json(doctors);
    }

    [HttpGet]
    public async Task<IActionResult> GetServicesByDepartment(int departmentId)
    {
        // Duration only: consultation fees come exclusively from the admin-configured doctor/department fees.
        var services = await _db.MedicalServices.AsNoTracking()
            .Where(s => s.IsActive && s.DepartmentId == departmentId)
            .OrderBy(s => s.Name)
            .Select(s => new { serviceId = s.Id, label = s.Name + " (" + s.DurationMinutes + " min)", durationMinutes = s.DurationMinutes })
            .ToListAsync();
        return Json(services);
    }

    /// <summary>
    /// Services assigned to a specific doctor (Doctor-Service Assignment).
    /// Used by the booking forms: after the patient selects a doctor, only the
    /// services that doctor actually provides are offered. Duration is included
    /// so the form can show it without an extra round-trip.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetServicesByDoctor(int doctorId)
    {
        var services = await _db.DoctorServiceAssignments.AsNoTracking()
            .Where(a => a.DoctorProfileId == doctorId
                     && a.Service.IsActive
                     && a.Doctor.IsActive
                     && a.Doctor.User.IsActive)
            .OrderBy(a => a.Service.Name)
            .Select(a => new
            {
                serviceId       = a.MedicalServiceId,
                label           = a.Service.Name + " (" + a.Service.DurationMinutes + " min)",
                durationMinutes = a.Service.DurationMinutes
            })
            .ToListAsync();
        return Json(services);
    }

    [HttpGet]
    public async Task<IActionResult> GetAvailableDates(int doctorId)
    {
        var schedules = await _scheduling.GetUpcomingSchedulesForDoctorAsync(doctorId);
        return Json(schedules.Select(s => s.ScheduleDate.ToString("yyyy-MM-dd")).Distinct().ToList());
    }
}

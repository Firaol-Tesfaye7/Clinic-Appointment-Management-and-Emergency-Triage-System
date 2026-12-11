using System.Security.Claims;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>Authorised download of payment evidence. Staff (Receptionist/Admin) or the owning patient only.</summary>
[Authorize(Roles = "Patient,Receptionist,Admin")]
public class PaymentEvidenceController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IPaymentEvidenceStorage _storage;
    public PaymentEvidenceController(ApplicationDbContext db, IPaymentEvidenceStorage storage) { _db = db; _storage = storage; }

    [HttpGet]
    public async Task<IActionResult> Download(int id)
    {
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var q = _db.AppointmentPayments.AsNoTracking().Where(p => p.Id == id);
        if (User.IsInRole(SeedData.PatientRole))
            q = q.Where(p => p.Appointment.Patient.UserId == uid);
        var payment = await q.Select(p => new { p.EvidenceFilePath }).FirstOrDefaultAsync();
        if (payment == null) return NotFound();
        var opened = _storage.Open(payment.EvidenceFilePath);
        if (opened == null) return NotFound();
        Response.Headers["Content-Disposition"] = "inline";
        return File(opened.Value.Stream, opened.Value.ContentType);
    }
}

using System.Diagnostics;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Mvc;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Public landing page.
/// Authenticated users are redirected to their role dashboard immediately.
/// </summary>
public class HomeController : Controller
{
    public IActionResult Index()
    {
        // Redirect authenticated users straight to their role dashboard
        if (User.Identity?.IsAuthenticated == true)
        {
            if (User.IsInRole(SeedData.AdminRole))
                return RedirectToAction("Index", "Admin");
            if (User.IsInRole(SeedData.DoctorRole))
                return RedirectToAction("Index", "Doctor");
            if (User.IsInRole(SeedData.ReceptionistRole))
                return RedirectToAction("Index", "Receptionist");
            if (User.IsInRole(SeedData.TriageNurseRole))
                return RedirectToAction("Index", "TriageNurse");
            return RedirectToAction("Index", "Patient");
        }

        return View();
    }

    public IActionResult Privacy() => View();

    [Route("Home/StatusCode")]
    public IActionResult StatusCode(int code)
    {
        Response.StatusCode = code;
        ViewBag.Code = code;
        ViewBag.Title = code switch { 404 => "Page not found", 403 => "Access denied", 429 => "Too many requests", _ => "Something went wrong" };
        return View("StatusCode");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
}

using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// In-app notifications for the logged-in user.
/// Notifications are visible only to their owner (UserId == current user).
/// </summary>
[Authorize]
public class NotificationsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationsController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db          = db;
        _userManager = userManager;
    }

    /// <summary>List all notifications for the current user, newest first.</summary>
    public async Task<IActionResult> Index()
    {
        var userId = _userManager.GetUserId(User)!;
        var notifications = await _db.Notifications
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();

        // Pass unread count to the layout via ViewBag
        ViewBag.UnreadCount = notifications.Count(n => !n.IsRead);

        return View(notifications);
    }

    /// <summary>Mark a single notification as read and redirect to its action URL if any.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAsRead(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var notif = await _db.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

        if (notif == null) return NotFound();

        if (!notif.IsRead)
        {
            notif.IsRead  = true;
            notif.ReadAt  = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        // Redirect to the deep-link URL if provided, otherwise back to the list
        if (!string.IsNullOrEmpty(notif.ActionUrl))
            return Redirect(notif.ActionUrl);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>Mark all unread notifications for the current user as read.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllAsRead()
    {
        var userId = _userManager.GetUserId(User)!;
        var unread = await _db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync();

        foreach (var n in unread)
        {
            n.IsRead = true;
            n.ReadAt = DateTime.UtcNow;
        }

        if (unread.Any()) await _db.SaveChangesAsync();

        TempData["Success"] = $"Marked {unread.Count} notification(s) as read.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// AJAX endpoint returning the unread notification count as JSON.
    /// Called from the navbar bell icon on every page load.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> UnreadCount()
    {
        var userId = _userManager.GetUserId(User)!;
        var count  = await _db.Notifications
            .CountAsync(n => n.UserId == userId && !n.IsRead);
        return Json(new { count });
    }
}

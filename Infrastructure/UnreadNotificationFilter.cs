using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Infrastructure;

/// <summary>
/// Injects the current user's unread notification count into ViewBag.UnreadNotificationCount
/// on every authenticated page request so the layout bell badge is always accurate —
/// no JavaScript is needed for the initial count on page load.
///
/// Only runs on authenticated requests that return a ViewResult; AJAX / redirect / API
/// requests are skipped.
/// </summary>
public class UnreadNotificationFilter : IAsyncResultFilter
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public UnreadNotificationFilter(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db          = db;
        _userManager = userManager;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult vr
            && context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            var userId = _userManager.GetUserId(context.HttpContext.User);
            if (!string.IsNullOrEmpty(userId))
            {
                vr.ViewData["UnreadNotificationCount"] = await _db.Notifications
                    .CountAsync(n => n.UserId == userId && !n.IsRead);

                // Also flag whether any unread triage notifications exist so the
                // layout can colour the bell red for those users.
                vr.ViewData["HasUnreadTriageNotification"] = await _db.Notifications
                    .AnyAsync(n => n.UserId == userId && !n.IsRead
                               && n.Type == Models.NotificationType.Danger
                               && n.ActionUrl != null && n.ActionUrl.StartsWith("/Triage"));
            }
        }

        await next();
    }
}

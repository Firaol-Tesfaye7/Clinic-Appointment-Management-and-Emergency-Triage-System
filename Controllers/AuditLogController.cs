using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Admin-only audit log viewer with date, event-type and user filters + paging.
/// </summary>
[Authorize(Roles = "Admin")]
public class AuditLogController : Controller
{
    private readonly ApplicationDbContext _db;

    public AuditLogController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index(
        string? actionFilter, string? userIdFilter,
        DateTime? fromDate, DateTime? toDate,
        int page = 1, int pageSize = 25)
    {
        // ── Build the filtered query ───────────────────────────────────────────
        var query = _db.AuditLogs.Include(a => a.User).AsQueryable();

        if (!string.IsNullOrEmpty(actionFilter))
            query = query.Where(a => a.Action == actionFilter);

        if (!string.IsNullOrEmpty(userIdFilter))
            query = query.Where(a => a.UserId == userIdFilter);

        if (fromDate.HasValue)
            query = query.Where(a => a.CreatedAt >= fromDate.Value);

        if (toDate.HasValue)
            // Include the full end day
            query = query.Where(a => a.CreatedAt <= toDate.Value.AddDays(1));

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // ── Get distinct action names for the dropdown ─────────────────────────
        var availableActions = await _db.AuditLogs
            .Select(a => a.Action)
            .Distinct()
            .OrderBy(a => a)
            .ToListAsync();

        return View(new AuditLogListViewModel
        {
            Items            = items,
            ActionFilter     = actionFilter,
            UserIdFilter     = userIdFilter,
            FromDate         = fromDate,
            ToDate           = toDate,
            PageNumber       = page,
            PageSize         = pageSize,
            TotalCount       = totalCount,
            AvailableActions = availableActions
        });
    }
}

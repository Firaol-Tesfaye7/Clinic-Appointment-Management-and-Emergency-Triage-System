using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.ViewModels.Admin;

/// <summary>
/// Paged, filtered audit log list for the Admin page.
/// </summary>
public class AuditLogListViewModel
{
    public IList<AuditLog> Items { get; set; } = [];

    // ── Filters ────────────────────────────────────────────────────────────────
    public string? ActionFilter    { get; set; }
    public string? UserIdFilter    { get; set; }
    public DateTime? FromDate      { get; set; }
    public DateTime? ToDate        { get; set; }

    // ── Paging ─────────────────────────────────────────────────────────────────
    public int PageNumber  { get; set; } = 1;
    public int PageSize    { get; set; } = 25;
    public int TotalCount  { get; set; }
    public int TotalPages  => (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage     => PageNumber < TotalPages;

    // ── Dropdown data ──────────────────────────────────────────────────────────
    public List<string> AvailableActions { get; set; } = [];
}

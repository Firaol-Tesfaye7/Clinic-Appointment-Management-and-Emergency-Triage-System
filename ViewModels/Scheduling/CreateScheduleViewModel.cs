using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ClinicAppointmentSystem.ViewModels.Scheduling;

/// <summary>
/// Used to create or request a working-day availability window for a doctor.
/// In interval booking there are no pre-generated slots — patients pick their
/// own start time from the window. The doctor simply declares when they are
/// available.
/// </summary>
public class CreateScheduleViewModel
{
    // ── Doctor selection (admin/receptionist only) ─────────────────────────────

    [Display(Name = "Doctor")]
    public int DoctorProfileId { get; set; }

    /// <summary>Populated from the database for the dropdown list (admin/receptionist).</summary>
    public IEnumerable<SelectListItem> DoctorList { get; set; } = [];

    // ── Availability window ────────────────────────────────────────────────────

    [Required(ErrorMessage = "Please select a date.")]
    [DataType(DataType.Date)]
    [Display(Name = "Date")]
    public DateOnly ScheduleDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required]
    [DataType(DataType.Time)]
    [Display(Name = "Available From")]
    public TimeOnly StartTime { get; set; } = new TimeOnly(9, 0);

    [Required]
    [DataType(DataType.Time)]
    [Display(Name = "Available Until")]
    public TimeOnly EndTime { get; set; } = new TimeOnly(17, 0);

    /// <summary>
    /// Optional buffer minutes added after each appointment.
    /// e.g. if a service is 30 min and buffer is 5, the slot occupies 35 min.
    /// Patients see appointment duration only; the buffer is invisible to them.
    /// </summary>
    [Range(0, 60, ErrorMessage = "Buffer must be 0–60 minutes.")]
    [Display(Name = "Buffer Between Appointments (minutes)")]
    public int BufferMinutes { get; set; } = 0;

    [Display(Name = "Notes / Special Instructions")]
    [StringLength(500)]
    public string? Notes { get; set; }

    // ── Kept for backward-compatibility with admin Create form ─────────────────
    // The slot-duration concept is gone; this field is ignored in interval booking.
    [Display(Name = "(Legacy) Slot Duration")]
    public int SlotDurationMinutes { get; set; } = 30;
}

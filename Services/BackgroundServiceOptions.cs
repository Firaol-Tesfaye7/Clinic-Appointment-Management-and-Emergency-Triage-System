namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Strongly-typed configuration for the Phase 6 background services.
/// Bound from the "BackgroundServices" section in appsettings.json.
///
/// TIME ZONE NOTE — why this matters for Africa/Addis_Ababa (UTC+3):
///   Appointment slots are stored as DateOnly + TimeOnly in LOCAL clinic time
///   (e.g. ScheduleDate=2026-11-03, StartTime=09:00 means 9 AM in Addis Ababa).
///   DateTime.UtcNow is UTC, which is 3 hours behind local clinic time.
///   If we compared UTC "now" directly against slot times we would fire reminders
///   and mark NoShow 3 hours too late — a patient with a 09:00 slot would get
///   their reminder checked as if the slot were at 06:00 UTC.
///
///   The fix: ClockService.ClinicNow() converts UtcNow to the clinic time zone
///   using TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).
///   All comparisons inside the background service use ClinicNow().
///
/// DEV vs PRODUCTION values — see appsettings.json for both with comments.
/// </summary>
public class BackgroundServiceOptions
{
    public const string SectionName = "BackgroundServices";

    /// <summary>IANA time-zone id, e.g. "Africa/Addis_Ababa".</summary>
    public string ClinicTimeZone { get; set; } = "Africa/Addis_Ababa";

    /// <summary>How often the reminder service wakes up (seconds).</summary>
    public int ReminderIntervalSeconds { get; set; } = 300;

    /// <summary>How often the no-show detection service wakes up (seconds).</summary>
    public int NoShowIntervalSeconds { get; set; } = 300;

    /// <summary>
    /// Appointments starting within this many minutes get the 24-hour reminder.
    /// Set slightly above 1440 (e.g. 1445) so appointments exactly 24 h away
    /// are caught despite the service tick interval.
    /// </summary>
    public int Reminder24hWindowMinutes { get; set; } = 1440;

    /// <summary>
    /// Appointments starting within this many minutes get the 1-hour reminder.
    /// Set slightly above 60 (e.g. 62) for the same reason.
    /// </summary>
    public int Reminder1hWindowMinutes { get; set; } = 60;

    /// <summary>
    /// How many minutes after the slot end time we wait before marking NoShow.
    /// Gives the receptionist a window to check the patient in if they arrive late.
    /// Production: 15.  Dev: 2.
    /// </summary>
    public int NoShowGracePeriodMinutes { get; set; } = 15;

    /// <summary>Maximum appointments processed per service run (prevents long lock holds).</summary>
    public int BatchSize { get; set; } = 50;
}

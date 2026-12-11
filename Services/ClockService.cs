using Microsoft.Extensions.Options;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Provides "now" in the clinic's local time zone.
///
/// WHY THIS EXISTS — the 3-hour pitfall:
///   Appointment slots are stored as (DateOnly ScheduleDate, TimeOnly StartTime)
///   in LOCAL clinic time (Africa/Addis_Ababa, UTC+3).
///
///   DateTime.UtcNow            = e.g. 06:00 UTC
///   ClinicNow() in clinic zone = 09:00 local  (UTC+3)
///
///   The background service does comparisons like:
///     "Is the appointment at 09:00 on 2026-11-03 within 24 hours of NOW?"
///   Both sides of that comparison must be in the same time zone or the
///   window is 3 hours wrong — reminders sent too late, NoShow fired at 06:00
///   UTC when the patient's slot was at 09:00 local.
///
/// CONVERSION:
///   TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz)
///   This is the canonical .NET way. On Linux (where IANA names work natively)
///   and on Windows (.NET 6+ accepts IANA ids via ICU data) this just works.
///   No NodaTime dependency is needed.
///
/// STARTUP VALIDATION:
///   TimeZoneInfo.FindSystemTimeZoneById is called in the CONSTRUCTOR, not on
///   first use. If ClinicTimeZone in appsettings.json is misspelled or missing,
///   the application fails at startup with a clear InvalidOperationException
///   rather than silently using UTC or throwing in the middle of a background run.
///   The exception message includes the bad id so it is immediately actionable.
/// </summary>
public interface IClockService
{
    /// <summary>Returns the current date-time in the clinic's local time zone.</summary>
    DateTime ClinicNow();

    /// <summary>The clinic time zone info (for slot reconstruction).</summary>
    TimeZoneInfo ClinicTimeZone { get; }
}

public class ClockService : IClockService
{
    private readonly TimeZoneInfo _tz;

    public ClockService(IOptions<BackgroundServiceOptions> opts)
    {
        var tzId = opts.Value.ClinicTimeZone;

        // Validate at construction time so a bad id is caught at application
        // startup rather than mid-run inside a background thread.
        // TimeZoneInfo.FindSystemTimeZoneById throws TimeZoneNotFoundException
        // on an unknown id; we wrap it in InvalidOperationException so the
        // startup exception message is unambiguous.
        try
        {
            // .NET 6+: accepts both IANA ("Africa/Addis_Ababa") and Windows
            // ("E. Africa Standard Time") ids on all platforms.
            _tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        }
        catch (TimeZoneNotFoundException ex)
        {
            throw new InvalidOperationException(
                $"[ClockService] The time zone id '{tzId}' in BackgroundServices:ClinicTimeZone " +
                $"was not found on this system. " +
                $"Use a valid IANA id (e.g. 'Africa/Addis_Ababa') or a valid Windows id " +
                $"(e.g. 'E. Africa Standard Time'). " +
                $"Inner exception: {ex.Message}", ex);
        }
    }

    public TimeZoneInfo ClinicTimeZone => _tz;

    /// <summary>
    /// Converts DateTime.UtcNow to clinic local time.
    ///
    /// Example (Africa/Addis_Ababa, UTC+3, no DST):
    ///   UTC now  = 2026-11-03 06:00:00 UTC
    ///   Local    = 2026-11-03 09:00:00  (Kind=Unspecified — treat as local clinic time)
    ///
    /// All comparisons against slot DateOnly+TimeOnly (also stored local) stay in
    /// this coordinate system — no conversion is needed on the slot side.
    /// </summary>
    public DateTime ClinicNow()
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _tz);
}

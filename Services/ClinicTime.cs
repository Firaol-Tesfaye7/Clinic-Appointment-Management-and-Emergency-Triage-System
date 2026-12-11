namespace ClinicAppointmentSystem.Services;

/// <summary>Formats stored UTC instants in the clinic's time zone (configured once at startup from BackgroundServices:ClinicTimeZone).</summary>
public static class ClinicTime
{
    private static TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("Clinic+03", TimeSpan.FromHours(3), "Clinic", "Clinic");
    public static void Configure(TimeZoneInfo zone) => _zone = zone;
    public static DateTime ToClinic(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);
    public static string Format(DateTime utc, string format = "HH:mm") => ToClinic(utc).ToString(format);
}

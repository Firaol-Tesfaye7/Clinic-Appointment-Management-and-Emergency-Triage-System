namespace ClinicAppointmentSystem.ViewModels.Admin;

/// <summary>Filter parameters for the reports page.</summary>
public class ReportsFilterViewModel
{
    public DateTime? From { get; set; }
    public DateTime? To   { get; set; }
}

// ── Aggregated result rows — all GroupBy queries run IN SQL ───────────────

/// <summary>Appointments grouped by date and status (pivot for status-per-day table).</summary>
public class AppointmentsByDateRow
{
    public DateOnly Date       { get; set; }
    public int      Pending    { get; set; }
    public int      Confirmed  { get; set; }
    public int      CheckedIn  { get; set; }
    public int      Completed  { get; set; }
    public int      Cancelled  { get; set; }
    public int      NoShow     { get; set; }
    public int      Total      => Pending + Confirmed + CheckedIn + Completed + Cancelled + NoShow;
}

/// <summary>Appointments per doctor.</summary>
public class AppointmentsByDoctorRow
{
    public string DoctorName      { get; set; } = string.Empty;
    public string Specialization  { get; set; } = string.Empty;
    public int    Total           { get; set; }
    public int    Completed       { get; set; }
    public int    NoShow          { get; set; }
    public int    Cancelled       { get; set; }
}

/// <summary>Triage cases grouped by priority.</summary>
public class TriageByPriorityRow
{
    public string Priority { get; set; } = string.Empty;
    public int    Count    { get; set; }
}

/// <summary>Wrapper for the whole reports page.</summary>
public class ReportsViewModel
{
    public ReportsFilterViewModel Filter { get; set; } = new();

    public IList<AppointmentsByDateRow>    AppointmentsByDate   { get; set; } = [];
    public IList<AppointmentsByDoctorRow>  AppointmentsByDoctor { get; set; } = [];
    public IList<TriageByPriorityRow>      TriageByPriority     { get; set; } = [];

    /// <summary>Average minutes from TriageCase.ArrivedAt to AttendedAt (null when no cases).</summary>
    public double? AvgTriageWaitMinutes { get; set; }

    public int TotalNoShows       { get; set; }
    public int TotalCancellations { get; set; }
}

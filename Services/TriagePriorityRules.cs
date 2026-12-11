using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Simplified priority suggestion rules based on vital signs (decision support).
/// Inspired by ESI (Emergency Severity Index) and Manchester Triage System.
///
/// Decision support only - not a substitute for clinical judgment. Thresholds require sign-off by the clinic's medical lead.
/// The server always recomputes the suggestion; the client value is never trusted.
/// Staff may override with a mandatory reason.
/// </summary>
public static class TriagePriorityRules
{
    /// <summary>
    /// Computes a suggested priority from vital signs.
    /// Returns Critical (1), Urgent (2), or Normal (3).
    /// If no vitals are provided, defaults to Normal.
    /// </summary>
    public static TriagePriority Suggest(
        decimal? temperatureC,
        int? pulse,
        int? systolicBP,
        int? diastolicBP,
        int? respiratoryRate,
        int? oxygenSaturation)
    {
        // ── CRITICAL (1): immediately life-threatening ──────────────────────────

        // Oxygen saturation below 90% = severe hypoxia
        if (oxygenSaturation.HasValue && oxygenSaturation.Value < 90)
            return TriagePriority.Critical;

        // Pulse above 130 = severe tachycardia; below 40 = severe bradycardia
        if (pulse.HasValue && (pulse.Value > 130 || pulse.Value < 40))
            return TriagePriority.Critical;

        // Systolic BP below 90 = possible shock / severe hypotension
        if (systolicBP.HasValue && systolicBP.Value < 90)
            return TriagePriority.Critical;

        // Systolic BP above 200 = severe hypertension. Previously this range fell through to "Normal",
        // i.e. severity DROPPED after the Urgent 180-200 band. Needs clinical sign-off (see audit report).
        if (systolicBP.HasValue && systolicBP.Value > 200)
            return TriagePriority.Critical;

        // Respiratory rate above 30 or below 8 = respiratory distress
        if (respiratoryRate.HasValue && (respiratoryRate.Value > 30 || respiratoryRate.Value < 8))
            return TriagePriority.Critical;

        // Temperature above 40.0 or below 34.0 = extreme hypo/hyperthermia
        if (temperatureC.HasValue && (temperatureC.Value >= 40.0m || temperatureC.Value <= 34.0m))
            return TriagePriority.Critical;

        // ── URGENT (2): moderately abnormal, needs prompt attention ────────────

        // Oxygen saturation 90-93% = moderate hypoxia
        if (oxygenSaturation.HasValue && oxygenSaturation.Value >= 90 && oxygenSaturation.Value < 94)
            return TriagePriority.Urgent;

        // Pulse 110-130 or 40-50 = moderate tachy/bradycardia
        if (pulse.HasValue && (pulse.Value is >= 110 and <= 130 || pulse.Value is >= 40 and < 50))
            return TriagePriority.Urgent;

        // Systolic BP 90-100 or 180-200 = moderate hypo/hypertension
        if (systolicBP.HasValue && (systolicBP.Value is >= 90 and < 100 || systolicBP.Value is >= 180 and <= 200))
            return TriagePriority.Urgent;

        // Respiratory rate 24-30 or 8-12 = moderate respiratory distress
        if (respiratoryRate.HasValue && (respiratoryRate.Value is >= 24 and <= 30 || respiratoryRate.Value is >= 8 and < 12))
            return TriagePriority.Urgent;

        // Temperature 38.5-40.0 or 34.0-35.0 = moderate fever/hypothermia
        if (temperatureC.HasValue && (temperatureC.Value is >= 38.5m and < 40.0m || temperatureC.Value is > 34.0m and <= 35.0m))
            return TriagePriority.Urgent;

        // ── NORMAL (3): vitals within acceptable range or not provided ─────────
        return TriagePriority.Normal;
    }

    /// <summary>
    /// Returns a human-readable summary of which rule triggered the suggestion.
    /// Used for display on the triage form and case details page.
    /// </summary>
    public static string ExplainSuggestion(TriagePriority priority,
        decimal? temperatureC, int? pulse, int? systolicBP,
        int? respiratoryRate, int? oxygenSaturation)
    {
        return priority switch
        {
            TriagePriority.Critical =>
                "Critical: one or more vital signs indicate a potentially life-threatening condition " +
                "(SpO2 < 90%, pulse > 130 or < 40, systolic BP < 90, RR > 30 or < 8, or extreme temperature).",

            TriagePriority.Urgent =>
                "Urgent: one or more vital signs are moderately abnormal " +
                "(SpO2 90-93%, pulse 110-130 or 40-49, systolic BP 90-99 or 180-200, RR 24-30 or 8-11, " +
                "or moderate fever/hypothermia).",

            _ => "Normal: all provided vital signs are within acceptable ranges, " +
                 "or no vitals were entered."
        };
    }
}

/// <summary>Server-side physiological plausibility checks for every path that records vital signs.</summary>
public static class VitalSignValidator
{
    public static string? Validate(decimal? temp, int? pulse, int? systolic, int? diastolic, int? respRate, int? spo2)
    {
        if (temp is < 25m or > 45m) return "Temperature must be between 25 and 45 °C.";
        if (pulse is < 20 or > 220) return "Pulse must be between 20 and 220 bpm.";
        if (systolic is < 40 or > 250) return "Systolic BP must be between 40 and 250 mmHg.";
        if (diastolic is < 20 or > 200) return "Diastolic BP must be between 20 and 200 mmHg.";
        if (systolic.HasValue && diastolic.HasValue && diastolic >= systolic) return "Diastolic BP must be lower than systolic BP.";
        if (respRate is < 4 or > 60) return "Respiratory rate must be between 4 and 60 per minute.";
        if (spo2 is < 50 or > 100) return "Oxygen saturation must be between 50 and 100 %.";
        return null;
    }
}

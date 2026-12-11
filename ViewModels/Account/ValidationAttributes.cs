using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace ClinicAppointmentSystem.ViewModels.Account;

public static class InputPatterns
{
    /// <summary>Letters (any script, e.g. Amharic), combining marks, space, apostrophe, period and hyphen. No markup characters.</summary>
    public const string Name = @"^[\p{L}\p{M}][\p{L}\p{M}'’ .\-]*$";
    public const string NameMessage = "Use letters, spaces, apostrophes, periods and hyphens only.";
    public const string Phone = @"^\+?[0-9][0-9 \-()]{6,18}[0-9]$";
    public const string PhoneMessage = "Enter a valid phone number (digits, optional + prefix).";

    /// <summary>Canonical form used for uniqueness: digits with an optional leading +.</summary>
    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var p = Regex.Replace(phone.Trim(), @"[\s\-()]", "");
        return p;
    }
}

/// <summary>Date of birth must be a real past date (not in the future, not before 1900).</summary>
[AttributeUsage(AttributeTargets.Property)]
public class PastDateAttribute : ValidationAttribute
{
    public PastDateAttribute() : base("Enter a valid date of birth in the past.") { }
    public override bool IsValid(object? value)
    {
        if (value == null) return true; // [Required] handles presence
        var d = value is DateTime dt ? dt : default;
        return d.Date >= new DateTime(1900, 1, 1) && d.Date <= DateTime.UtcNow.Date.AddDays(1);
    }
}

using Microsoft.AspNetCore.Identity;

namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Extends the default Identity user with extra fields shared by all roles.
/// Every person in the system (Patient, Doctor, Receptionist, Admin) is an ApplicationUser.
/// Role-specific detail lives in PatientProfile or DoctorProfile.
/// </summary>
public class ApplicationUser : IdentityUser
{
    // ── Basic personal info ──────────────────────────────────────────────────

    /// <summary>First name of the user.</summary>
    [PersonalData]
    public string FirstName { get; set; } = string.Empty;

    /// <summary>Middle name of the user (required for patients).</summary>
    [PersonalData]
    public string? MiddleName { get; set; }

    /// <summary>Last name of the user.</summary>
    [PersonalData]
    public string LastName { get; set; } = string.Empty;

    /// <summary>Convenience property: "FirstName MiddleName LastName".</summary>
    public string FullName =>
        string.IsNullOrWhiteSpace(MiddleName)
            ? $"{FirstName} {LastName}"
            : $"{FirstName} {MiddleName} {LastName}";

    /// <summary>Date of birth – used for age calculations.</summary>
    [PersonalData]
    public DateTime? DateOfBirth { get; set; }

    /// <summary>M / F / Other.</summary>
    public string? Gender { get; set; }

    /// <summary>Profile picture path stored under wwwroot/uploads/.</summary>
    public string? ProfilePicturePath { get; set; }

    // ── Audit timestamps ─────────────────────────────────────────────────────

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Soft-delete flag – we never hard-delete users.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>True for accounts created by staff/bootstrap: the user must choose a new password at first login.</summary>
    public bool MustChangePassword { get; set; }

    // ── Navigation properties ────────────────────────────────────────────────

    /// <summary>Non-null when this user is a Patient.</summary>
    public PatientProfile? PatientProfile { get; set; }

    /// <summary>Non-null when this user is a Doctor.</summary>
    public DoctorProfile? DoctorProfile { get; set; }

    /// <summary>All notifications sent to this user.</summary>
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();

    /// <summary>Audit log entries created by this user.</summary>
    public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
}

namespace ClinicAppointmentSystem.Models;

/// <summary>
/// A clinic bank account that patients can use for online payments.
/// Only Administrators may add, edit, or deactivate bank accounts.
/// Patients can only view active accounts.
/// </summary>
public class BankAccount
{
    public int Id { get; set; }

    /// <summary>Name of the bank (e.g. "Commercial Bank of Ethiopia").</summary>
    public string BankName { get; set; } = string.Empty;

    /// <summary>Full name of the account holder.</summary>
    public string AccountHolderName { get; set; } = string.Empty;

    /// <summary>Bank account number (entered manually by admin — never hardcoded).</summary>
    public string AccountNumber { get; set; } = string.Empty;

    /// <summary>Branch name or code (optional).</summary>
    public string? BranchName { get; set; }

    /// <summary>Instructions shown to patients when they select this bank (optional).</summary>
    public string? PaymentInstructions { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>UserId of the admin who created this record.</summary>
    public string? CreatedByUserId { get; set; }
}

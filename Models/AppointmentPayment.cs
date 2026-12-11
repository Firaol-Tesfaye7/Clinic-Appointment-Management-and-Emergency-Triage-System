namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Records the payment for an appointment.
///
/// Cash flow:
///   1. Patient selects Cash at booking.
///   2. Patient arrives and pays 20% deposit at the clinic.
///   3. Receptionist records the deposit (IsDepositPaid = true, DepositAmount = 20%).
///   4. Appointment is confirmed after deposit is recorded.
///   5. Patient pays remaining 80% on the day of the appointment.
///   6. Receptionist records the remaining payment (AmountPaid reaches AmountCharged).
///
/// Online flow:
///   1. Patient selects Online at booking.
///   2. Patient makes a full 100% bank transfer and submits a transaction reference
///      and optionally uploads a screenshot.
///   3. Status → PendingVerification.
///   4. Receptionist verifies the transfer and either accepts (Status → Paid) or
///      rejects (Status → Rejected) the payment.
///   5. Appointment is confirmed after successful verification.
/// </summary>
public class AppointmentPayment
{
    public int Id { get; set; }

    // ── Foreign key ───────────────────────────────────────────────────────────

    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;

    // ── Payment method ────────────────────────────────────────────────────────

    /// <summary>Cash or Online bank transfer.</summary>
    public AppointmentPaymentMethod PaymentMethod { get; set; } = AppointmentPaymentMethod.Cash;

    // ── Fee amounts ───────────────────────────────────────────────────────────

    /// <summary>Total consultation fee locked in at approval time.</summary>
    public decimal TotalFee { get; set; }

    /// <summary>
    /// Deposit amount required before confirmation (20% of TotalFee for Cash).
    /// For Online payments this equals TotalFee (100% required).
    /// Server-calculated — never trusted from the browser.
    /// </summary>
    public decimal DepositAmount { get; set; }

    /// <summary>Remaining balance after deposit is paid (TotalFee − DepositAmount).</summary>
    public decimal RemainingAmount => TotalFee - AmountPaid;

    /// <summary>Total amount actually paid so far (deposit + any subsequent payments).</summary>
    public decimal AmountPaid { get; set; }

    // ── Cash deposit ──────────────────────────────────────────────────────────

    /// <summary>True when the 20% cash deposit has been recorded by the receptionist.</summary>
    public bool IsDepositPaid { get; set; }

    /// <summary>When the deposit was recorded.</summary>
    public DateTime? DepositPaidAt { get; set; }

    /// <summary>UserId of the receptionist who recorded the deposit payment.</summary>
    public string? DepositRecordedByUserId { get; set; }

    // ── Online payment / transaction reference ────────────────────────────────

    /// <summary>
    /// Bank selected by the patient for online payment.
    /// Null for Cash payments.
    /// </summary>
    public int? BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }

    /// <summary>Transaction reference number submitted by the patient.</summary>
    public string? TransactionReference { get; set; }

    /// <summary>
    /// Relative path to the uploaded payment evidence screenshot (if any).
    /// Stored under wwwroot/uploads/payments/{filename}.
    /// </summary>
    public string? EvidenceFilePath { get; set; }

    /// <summary>Original filename of the uploaded evidence (for display).</summary>
    public string? EvidenceFileName { get; set; }

    // ── Verification (receptionist) ───────────────────────────────────────────

    /// <summary>UserId of the receptionist who verified the online payment.</summary>
    public string? VerifiedByUserId { get; set; }

    /// <summary>When the payment was verified or rejected.</summary>
    public DateTime? VerifiedAt { get; set; }

    /// <summary>Reason provided when the receptionist rejects an online payment.</summary>
    public string? VerificationNotes { get; set; }

    // ── Status ────────────────────────────────────────────────────────────────

    public AppointmentPaymentStatus Status { get; set; } = AppointmentPaymentStatus.Unpaid;

    // ── Legacy / general ─────────────────────────────────────────────────────

    /// <summary>Free text notes recorded at payment time.</summary>
    public string? Notes { get; set; }

    // ── Audit ─────────────────────────────────────────────────────────────────

    /// <summary>UserId of the person who created this payment record.</summary>
    public string RecordedByUserId { get; set; } = string.Empty;

    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Concurrency token: prevents duplicate/parallel payment processing.</summary>
    [System.ComponentModel.DataAnnotations.Timestamp]
    public byte[]? RowVersion { get; set; }
}

/// <summary>
/// Whether the patient selected cash in-clinic or online bank transfer.
/// </summary>
public enum AppointmentPaymentMethod
{
    /// <summary>Pay cash at the clinic (20% deposit required before confirmation).</summary>
    Cash   = 0,

    /// <summary>Full 100% online bank transfer (requires receptionist verification).</summary>
    Online = 1
}

/// <summary>
/// Payment lifecycle status for an appointment payment.
/// </summary>
public enum AppointmentPaymentStatus
{
    /// <summary>No payment has been made yet.</summary>
    Unpaid              = 0,

    /// <summary>The 20% cash deposit has been paid; remaining 80% is due at appointment.</summary>
    DepositPaid         = 1,

    /// <summary>Online payment submitted by patient — awaiting receptionist verification.</summary>
    PendingVerification = 2,

    /// <summary>Full payment received (cash or online).</summary>
    Paid                = 3,

    /// <summary>Partial payment received (for edge cases).</summary>
    PartiallyPaid       = 4,

    /// <summary>Online payment rejected by receptionist after verification.</summary>
    Rejected            = 5,

    /// <summary>Payment refunded.</summary>
    Refunded            = 6
}

using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Pure, database-free payment business rules (unit-tested).
///   Online: 100% paid up front, verified by staff  -> Paid
///   Cash  : 20% advance verified/recorded          -> DepositPaid; remaining 80% recorded at the clinic -> Paid
/// </summary>
public static class PaymentRules
{
    public const decimal DepositPercent = 0.20m;
    private const decimal Tolerance = 0.005m;

    public static decimal DepositFor(decimal totalFee, AppointmentPaymentMethod method) =>
        method == AppointmentPaymentMethod.Online
            ? totalFee
            : Math.Round(totalFee * DepositPercent, 2, MidpointRounding.AwayFromZero);

    public static bool HasValidPrecision(decimal amount) => amount == Math.Round(amount, 2);

    public static string NormalizeReference(string? reference) =>
        (reference ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>Patient may submit/resubmit evidence only for an unpaid or rejected payment.</summary>
    public static bool CanSubmitEvidence(AppointmentPaymentStatus s) =>
        s == AppointmentPaymentStatus.Unpaid || s == AppointmentPaymentStatus.Rejected;

    /// <summary>Validates the amount a staff member confirms having received for the advance/full payment.</summary>
    public static string? ValidateReceivedAmount(decimal received, decimal depositRequired, decimal total, AppointmentPaymentMethod method)
    {
        if (received <= 0) return "Enter the amount actually received.";
        if (!HasValidPrecision(received)) return "Amount can have at most 2 decimal places.";
        if (method == AppointmentPaymentMethod.Online)
            return Math.Abs(received - total) <= Tolerance
                ? null
                : $"Online payments must be paid in full. Expected ETB {total:N2}, received ETB {received:N2}. Reject the payment or ask the patient to pay the correct amount.";
        if (received + Tolerance < depositRequired)
            return $"The minimum advance is ETB {depositRequired:N2} (20%). Received ETB {received:N2}.";
        if (received - Tolerance > total)
            return $"Amount exceeds the total fee of ETB {total:N2}.";
        return null;
    }

    public static AppointmentPaymentStatus StatusAfterAdvance(decimal amountPaid, decimal total) =>
        amountPaid + Tolerance >= total ? AppointmentPaymentStatus.Paid : AppointmentPaymentStatus.DepositPaid;

    public static string? ValidateRemaining(AppointmentPayment p, decimal amount)
    {
        if (p.PaymentMethod != AppointmentPaymentMethod.Cash) return "This is not a cash payment appointment.";
        if (p.Status != AppointmentPaymentStatus.DepositPaid && p.Status != AppointmentPaymentStatus.PartiallyPaid)
            return p.Status == AppointmentPaymentStatus.Paid
                ? "This appointment is already fully paid."
                : "The 20% advance must be recorded and verified before the remaining balance.";
        if (amount <= 0) return "Enter the amount received.";
        if (!HasValidPrecision(amount)) return "Amount can have at most 2 decimal places.";
        var remaining = p.TotalFee - p.AmountPaid;
        if (amount - Tolerance > remaining) return $"Amount exceeds the remaining balance of ETB {remaining:N2}.";
        return null;
    }

    /// <summary>An appointment may be confirmed only when the payment rule for its method is satisfied.</summary>
    public static bool IsApprovable(AppointmentPayment? p)
    {
        if (p == null || p.TotalFee <= 0) return false;
        if (p.PaymentMethod == AppointmentPaymentMethod.Online)
            return p.Status == AppointmentPaymentStatus.Paid && p.AmountPaid + Tolerance >= p.TotalFee;
        return (p.Status == AppointmentPaymentStatus.DepositPaid || p.Status == AppointmentPaymentStatus.PartiallyPaid || p.Status == AppointmentPaymentStatus.Paid)
               && p.AmountPaid + Tolerance >= p.DepositAmount;
    }
}

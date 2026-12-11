using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Appointments;

namespace ClinicAppointmentSystem.ViewModels.Receptionist;

/// <summary>
/// Used on the receptionist Approve/Reject form.
/// Carries the full appointment detail, the fee to lock in on approval,
/// and the payment record so the receptionist can see payment status.
/// </summary>
public class AppointmentApprovalViewModel
{
    public AppointmentDetailsViewModel Details { get; set; } = null!;

    [Range(0, 100000, ErrorMessage = "Fee must be between 0 and 100,000.")]
    [Display(Name = "Consultation Fee (ETB)")]
    public decimal ConsultationFee { get; set; }

    [StringLength(500)]
    [Display(Name = "Rejection Reason")]
    public string? RejectionReason { get; set; }

    /// <summary>Payment record for this appointment (if initiated).</summary>
    public AppointmentPayment? Payment { get; set; }
}

using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ClinicAppointmentSystem.ViewModels.Appointments;

/// <summary>
/// ViewModel for the appointment booking form.
/// Used by both patients (self-booking) and receptionists (booking on behalf of a patient).
/// </summary>
public class BookAppointmentViewModel
{
    // ── Patient Information (read-only, auto-retrieved from profile) ────────────

    /// <summary>Display name — read from the authenticated user, not submitted by the patient.</summary>
    public string? PatientDisplayName { get; set; }
    public string? PatientPhoneNumber { get; set; }
    public DateTime? PatientDateOfBirth { get; set; }
    public string? PatientGender { get; set; }
    public int? PatientProfileId { get; set; }

    // ── Appointment Information ───────────────────────────────────────────────

    [Required(ErrorMessage = "Please select a department.")]
    [Display(Name = "Department")]
    public int DepartmentId { get; set; }
    public IEnumerable<SelectListItem> DepartmentList { get; set; } = [];

    [Required(ErrorMessage = "Please select a doctor.")]
    [Display(Name = "Doctor")]
    public int DoctorProfileId { get; set; }
    public IEnumerable<SelectListItem> DoctorList { get; set; } = [];

    [Required(ErrorMessage = "Please select a service.")]
    [Display(Name = "Service")]
    public int MedicalServiceId { get; set; }
    public IEnumerable<SelectListItem> ServiceList { get; set; } = [];

    [Required(ErrorMessage = "Please select a date.")]
    [DataType(DataType.Date)]
    [Display(Name = "Appointment Date")]
    public DateOnly AppointmentDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessage = "Please select a start time.")]
    [Display(Name = "Start Time")]
    public TimeOnly StartTime { get; set; }

    [Required(ErrorMessage = "Please select an appointment type.")]
    [Display(Name = "Appointment Type")]
    public AppointmentType AppointmentType { get; set; } = AppointmentType.FirstVisit;

    // ── Payment method ────────────────────────────────────────────────────────

    [Required(ErrorMessage = "Please select a payment method.")]
    [Display(Name = "Payment Method")]
    public AppointmentPaymentMethod PaymentMethod { get; set; } = AppointmentPaymentMethod.Cash;

    /// <summary>Selected bank account for online payment. Required when PaymentMethod = Online.</summary>
    [Display(Name = "Bank")]
    public int? BankAccountId { get; set; }

    /// <summary>Active bank accounts available for online payment (loaded from DB).</summary>
    public IList<BankAccount> ActiveBankAccounts { get; set; } = new List<BankAccount>();

    /// <summary>Estimated consultation fee (for display only — server recalculates on submit).</summary>
    public decimal? EstimatedFee { get; set; }

    // ── Payment evidence (submitted at booking time for both Cash and Online) ──

    /// <summary>
    /// Transaction / receipt reference number submitted at booking.
    /// Required for both Cash (deposit receipt) and Online (bank transfer ref).
    /// </summary>
    [Required(ErrorMessage = "Transaction / receipt reference number is required.")]
    [StringLength(200)]
    [Display(Name = "Transaction / Receipt Reference Number")]
    public string? TransactionReference { get; set; }

    /// <summary>Uploaded screenshot or receipt file (optional).</summary>
    [Display(Name = "Payment Screenshot / Receipt")]
    public IFormFile? EvidenceFile { get; set; }

    [Required(ErrorMessage = "Please describe your reason for visiting.")]
    [StringLength(1000)]
    [Display(Name = "Reason for Visit")]
    public string ReasonForVisit { get; set; } = string.Empty;

    [StringLength(2000)]
    [Display(Name = "Symptoms")]
    public string? Symptoms { get; set; }

    [Display(Name = "Duration of Symptoms")]
    public SymptomDuration? DurationOfSymptoms { get; set; }

    [Required(ErrorMessage = "Please indicate whether you have visited before.")]
    [Display(Name = "Previous Visit")]
    public bool PreviousVisit { get; set; }

    // ── Medical Information (optional, pre-filled from profile) ────────────────

    [StringLength(1000)]
    [Display(Name = "Existing Medical Conditions")]
    public string? MedicalConditions { get; set; }

    [StringLength(1000)]
    [Display(Name = "Current Medications")]
    public string? CurrentMedications { get; set; }

    [StringLength(1000)]
    [Display(Name = "Allergies")]
    public string? AllergyNotes { get; set; }

    [StringLength(1000)]
    [Display(Name = "Additional Notes")]
    public string? AdditionalNotes { get; set; }

    // ── Receptionist-only: patient selection ─────────────────────────────────

    [Display(Name = "Patient")]
    public string? PatientUserId { get; set; }  // populated by receptionist
    public IEnumerable<SelectListItem> PatientList { get; set; } = [];
}

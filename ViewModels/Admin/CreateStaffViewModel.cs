using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.ViewModels.Account;

namespace ClinicAppointmentSystem.ViewModels.Admin;

public class CreateStaffViewModel
{
    [Required, EmailAddress, StringLength(256)] [Display(Name = "Email (login)")]
    public string Email { get; set; } = string.Empty;
    [Required, StringLength(100), RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)] [Display(Name = "First Name")]
    public string FirstName { get; set; } = string.Empty;
    [StringLength(100), RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)] [Display(Name = "Middle Name")]
    public string? MiddleName { get; set; }
    [Required, StringLength(100), RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)] [Display(Name = "Last Name")]
    public string LastName { get; set; } = string.Empty;
    [Required, StringLength(30), RegularExpression(InputPatterns.Phone, ErrorMessage = InputPatterns.PhoneMessage)] [Display(Name = "Phone Number")]
    public string PhoneNumber { get; set; } = string.Empty;
    [Required] public string Role { get; set; } = "Receptionist";
    [StringLength(50)] [Display(Name = "License Number (nurses)")] public string? LicenseNumber { get; set; }
    [Display(Name = "Department (nurses)")] public int? DepartmentId { get; set; }
    [Range(0, 60)] [Display(Name = "Years of Experience (nurses)")] public int YearsOfExperience { get; set; }
}

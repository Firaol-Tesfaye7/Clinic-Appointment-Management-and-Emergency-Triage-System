using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ClinicAppointmentSystem.ViewModels.Admin;

public class ConsultationFeeListItemViewModel
{
    public int Id { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
    public string? DoctorName { get; set; }   // null = department default
    public AppointmentType AppointmentType { get; set; }
    public decimal Fee { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ConsultationFeeFormViewModel
{
    public int Id { get; set; }   // 0 = create

    [Required(ErrorMessage = "Please select a department.")]
    [Display(Name = "Department")]
    public int DepartmentId { get; set; }
    public IEnumerable<SelectListItem> DepartmentList { get; set; } = [];

    [Display(Name = "Doctor (leave blank for department default)")]
    public int? DoctorProfileId { get; set; }
    public IEnumerable<SelectListItem> DoctorList { get; set; } = [];

    [Required]
    [Display(Name = "Appointment Type")]
    public AppointmentType AppointmentType { get; set; } = AppointmentType.FirstVisit;

    [Required]
    [Range(0, 100000, ErrorMessage = "Fee must be between 0 and 100,000.")]
    [Display(Name = "Consultation Fee (ETB)")]
    public decimal Fee { get; set; }
}

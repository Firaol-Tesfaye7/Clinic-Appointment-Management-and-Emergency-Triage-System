namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Many-to-many link between a doctor and a medical service.
/// A doctor can provide many services; a service can be provided by many doctors.
/// The assignment is created/managed by an Admin (Admin → Doctor Services).
///
/// BOOKING RULE: a patient may only book (doctor, service) pairs that exist
/// in this table. The pair must also share the same department — the doctor's
/// department and the service's department — which is enforced when the
/// admin assigns (only same-department services are offered) and re-validated
/// on the backend at booking time.
///
/// MIGRATION NOTE: the table is seeded (in the migration's Up()) with every
/// (doctor, service) pair that shares a department, so existing behaviour —
/// any doctor serving any service of their own department — is preserved
/// for all existing doctors and services.
/// </summary>
public class DoctorServiceAssignment
{
    public int DoctorProfileId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;

    public int MedicalServiceId { get; set; }
    public MedicalService Service { get; set; } = null!;

    /// <summary>Admin user who created/last replaced this assignment.</summary>
    public string? AssignedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

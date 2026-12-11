using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Data;

/// <summary>
/// Central EF Core DbContext for the entire application.
/// Inherits from IdentityDbContext so that ASP.NET Core Identity tables
/// (AspNetUsers, AspNetRoles, etc.) are managed here alongside our own tables.
/// </summary>
public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    // ── Our domain tables ─────────────────────────────────────────────────────

    public DbSet<PatientProfile>  PatientProfiles  { get; set; }
    public DbSet<DoctorProfile>   DoctorProfiles   { get; set; }
    public DbSet<NurseProfile>    NurseProfiles    { get; set; }
    public DbSet<NurseAssignment> NurseAssignments { get; set; }
    public DbSet<NurseShift>      NurseShifts      { get; set; }
    public DbSet<Department>      Departments      { get; set; }
    public DbSet<MedicalService>  MedicalServices  { get; set; }
    public DbSet<DoctorServiceAssignment> DoctorServiceAssignments { get; set; }
    public DbSet<DoctorSchedule>  DoctorSchedules  { get; set; }
    public DbSet<Appointment>     Appointments     { get; set; }
    public DbSet<EarlyReleaseRequest> EarlyReleaseRequests { get; set; }
    public DbSet<ConsultationFeeConfig> ConsultationFeeConfigs { get; set; }
    public DbSet<AppointmentPayment>    AppointmentPayments    { get; set; }
    public DbSet<BankAccount>           BankAccounts           { get; set; }
    public DbSet<TriageCase>      TriageCases      { get; set; }
    public DbSet<TriageVitalReading> TriageVitalReadings { get; set; }
    public DbSet<Consultation>    Consultations    { get; set; }
    public DbSet<ConsultationAddendum> ConsultationAddenda { get; set; }
    public DbSet<Notification>    Notifications    { get; set; }
    public DbSet<AuditLog>        AuditLogs        { get; set; }
    public DbSet<EmailVerificationCode> EmailVerificationCodes { get; set; }
    public DbSet<PendingRegistration> PendingRegistrations { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Must call base first so Identity tables are configured correctly.
        base.OnModelCreating(builder);

        // ── ApplicationUser ───────────────────────────────────────────────────

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.FirstName).HasMaxLength(100).IsRequired();
            e.Property(u => u.MiddleName).HasMaxLength(100);
            e.Property(u => u.LastName).HasMaxLength(100).IsRequired();
            e.Property(u => u.Gender).HasMaxLength(20);
        });

        // ── PatientProfile ────────────────────────────────────────────────────

        builder.Entity<PatientProfile>(e =>
        {
            // One-to-one with ApplicationUser
            e.HasOne(p => p.User)
             .WithOne(u => u.PatientProfile)
             .HasForeignKey<PatientProfile>(p => p.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            e.Property(p => p.BloodType).HasMaxLength(5);
            e.Property(p => p.Allergies).HasMaxLength(500);
            e.Property(p => p.ChronicConditions).HasMaxLength(500);
            e.Property(p => p.CurrentMedications).HasMaxLength(500);
            e.Property(p => p.EmergencyContactName).HasMaxLength(200);
            e.Property(p => p.EmergencyContactRelationship).HasMaxLength(50);
            e.Property(p => p.EmergencyContactPhone).HasMaxLength(20);
            e.Property(p => p.Address).HasMaxLength(500);
        });

        // ── DoctorProfile ─────────────────────────────────────────────────────

        builder.Entity<DoctorProfile>(e =>
        {
            e.HasOne(d => d.User)
             .WithOne(u => u.DoctorProfile)
             .HasForeignKey<DoctorProfile>(d => d.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(d => d.Department)
             .WithMany(dep => dep.Doctors)
             .HasForeignKey(d => d.DepartmentId)
             .OnDelete(DeleteBehavior.Restrict); // don't delete department if doctors exist

            e.Property(d => d.Specialization).HasMaxLength(200).IsRequired();
            e.Property(d => d.LicenseNumber).HasMaxLength(100);
        });

        // ── NurseProfile ──────────────────────────────────────────────────────

        builder.HasSequence<long>("PatientNumberSeq").StartsAt(1).IncrementsBy(1);

        builder.Entity<PendingRegistration>(e =>
        {
            e.HasIndex(x => x.NormalizedEmail).IsUnique();
            e.Property(x => x.DateOfBirth).HasColumnType("date");
        });

        builder.Entity<ApplicationUser>().HasIndex(u => u.PhoneNumber)
            .IsUnique().HasFilter("[PhoneNumber] IS NOT NULL").HasDatabaseName("UX_AspNetUsers_PhoneNumber");

        builder.Entity<PatientProfile>().HasIndex(p => p.PatientNumber)
            .IsUnique().HasFilter("[PatientNumber] IS NOT NULL").HasDatabaseName("UX_PatientProfiles_PatientNumber");

        builder.Entity<AppointmentPayment>().HasIndex(p => p.TransactionReference)
            .IsUnique().HasFilter("[TransactionReference] IS NOT NULL").HasDatabaseName("UX_AppointmentPayments_TransactionReference");

        builder.Entity<NurseProfile>(e =>
        {
            // One-to-one with ApplicationUser
            e.HasOne(n => n.User)
             .WithOne()  // ApplicationUser does not have a NurseProfile nav property
             .HasForeignKey<NurseProfile>(n => n.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            // Optional department link
            e.HasOne(n => n.Department)
             .WithMany()
             .HasForeignKey(n => n.DepartmentId)
             .OnDelete(DeleteBehavior.SetNull);

            e.Property(n => n.LicenseNumber).HasMaxLength(100);
            e.Property(n => n.Bio).HasMaxLength(1000);

            e.HasIndex(n => n.UserId).IsUnique();
        });

        // ── NurseAssignment ──────────────────────────────────────────────────

        builder.Entity<NurseAssignment>(e =>
        {
            e.HasOne(a => a.TriageCase)
             .WithMany(t => t.NurseAssignments)
             .HasForeignKey(a => a.TriageCaseId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(a => a.Nurse)
             .WithMany(n => n.Assignments)
             .HasForeignKey(a => a.NurseProfileId)
             .OnDelete(DeleteBehavior.Restrict); // don't delete nurse if assignments exist

            e.Property(a => a.AssignedByUserId).HasMaxLength(450).IsRequired();
            e.Property(a => a.ReleaseReason).HasMaxLength(500);
            e.Property(a => a.HandoverNotes).HasMaxLength(2000);

            // RowVersion for accept-race protection
            e.Property(a => a.RowVersion).IsRowVersion();

            // Index for "active assignments for this nurse" queries
            e.HasIndex(a => new { a.NurseProfileId, a.Status });
            e.HasIndex(a => a.TriageCaseId);
        });

        // ── NurseShift ────────────────────────────────────────────────────────

        builder.Entity<NurseShift>(e =>
        {
            e.HasOne(s => s.Nurse)
             .WithMany(n => n.Shifts)
             .HasForeignKey(s => s.NurseProfileId)
             .OnDelete(DeleteBehavior.Restrict); // don't delete nurse if shifts exist

            e.Property(s => s.HandoverNotes).HasMaxLength(2000);

            // RowVersion for race protection when starting/ending shifts
            e.Property(s => s.RowVersion).IsRowVersion();

            // Index for "active shift for this nurse" queries
            e.HasIndex(s => new { s.NurseProfileId, s.Status });
        });

        // ── Department ────────────────────────────────────────────────────────

        builder.Entity<Department>(e =>
        {
            e.Property(d => d.Name).HasMaxLength(200).IsRequired();
            e.Property(d => d.Description).HasMaxLength(1000);
            e.HasIndex(d => d.Name).IsUnique(); // no two departments with the same name
        });

        // ── MedicalService ────────────────────────────────────────────────────

        builder.Entity<MedicalService>(e =>
        {
            e.HasOne(s => s.Department)
             .WithMany(d => d.Services)
             .HasForeignKey(s => s.DepartmentId)
             .OnDelete(DeleteBehavior.Restrict);

            e.Property(s => s.Name).HasMaxLength(200).IsRequired();
            e.Property(s => s.Fee).HasColumnType("decimal(10,2)");
        });

        // ── DoctorServiceAssignment (doctor ↔ service, many-to-many) ────────

        builder.Entity<DoctorServiceAssignment>(e =>
        {
            e.HasKey(a => new { a.DoctorProfileId, a.MedicalServiceId });
            e.HasOne(a => a.Doctor)
             .WithMany(d => d.ServiceAssignments)
             .HasForeignKey(a => a.DoctorProfileId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(a => a.Service)
             .WithMany(s => s.DoctorAssignments)
             .HasForeignKey(a => a.MedicalServiceId)
             .OnDelete(DeleteBehavior.Cascade);
            e.Property(a => a.AssignedByUserId).HasMaxLength(450);
            e.HasIndex(a => a.MedicalServiceId);
        });

        // ── DoctorSchedule ────────────────────────────────────────────────────

        builder.Entity<DoctorSchedule>(e =>
        {
            e.HasOne(s => s.Doctor)
             .WithMany(d => d.Schedules)
             .HasForeignKey(s => s.DoctorProfileId)
             .OnDelete(DeleteBehavior.Cascade);

            // FILTERED unique index: only one ACTIVE schedule (Pending/Approved/AutoApproved)
            // per doctor per date. Declined schedules are EXCLUDED, so a doctor can request
            // the same date again after a decline or cancel.
            //
            // SQL Server filtered indexes use a WHERE clause. ApprovalStatus values:
            //   0 = Pending, 1 = Approved, 2 = Declined, 3 = AutoApproved
            // We exclude Declined (2) so declined rows don't block new requests.
            e.HasIndex(s => new { s.DoctorProfileId, s.ScheduleDate })
             .IsUnique()
             .HasFilter("[ApprovalStatus] <> 2")
             .HasDatabaseName("IX_DoctorSchedules_DoctorProfileId_Date_Active");

            // Remove the old non-filtered unique index — the filtered one replaces it.
            // (EF will drop the old index and create the new one in the migration.)

            e.Property(s => s.RowVersion).IsRowVersion();

            // Phase 8: approval workflow fields
            e.Property(s => s.RequestedByUserId).HasMaxLength(450);
            e.Property(s => s.ReviewedByUserId).HasMaxLength(450);
            e.Property(s => s.DeclineReason).HasMaxLength(500);

            // Index for fast "pending requests" query
            e.HasIndex(s => s.ApprovalStatus);
        });

        // ── Appointment ───────────────────────────────────────────────────────

        builder.Entity<Appointment>(e =>
        {
            // Interval booking: no filtered unique index on a slot id.
            // Double-booking is prevented by:
            //   1. An application-level overlap check in BookAsync/RescheduleAsync.
            //   2. A RowVersion touch on the DoctorSchedule row in the same SaveChanges
            //      so two concurrent bookings that both pass the overlap check conflict.
            // The database does NOT enforce interval exclusion by itself.

            // CHECK constraint: StartTime must be before EndTime.
            e.ToTable(t => t.HasCheckConstraint("CK_Appointments_StartTime_EndTime",
                "[StartTime] < [EndTime]"));

            e.HasOne(a => a.Patient)
             .WithMany(p => p.Appointments)
             .HasForeignKey(a => a.PatientProfileId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(a => a.Doctor)
             .WithMany(d => d.Appointments)
             .HasForeignKey(a => a.DoctorProfileId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(a => a.DoctorSchedule)
             .WithMany(s => s.Appointments)
             .HasForeignKey(a => a.DoctorScheduleId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(a => a.MedicalService)
             .WithMany(s => s.Appointments)
             .HasForeignKey(a => a.MedicalServiceId)
             .OnDelete(DeleteBehavior.Restrict);

            e.Property(a => a.AppointmentNumber).HasMaxLength(30).IsRequired();
            // Unique index so the timestamp+random number can never collide at DB level.
            e.HasIndex(a => a.AppointmentNumber).IsUnique();
            e.Property(a => a.ReasonForVisit).HasMaxLength(1000);
            e.Property(a => a.Symptoms).HasMaxLength(2000);
            e.Property(a => a.MedicalConditions).HasMaxLength(1000);
            e.Property(a => a.CurrentMedications).HasMaxLength(1000);
            e.Property(a => a.AllergyNotes).HasMaxLength(1000);
            e.Property(a => a.AdditionalNotes).HasMaxLength(1000);
            e.Property(a => a.DoctorNotes).HasMaxLength(2000);
            e.Property(a => a.CancellationReason).HasMaxLength(500);
            e.Property(a => a.RejectionReason).HasMaxLength(500);
            e.Property(a => a.ReviewedByUserId).HasMaxLength(450);
            e.Property(a => a.ConsultationFee).HasColumnType("decimal(10,2)");
            e.Property(a => a.RowVersion).IsRowVersion();
        });

        // ── EarlyReleaseRequest (doctor requests, receptionist approves) ────
        builder.Entity<EarlyReleaseRequest>(e =>
        {
            e.HasOne(r => r.Appointment)
             .WithMany(a => a.EarlyReleaseRequests)
             .HasForeignKey(r => r.AppointmentId)
             .OnDelete(DeleteBehavior.Restrict);

            e.Property(r => r.RequestedByUserId).HasMaxLength(450).IsRequired();
            e.Property(r => r.ReviewedByUserId).HasMaxLength(450);
            e.Property(r => r.RejectionReason).HasMaxLength(500);

            // Only ONE Pending request per appointment (filtered unique index;
            // status values: 0 = Pending, 1 = Approved, 2 = Rejected).
            e.HasIndex(r => new { r.AppointmentId, r.Status })
             .IsUnique()
             .HasFilter("[Status] = 0")
             .HasDatabaseName("UX_EarlyReleaseRequests_OnePendingPerAppointment");

            e.HasIndex(r => r.Status);
            e.HasIndex(r => r.DoctorScheduleId);
        });

        builder.Entity<ConsultationFeeConfig>(e =>
        {
            e.HasOne(c => c.Department)
             .WithMany()
             .HasForeignKey(c => c.DepartmentId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(c => c.Doctor)
             .WithMany()
             .HasForeignKey(c => c.DoctorProfileId)
             .OnDelete(DeleteBehavior.Restrict);

            e.Property(c => c.Fee).HasColumnType("decimal(10,2)");
            e.Property(c => c.SetByUserId).HasMaxLength(450);

            // A doctor can have at most one fee per AppointmentType (unique per doctor+type).
            // A department can have at most one default fee per AppointmentType (unique per dept+type when DoctorProfileId is null).
            // Enforced at application level; no filtered unique index to keep it simple.
        });

        // ── AppointmentPayment ────────────────────────────────────────────────

        builder.Entity<AppointmentPayment>(e =>
        {
            e.HasOne(p => p.Appointment)
             .WithMany()
             .HasForeignKey(p => p.AppointmentId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(p => p.BankAccount)
             .WithMany()
             .HasForeignKey(p => p.BankAccountId)
             .OnDelete(DeleteBehavior.SetNull);

            e.Property(p => p.TotalFee).HasColumnType("decimal(10,2)");
            e.Property(p => p.DepositAmount).HasColumnType("decimal(10,2)");
            e.Property(p => p.AmountPaid).HasColumnType("decimal(10,2)");
            e.Property(p => p.TransactionReference).HasMaxLength(200);
            e.Property(p => p.EvidenceFilePath).HasMaxLength(500);
            e.Property(p => p.EvidenceFileName).HasMaxLength(260);
            e.Property(p => p.VerifiedByUserId).HasMaxLength(450);
            e.Property(p => p.VerificationNotes).HasMaxLength(1000);
            e.Property(p => p.DepositRecordedByUserId).HasMaxLength(450);
            e.Property(p => p.Notes).HasMaxLength(1000);
            e.Property(p => p.RecordedByUserId).HasMaxLength(450).IsRequired();

            // Unique: one payment record per appointment
            e.HasIndex(p => p.AppointmentId).IsUnique();
        });

        // ── TriageCase ────────────────────────────────────────────────────────

        builder.Entity<TriageCase>(e =>
        {
            // PatientProfile is optional (walk-in support)
            e.HasOne(t => t.Patient)
             .WithMany(p => p.TriageCases)
             .HasForeignKey(t => t.PatientProfileId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(t => t.AssignedDoctor)
             .WithMany()
             .HasForeignKey(t => t.AssignedDoctorProfileId)
             .OnDelete(DeleteBehavior.SetNull);

            e.Property(t => t.CaseNumber).HasMaxLength(30).IsRequired();
            e.HasIndex(t => t.CaseNumber).IsUnique(); // collision-safe references

            e.Property(t => t.ChiefComplaint).HasMaxLength(500).IsRequired();
            e.Property(t => t.Symptoms).HasMaxLength(2000).IsRequired();
            e.Property(t => t.TemperatureCelsius).HasColumnType("decimal(4,1)");
            e.Property(t => t.WalkInName).HasMaxLength(200);
            e.Property(t => t.WalkInGender).HasMaxLength(20);

            // RowVersion for "Take case" race protection
            e.Property(t => t.RowVersion).IsRowVersion();

            // Triage Nurse assignment (optional FK)
            // Use Restrict (No Action) to avoid SQL Server cascade cycle:
            // TriageCase → NurseAssignment is Cascade, so NurseProfile → TriageCase
            // must not be SetNull/Cascade.
            e.HasOne(t => t.AssignedNurse)
             .WithMany()
             .HasForeignKey(t => t.AssignedNurseProfileId)
             .OnDelete(DeleteBehavior.Restrict);

            // Option A additions
            e.Property(t => t.TreatmentNotes).HasMaxLength(4000);
            e.Property(t => t.ReassignedReason).HasMaxLength(500);
            e.Property(t => t.ReassignedByUserId).HasMaxLength(450);
        });

        // ── TriageVitalReading ────────────────────────────────────────────────

        // ── Consultation (clinical record) ────────────────────────────────────
        // Restrict everywhere: medical history must never disappear through a cascade.
        builder.Entity<Consultation>(e =>
        {
            e.HasOne(c => c.Appointment).WithOne().HasForeignKey<Consultation>(c => c.AppointmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Patient).WithMany().HasForeignKey(c => c.PatientProfileId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Doctor).WithMany().HasForeignKey(c => c.DoctorProfileId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(c => c.AppointmentId).IsUnique();                       // one record per appointment
            e.HasIndex(c => new { c.PatientProfileId, c.CreatedAt });         // patient history
            e.HasIndex(c => new { c.DoctorProfileId, c.PatientProfileId });   // doctor's patients
            e.Property(c => c.ClinicalNotes).HasMaxLength(4000);
            e.Property(c => c.Diagnosis).HasMaxLength(1000);
            e.Property(c => c.TreatmentPlan).HasMaxLength(2000);
            e.Property(c => c.Prescriptions).HasMaxLength(2000);
            e.Property(c => c.FollowUpInstructions).HasMaxLength(1000);
        });
        builder.Entity<ConsultationAddendum>(e =>
        {
            e.HasOne(a => a.Consultation).WithMany(c => c.Addenda).HasForeignKey(a => a.ConsultationId).OnDelete(DeleteBehavior.Restrict);
            e.Property(a => a.Text).HasMaxLength(2000).IsRequired();
            e.Property(a => a.AuthorUserId).HasMaxLength(450).IsRequired();
            e.Property(a => a.AuthorName).HasMaxLength(200).IsRequired();
            e.HasIndex(a => new { a.ConsultationId, a.CreatedAt });
        });

        builder.Entity<TriageVitalReading>(e =>
        {
            e.HasOne(v => v.TriageCase)
             .WithMany(t => t.VitalReadings)
             .HasForeignKey(v => v.TriageCaseId)
             .OnDelete(DeleteBehavior.Cascade);

            e.Property(v => v.RecordedByUserId).HasMaxLength(450).IsRequired();
            e.Property(v => v.RecordedByName).HasMaxLength(200).IsRequired();
            e.Property(v => v.ObservationNotes).HasMaxLength(2000);
            e.Property(v => v.TemperatureCelsius).HasColumnType("decimal(4,1)");

            // Index for fast "history for this case, ordered by time" query
            e.HasIndex(v => new { v.TriageCaseId, v.RecordedAt });
        });

        // ── Notification ──────────────────────────────────────────────────────

        builder.Entity<Notification>(e =>
        {
            e.HasOne(n => n.User)
             .WithMany(u => u.Notifications)
             .HasForeignKey(n => n.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            e.Property(n => n.Title).HasMaxLength(200).IsRequired();
            e.Property(n => n.Message).HasMaxLength(1000).IsRequired();
            e.Property(n => n.ActionUrl).HasMaxLength(500);

            // Index so we can quickly count unread notifications per user.
            e.HasIndex(n => new { n.UserId, n.IsRead });
        });

        // ── AuditLog ──────────────────────────────────────────────────────────

        builder.Entity<AuditLog>(e =>
        {
            // Nullable FK: system actions have no user.
            e.HasOne(a => a.User)
             .WithMany(u => u.AuditLogs)
             .HasForeignKey(a => a.UserId)
             .OnDelete(DeleteBehavior.SetNull);

            e.Property(a => a.Action).HasMaxLength(100).IsRequired();
            e.Property(a => a.Description).HasMaxLength(1000).IsRequired();
            e.Property(a => a.EntityName).HasMaxLength(100);
            e.Property(a => a.EntityId).HasMaxLength(50);
            e.Property(a => a.IpAddress).HasMaxLength(45);

            // Index for fast filtering by entity type/id and by user.
            e.HasIndex(a => new { a.EntityName, a.EntityId });
            e.HasIndex(a => a.UserId);
            e.HasIndex(a => a.CreatedAt);
        });

        // ── EmailVerificationCode ─────────────────────────────────────────────

        builder.Entity<EmailVerificationCode>(e =>
        {
            e.HasOne(c => c.User)
             .WithMany()
             .HasForeignKey(c => c.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            e.Property(c => c.UserId).HasMaxLength(450).IsRequired();
            e.Property(c => c.CodeHash).HasMaxLength(128).IsRequired();

            // Index to quickly find the latest active code for a user.
            e.HasIndex(c => new { c.UserId, c.IsUsed });
        });
    }
}

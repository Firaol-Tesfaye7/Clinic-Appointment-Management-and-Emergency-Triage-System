using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Doctor;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Services;

public interface IConsultationService
{
    /// <summary>Record for the assigned doctor (creates an empty view if none yet). Null when the appointment does not exist or is not this doctor's.</summary>
    Task<ConsultationViewModel?> GetForDoctorAsync(int appointmentId, string doctorUserId);
    /// <summary>Saves a draft or finalizes. Only the assigned doctor, only while checked in, never after finalization.</summary>
    Task<(bool Success, string? Error)> SaveAsync(ConsultationInput input, bool finalize, string doctorUserId);
    /// <summary>Adds an append-only addendum to a finalized record (assigned doctor only).</summary>
    Task<(bool Success, string? Error)> AddAddendumAsync(int appointmentId, string text, string doctorUserId, string doctorName);
    /// <summary>The patient's own finalized record. Null if absent, not finalized, or not theirs.</summary>
    Task<ConsultationViewModel?> GetFinalizedForPatientAsync(int appointmentId, string patientUserId);
    /// <summary>Consultations written by this doctor for this patient.</summary>
    Task<IList<ConsultationHistoryItem>> GetHistoryForDoctorAsync(int doctorProfileId, string patientUserId);
}

public class ConsultationService : IConsultationService
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<ConsultationService> _logger;
    public ConsultationService(ApplicationDbContext db, ILogger<ConsultationService> logger) { _db = db; _logger = logger; }

    private static DateOnly TodayInClinic() => DateOnly.FromDateTime(ClinicTime.ToClinic(DateTime.UtcNow));

    private static ConsultationViewModel Map(Appointment a, Consultation? c) => new()
    {
        AppointmentId = a.Id,
        AppointmentNumber = a.AppointmentNumber,
        AppointmentStatus = a.Status,
        PatientName = a.Patient.User.FullName,
        DoctorName = "Dr. " + a.Doctor.User.FullName,
        AppointmentDate = a.DoctorSchedule.ScheduleDate,
        Exists = c != null,
        IsFinalized = c?.IsFinalized ?? false,
        FinalizedAt = c?.FinalizedAt,
        CanWrite = ConsultationRules.CanWrite(a.Status) && !(c?.IsFinalized ?? false),
        ClinicalNotes = c?.ClinicalNotes, Diagnosis = c?.Diagnosis, TreatmentPlan = c?.TreatmentPlan,
        Prescriptions = c?.Prescriptions, FollowUpInstructions = c?.FollowUpInstructions, FollowUpDate = c?.FollowUpDate,
        Addenda = c == null ? [] : c.Addenda.OrderBy(x => x.CreatedAt).Select(x => new AddendumItem(x.Text, x.AuthorName, x.CreatedAt)).ToList()
    };

    private IQueryable<Appointment> AppointmentsWithContext() => _db.Appointments
        .Include(a => a.Patient).ThenInclude(p => p.User)
        .Include(a => a.Doctor).ThenInclude(d => d.User)
        .Include(a => a.DoctorSchedule);

    public async Task<ConsultationViewModel?> GetForDoctorAsync(int appointmentId, string doctorUserId)
    {
        var a = await AppointmentsWithContext().AsNoTracking().FirstOrDefaultAsync(x => x.Id == appointmentId);
        if (a == null || a.Doctor.UserId != doctorUserId) return null;
        var c = await _db.Consultations.AsNoTracking().Include(x => x.Addenda).FirstOrDefaultAsync(x => x.AppointmentId == appointmentId);
        return Map(a, c);
    }

    public async Task<(bool Success, string? Error)> SaveAsync(ConsultationInput input, bool finalize, string doctorUserId)
    {
        var a = await AppointmentsWithContext().FirstOrDefaultAsync(x => x.Id == input.AppointmentId);
        if (a == null || a.Doctor.UserId != doctorUserId)
            return (false, "You are not the assigned doctor for this appointment.");
        if (!ConsultationRules.CanWrite(a.Status))
            return (false, "A consultation can only be recorded while the patient is checked in.");

        var c = await _db.Consultations.FirstOrDefaultAsync(x => x.AppointmentId == a.Id);
        if (c != null && !ConsultationRules.CanEditContent(c.IsFinalized))
            return (false, "This consultation is finalized. Add an addendum instead of editing it.");

        var notes = ConsultationRules.Norm(input.ClinicalNotes);
        var dx = ConsultationRules.Norm(input.Diagnosis);
        var plan = ConsultationRules.Norm(input.TreatmentPlan);
        var rx = ConsultationRules.Norm(input.Prescriptions);
        var fu = ConsultationRules.Norm(input.FollowUpInstructions);

        var err = ConsultationRules.ValidateLengths(notes, dx, plan, rx, fu)
               ?? ConsultationRules.ValidateFollowUpDate(input.FollowUpDate, TodayInClinic())
               ?? (finalize ? ConsultationRules.ValidateForFinalize(notes, dx) : null);
        if (err != null) return (false, err);

        var now = DateTime.UtcNow;
        var isNew = c == null;
        c ??= _db.Consultations.Add(new Consultation
        {
            AppointmentId = a.Id, PatientProfileId = a.PatientProfileId, DoctorProfileId = a.DoctorProfileId, CreatedAt = now
        }).Entity;
        c.ClinicalNotes = notes; c.Diagnosis = dx; c.TreatmentPlan = plan; c.Prescriptions = rx;
        c.FollowUpInstructions = fu; c.FollowUpDate = input.FollowUpDate; c.UpdatedAt = now;
        if (finalize) { c.IsFinalized = true; c.FinalizedAt = now; }

        // The audit row is saved in the same transaction as the clinical change; it records WHO did WHAT, never the clinical content.
        _db.AuditLogs.Add(new AuditLog
        {
            Action = finalize ? "Consultation.Finalized" : (isNew ? "Consultation.Created" : "Consultation.DraftSaved"),
            Description = $"{(finalize ? "Finalized" : "Saved draft of")} consultation for appointment {a.AppointmentNumber}.",
            EntityName = "Appointment", EntityId = a.Id.ToString(), UserId = doctorUserId, CreatedAt = now
        });
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { _db.ChangeTracker.Clear(); return (false, "The record was changed in another window. Reload and try again."); }
        catch (DbUpdateException ex) { _logger.LogWarning(ex, "Consultation save conflict for appointment {Id}", a.Id); _db.ChangeTracker.Clear(); return (false, "The record could not be saved because it was just changed. Reload and try again."); }
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> AddAddendumAsync(int appointmentId, string text, string doctorUserId, string doctorName)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0) return (false, "Write the addendum text.");
        if (text.Length > ConsultationRules.AddendumMax) return (false, $"An addendum may not exceed {ConsultationRules.AddendumMax} characters.");

        var a = await AppointmentsWithContext().FirstOrDefaultAsync(x => x.Id == appointmentId);
        if (a == null || a.Doctor.UserId != doctorUserId) return (false, "You are not the assigned doctor for this appointment.");
        var c = await _db.Consultations.FirstOrDefaultAsync(x => x.AppointmentId == appointmentId);
        if (c == null || !ConsultationRules.CanAddAddendum(c.IsFinalized)) return (false, "Addenda can only be added to a finalized consultation.");

        var now = DateTime.UtcNow;
        _db.ConsultationAddenda.Add(new ConsultationAddendum { ConsultationId = c.Id, Text = text, AuthorUserId = doctorUserId, AuthorName = doctorName, CreatedAt = now });
        _db.AuditLogs.Add(new AuditLog
        {
            Action = "Consultation.Addendum", Description = $"Added an addendum to the consultation of appointment {a.AppointmentNumber}.",
            EntityName = "Appointment", EntityId = a.Id.ToString(), UserId = doctorUserId, CreatedAt = now
        });
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<ConsultationViewModel?> GetFinalizedForPatientAsync(int appointmentId, string patientUserId)
    {
        var a = await AppointmentsWithContext().AsNoTracking().FirstOrDefaultAsync(x => x.Id == appointmentId);
        if (a == null || a.Patient.UserId != patientUserId) return null;
        var c = await _db.Consultations.AsNoTracking().Include(x => x.Addenda).FirstOrDefaultAsync(x => x.AppointmentId == appointmentId && x.IsFinalized);
        return c == null ? null : Map(a, c);
    }

    public async Task<IList<ConsultationHistoryItem>> GetHistoryForDoctorAsync(int doctorProfileId, string patientUserId)
        => await _db.Consultations.AsNoTracking()
            .Where(c => c.DoctorProfileId == doctorProfileId && c.Patient.UserId == patientUserId)
            .OrderByDescending(c => c.Appointment.DoctorSchedule.ScheduleDate).ThenByDescending(c => c.Appointment.StartTime)
            .Take(50)
            .Select(c => new ConsultationHistoryItem(c.AppointmentId, c.Appointment.AppointmentNumber,
                c.Appointment.DoctorSchedule.ScheduleDate, c.Diagnosis, c.IsFinalized))
            .ToListAsync();
}

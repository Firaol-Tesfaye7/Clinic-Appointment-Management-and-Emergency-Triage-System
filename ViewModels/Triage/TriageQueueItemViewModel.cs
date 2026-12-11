using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.ViewModels.Triage;

/// <summary>
/// One row in the triage queue. Ordered by priority then arrival time.
/// </summary>
public class TriageQueueItemViewModel
{
    public int Id { get; set; }
    public string CaseNumber { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public TriagePriority Priority { get; set; }
    public string ChiefComplaint { get; set; } = string.Empty;
    public TriageCaseStatus Status { get; set; }
    public string AssignedDoctorName { get; set; } = "";
    public DateTime ArrivedAt { get; set; }

    /// <summary>True when a doctor may take this case right now (see TriageEscalationRules).</summary>
    public bool CanTake { get; set; }

    /// <summary>True when the case is shown to doctors ahead of the normal nurse route (Critical or nobody picked it up).</summary>
    public bool IsEscalated { get; set; }

    // Computed display fields
    public int Rank { get; set; }
    public string PriorityBadgeClass => Priority switch
    {
        TriagePriority.Critical => "bg-danger",
        TriagePriority.Urgent   => "bg-warning text-dark",
        _                        => "bg-success"
    };
    public string StatusBadgeClass => Status switch
    {
        TriageCaseStatus.AwaitingNurse        => "bg-info text-dark",
        TriageCaseStatus.WithNurse            => "bg-primary",
        TriageCaseStatus.AwaitingDoctor       => "bg-warning text-dark",
        TriageCaseStatus.Waiting              => "bg-info text-dark",
        TriageCaseStatus.InTreatment          => "bg-primary",
        TriageCaseStatus.Completed            => "bg-secondary",
        TriageCaseStatus.LeftWithoutBeingSeen => "bg-dark",
        _                                      => "bg-light text-dark"
    };
    public string WaitingTime
    {
        get
        {
            var elapsed = DateTime.UtcNow - ArrivedAt;
            if (elapsed.TotalHours >= 1)
                return $"{(int)elapsed.TotalHours}h {elapsed.Minutes}m";
            if (elapsed.TotalMinutes >= 1)
                return $"{(int)elapsed.TotalMinutes}m";
            return "Just now";
        }
    }
}

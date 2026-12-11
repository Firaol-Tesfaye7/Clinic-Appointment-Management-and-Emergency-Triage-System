using ClinicAppointmentSystem.ViewModels.TriageNurse;

namespace ClinicAppointmentSystem.ViewModels.Receptionist;

/// <summary>
/// View model for the receptionist's nurse assignment dashboard.
/// Shows patients awaiting nurse assignment alongside all available nurses.
/// </summary>
public class ReceptionistNurseAssignmentViewModel
{
    /// <summary>Patients/cases awaiting nurse assignment.</summary>
    public IList<AwaitingNurseQueueItem> AwaitingPatients { get; set; } = new List<AwaitingNurseQueueItem>();

    /// <summary>All active Triage Nurses with availability and workload.</summary>
    public IList<NurseAssignmentPanelItem> AvailableNurses { get; set; } = new List<NurseAssignmentPanelItem>();
}

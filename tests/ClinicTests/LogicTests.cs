using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Account;
using System.Text.RegularExpressions;

namespace ClinicTests;

public static class LogicTests
{
    static AppointmentPayment P(AppointmentPaymentMethod m, AppointmentPaymentStatus s, decimal total, decimal paid) =>
        new() { PaymentMethod = m, Status = s, TotalFee = total, AmountPaid = paid, DepositAmount = PaymentRules.DepositFor(total, m) };

    public static void Run()
    {
        var Cash = AppointmentPaymentMethod.Cash; var Online = AppointmentPaymentMethod.Online;
        T.Section("PaymentRules: 20% advance / full online");
        T.Eq("cash deposit = 20% of 1000", 200.00m, PaymentRules.DepositFor(1000m, Cash));
        T.Eq("cash deposit rounds 333.33 -> 66.67", 66.67m, PaymentRules.DepositFor(333.33m, Cash));
        T.Eq("online deposit = full fee", 1000m, PaymentRules.DepositFor(1000m, Online));
        T.Check("online: exact full amount accepted", PaymentRules.ValidateReceivedAmount(1000m, 1000m, 1000m, Online) == null);
        T.Check("online: 20% only is rejected", PaymentRules.ValidateReceivedAmount(200m, 1000m, 1000m, Online) != null);
        T.Check("cash: 199.99 (< 20%) rejected", PaymentRules.ValidateReceivedAmount(199.99m, 200m, 1000m, Cash) != null);
        T.Check("cash: exactly 20% accepted", PaymentRules.ValidateReceivedAmount(200m, 200m, 1000m, Cash) == null);
        T.Check("cash: more than total rejected", PaymentRules.ValidateReceivedAmount(1000.01m, 200m, 1000m, Cash) != null);
        T.Check("zero / negative rejected", PaymentRules.ValidateReceivedAmount(0m, 200m, 1000m, Cash) != null && PaymentRules.ValidateReceivedAmount(-5m, 200m, 1000m, Cash) != null);
        T.Check("3 decimal places rejected", PaymentRules.ValidateReceivedAmount(200.001m, 200m, 1000m, Cash) != null);
        T.Eq("20% of 1000 -> DepositPaid", AppointmentPaymentStatus.DepositPaid, PaymentRules.StatusAfterAdvance(200m, 1000m));
        T.Eq("100% -> Paid", AppointmentPaymentStatus.Paid, PaymentRules.StatusAfterAdvance(1000m, 1000m));

        T.Section("PaymentRules: remaining 80% at the clinic");
        T.Check("remaining before advance rejected", PaymentRules.ValidateRemaining(P(Cash, AppointmentPaymentStatus.Unpaid, 1000, 0), 800m) != null);
        T.Check("remaining 800 after advance accepted", PaymentRules.ValidateRemaining(P(Cash, AppointmentPaymentStatus.DepositPaid, 1000, 200), 800m) == null);
        T.Check("remaining 801 (overpay) rejected", PaymentRules.ValidateRemaining(P(Cash, AppointmentPaymentStatus.DepositPaid, 1000, 200), 801m) != null);
        T.Check("partial 300 accepted", PaymentRules.ValidateRemaining(P(Cash, AppointmentPaymentStatus.DepositPaid, 1000, 200), 300m) == null);
        T.Check("DUPLICATE: remaining on already-Paid rejected", PaymentRules.ValidateRemaining(P(Cash, AppointmentPaymentStatus.Paid, 1000, 1000), 100m) != null);
        T.Check("remaining on online payment rejected", PaymentRules.ValidateRemaining(P(Online, AppointmentPaymentStatus.Paid, 1000, 1000), 1m) != null);

        T.Section("PaymentRules: when an appointment may be approved");
        T.Check("online Paid -> approvable", PaymentRules.IsApprovable(P(Online, AppointmentPaymentStatus.Paid, 1000, 1000)));
        T.Check("online PendingVerification -> NOT approvable", !PaymentRules.IsApprovable(P(Online, AppointmentPaymentStatus.PendingVerification, 1000, 0)));
        T.Check("online Rejected -> NOT approvable", !PaymentRules.IsApprovable(P(Online, AppointmentPaymentStatus.Rejected, 1000, 0)));
        T.Check("cash Unpaid -> NOT approvable", !PaymentRules.IsApprovable(P(Cash, AppointmentPaymentStatus.Unpaid, 1000, 0)));
        T.Check("cash PendingVerification -> NOT approvable", !PaymentRules.IsApprovable(P(Cash, AppointmentPaymentStatus.PendingVerification, 1000, 0)));
        T.Check("cash DepositPaid (20%) -> approvable (80% due at clinic)", PaymentRules.IsApprovable(P(Cash, AppointmentPaymentStatus.DepositPaid, 1000, 200)));
        T.Check("cash DepositPaid but amount below deposit -> NOT approvable", !PaymentRules.IsApprovable(P(Cash, AppointmentPaymentStatus.DepositPaid, 1000, 100)));
        T.Check("zero-fee payment never approvable", !PaymentRules.IsApprovable(P(Cash, AppointmentPaymentStatus.DepositPaid, 0, 0)));
        T.Check("no payment record -> NOT approvable", !PaymentRules.IsApprovable(null));
        T.Check("evidence allowed only for Unpaid/Rejected", PaymentRules.CanSubmitEvidence(AppointmentPaymentStatus.Unpaid) && PaymentRules.CanSubmitEvidence(AppointmentPaymentStatus.Rejected)
            && !PaymentRules.CanSubmitEvidence(AppointmentPaymentStatus.PendingVerification) && !PaymentRules.CanSubmitEvidence(AppointmentPaymentStatus.Paid) && !PaymentRules.CanSubmitEvidence(AppointmentPaymentStatus.DepositPaid));
        T.Eq("reference normalised", "FT123ABC", PaymentRules.NormalizeReference("  ft123abc "));

        T.Section("NurseAssignmentRules: availability");
        var now = DateTime.UtcNow; var shiftOk = now.AddHours(3);
        string? Can(NurseAvailabilityStatus a, DateTime? shift, int active, int max = 1, bool userActive = true, bool profileActive = true) =>
            NurseAssignmentRules.CanReceiveAssignment("Nurse A", profileActive, userActive, a, shift, now, active, max);
        T.Check("Available + current shift + no cases -> assignable", Can(NurseAvailabilityStatus.Available, shiftOk, 0) == null);
        T.Check("Busy -> NOT assignable", Can(NurseAvailabilityStatus.Busy, shiftOk, 1) != null);
        T.Check("Assigned (pending accept) -> NOT assignable", Can(NurseAvailabilityStatus.Assigned, shiftOk, 1) != null);
        T.Check("Unavailable -> NOT assignable", Can(NurseAvailabilityStatus.Unavailable, shiftOk, 0) != null);
        T.Check("no active shift -> NOT assignable", Can(NurseAvailabilityStatus.Available, null, 0) != null);
        T.Check("EXPIRED shift -> NOT assignable", Can(NurseAvailabilityStatus.Available, now.AddMinutes(-1), 0) != null);
        T.Check("deactivated user -> NOT assignable", Can(NurseAvailabilityStatus.Available, shiftOk, 0, userActive: false) != null);
        T.Check("inactive nurse profile -> NOT assignable", Can(NurseAvailabilityStatus.Available, shiftOk, 0, profileActive: false) != null);
        // MaxConcurrentCases is now respected instead of a fixed one-case limit
        T.Check("max=1: 1 active case -> NOT assignable", Can(NurseAvailabilityStatus.Available, shiftOk, 1, max: 1) != null);
        T.Check("max=2: 1 active case -> assignable (capacity remains)", Can(NurseAvailabilityStatus.Available, shiftOk, 1, max: 2) == null);
        T.Check("max=2: 2 active cases -> NOT assignable", Can(NurseAvailabilityStatus.Available, shiftOk, 2, max: 2) != null);
        T.Check("max=3: 0 active cases -> assignable", Can(NurseAvailabilityStatus.Available, shiftOk, 0, max: 3) == null);
        T.Eq("after last case on shift -> Available", NurseAvailabilityStatus.Available, NurseAssignmentRules.AfterLastAssignmentEnds(NurseAvailabilityStatus.Busy, true));
        T.Eq("after last case, shift over -> Unavailable", NurseAvailabilityStatus.Unavailable, NurseAssignmentRules.AfterLastAssignmentEnds(NurseAvailabilityStatus.Busy, false));
        T.Eq("nurse who chose Unavailable stays Unavailable", NurseAvailabilityStatus.Unavailable, NurseAssignmentRules.AfterLastAssignmentEnds(NurseAvailabilityStatus.Unavailable, true));
        T.Check("self-set 'Assigned' rejected", NurseAssignmentRules.ValidateSelfChange(NurseAvailabilityStatus.Assigned, 0, true) != null);
        T.Check("self-set Available below max while holding a case allowed", NurseAssignmentRules.ValidateSelfChange(NurseAvailabilityStatus.Available, 1, true, 2) == null);
        T.Check("self-set Available at max capacity rejected", NurseAssignmentRules.ValidateSelfChange(NurseAvailabilityStatus.Available, 2, true, 2) != null);
        T.Check("self-set Unavailable while holding a case rejected", NurseAssignmentRules.ValidateSelfChange(NurseAvailabilityStatus.Unavailable, 1, true) != null);
        T.Check("self-set Available off-shift rejected", NurseAssignmentRules.ValidateSelfChange(NurseAvailabilityStatus.Available, 0, false) != null);
        T.Check("self-set Busy (break) allowed", NurseAssignmentRules.ValidateSelfChange(NurseAvailabilityStatus.Busy, 0, true) == null);

        T.Section("Triage priority + vital-sign validation");
        T.Eq("SpO2 85 -> Critical", TriagePriority.Critical, TriagePriorityRules.Suggest(null, null, null, null, null, 85));
        T.Eq("pulse 140 -> Critical", TriagePriority.Critical, TriagePriorityRules.Suggest(null, 140, null, null, null, null));
        T.Eq("SpO2 92 -> Urgent", TriagePriority.Urgent, TriagePriorityRules.Suggest(null, null, null, null, null, 92));
        T.Eq("all normal -> Normal", TriagePriority.Normal, TriagePriorityRules.Suggest(36.8m, 80, 120, 80, 16, 98));
        T.Eq("BP 250 systolic -> Critical (was Normal: gap fixed)", TriagePriority.Critical, TriagePriorityRules.Suggest(null, null, 250, 130, null, null));
        T.Eq("BP 190 systolic -> Urgent", TriagePriority.Urgent, TriagePriorityRules.Suggest(null, null, 190, 100, null, null));
        T.Check("valid vitals accepted", VitalSignValidator.Validate(36.8m, 80, 120, 80, 16, 98) == null);
        T.Check("temp 99 rejected", VitalSignValidator.Validate(99m, null, null, null, null, null) != null);
        T.Check("SpO2 101 rejected", VitalSignValidator.Validate(null, null, null, null, null, 101) != null);
        T.Check("pulse 0 rejected", VitalSignValidator.Validate(null, 0, null, null, null, null) != null);
        T.Check("diastolic >= systolic rejected", VitalSignValidator.Validate(null, null, 100, 100, null, null) != null);
        T.Check("all-null vitals pass range check", VitalSignValidator.Validate(null, null, null, null, null, null) == null);
        T.Check("priority enum: 99 not defined, 1..3 defined",
            !Enum.IsDefined(typeof(TriagePriority), 99) && Enum.IsDefined(typeof(TriagePriority), 1) && Enum.IsDefined(typeof(TriagePriority), 2) && Enum.IsDefined(typeof(TriagePriority), 3));

        T.Section("Emergency safety: nurse step can never hide a patient from doctors");
        var t0 = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        bool May(TriageCaseStatus s, TriagePriority p, int waitedMin) => TriageEscalationRules.DoctorMayTake(s, p, t0, t0.AddMinutes(waitedMin));
        T.Check("AwaitingDoctor is takeable", May(TriageCaseStatus.AwaitingDoctor, TriagePriority.Normal, 0));
        T.Check("Critical AwaitingNurse is takeable immediately (no nurse needed)", May(TriageCaseStatus.AwaitingNurse, TriagePriority.Critical, 0));
        T.Check("Critical WithNurse is takeable (doctor may take over)", May(TriageCaseStatus.WithNurse, TriagePriority.Critical, 1));
        T.Check("Urgent WithNurse is NOT takeable (nurse is assessing)", !May(TriageCaseStatus.WithNurse, TriagePriority.Urgent, 60));
        T.Check("Normal AwaitingNurse NOT takeable at 9 min", !May(TriageCaseStatus.AwaitingNurse, TriagePriority.Normal, 9));
        T.Check("Normal AwaitingNurse takeable at 10 min (nobody picked it up)", May(TriageCaseStatus.AwaitingNurse, TriagePriority.Normal, 10));
        T.Check("Urgent AwaitingNurse takeable after escalation window", May(TriageCaseStatus.AwaitingNurse, TriagePriority.Urgent, 15));
        T.Check("InTreatment / Completed / LeftWithoutBeingSeen never takeable",
            !May(TriageCaseStatus.InTreatment, TriagePriority.Critical, 99) && !May(TriageCaseStatus.Completed, TriagePriority.Critical, 99) && !May(TriageCaseStatus.LeftWithoutBeingSeen, TriagePriority.Critical, 99));
        T.Check("taking from nurse stage needs hand-over bookkeeping", TriageEscalationRules.BypassesNurseStage(TriageCaseStatus.AwaitingNurse) && TriageEscalationRules.BypassesNurseStage(TriageCaseStatus.WithNurse) && !TriageEscalationRules.BypassesNurseStage(TriageCaseStatus.AwaitingDoctor));
        T.Eq("front desk red flag -> provisional Critical", TriagePriority.Critical, TriageEscalationRules.ProvisionalPriorityForFrontDesk(true));
        T.Eq("front desk without flag -> provisional Normal (never Urgent: clinical call)", TriagePriority.Normal, TriageEscalationRules.ProvisionalPriorityForFrontDesk(false));

        T.Section("Consultation record rules");
        T.Check("can write only while checked in", ConsultationRules.CanWrite(AppointmentStatus.CheckedIn) && !ConsultationRules.CanWrite(AppointmentStatus.Confirmed) && !ConsultationRules.CanWrite(AppointmentStatus.Completed) && !ConsultationRules.CanWrite(AppointmentStatus.Cancelled) && !ConsultationRules.CanWrite(AppointmentStatus.Pending));
        T.Check("finalized record: content locked, addendum allowed", !ConsultationRules.CanEditContent(true) && ConsultationRules.CanAddAddendum(true));
        T.Check("draft: content editable, addendum not allowed", ConsultationRules.CanEditContent(false) && !ConsultationRules.CanAddAddendum(false));
        T.Check("finalize needs notes", ConsultationRules.ValidateForFinalize("  ", "Flu") != null);
        T.Check("finalize needs diagnosis", ConsultationRules.ValidateForFinalize("Seen", null) != null);
        T.Check("finalize ok with notes + diagnosis", ConsultationRules.ValidateForFinalize("Seen", "Flu") == null);
        T.Check("over-long notes rejected", ConsultationRules.ValidateLengths(new string('x', ConsultationRules.NotesMax + 1), null, null, null, null) != null);
        T.Check("max-length notes accepted", ConsultationRules.ValidateLengths(new string('x', ConsultationRules.NotesMax), null, null, null, null) == null);
        var today = new DateOnly(2026, 12, 8);
        T.Check("follow-up yesterday rejected", ConsultationRules.ValidateFollowUpDate(today.AddDays(-1), today) != null);
        T.Check("follow-up today / future / none accepted", ConsultationRules.ValidateFollowUpDate(today, today) == null && ConsultationRules.ValidateFollowUpDate(today.AddDays(30), today) == null && ConsultationRules.ValidateFollowUpDate(null, today) == null);
        T.Check("appointment cannot complete without finalized record", !ConsultationRules.MayCompleteAppointment(false) && ConsultationRules.MayCompleteAppointment(true));
        T.Check("blank input normalised to null, text trimmed", ConsultationRules.Norm("   ") == null && ConsultationRules.Norm(" a ") == "a");

        T.Section("Upload validation by real file signature");
        T.Eq("PNG detected", EvidenceKind.Png, FileSignature.Detect(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }));
        T.Eq("JPEG detected", EvidenceKind.Jpeg, FileSignature.Detect(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }));
        T.Eq("PDF detected", EvidenceKind.Pdf, FileSignature.Detect("%PDF-1.7"u8.ToArray()));
        T.Eq("HTML disguised as image rejected", EvidenceKind.Unknown, FileSignature.Detect("<html><script>alert(1)</script>"u8.ToArray()));
        T.Eq("SVG rejected", EvidenceKind.Unknown, FileSignature.Detect("<svg onload=alert(1)>"u8.ToArray()));
        T.Eq("EXE ('MZ') rejected", EvidenceKind.Unknown, FileSignature.Detect(new byte[] { 0x4D, 0x5A, 0x90, 0 }));
        T.Eq("empty rejected", EvidenceKind.Unknown, FileSignature.Detect(ReadOnlySpan<byte>.Empty));
        T.Eq("extension comes from content (.png)", ".png", FileSignature.Extension(EvidenceKind.Png));

        T.Section("Input validation (names, phones, dates) incl. XSS/SQL payloads");
        var name = new Regex(InputPatterns.Name); var phone = new Regex(InputPatterns.Phone);
        foreach (var ok in new[] { "Abebe", "O'Brien", "Anne-Marie", "አበበ", "Mary Jane", "J. R." })
            T.Check($"name accepted: {ok}", name.IsMatch(ok));
        foreach (var bad in new[] { "<img src=x onerror=alert(1)>", "<script>alert(1)</script>", "Robert'); DROP TABLE Users;--", "123", "a\"b", "" })
            T.Check($"name rejected: {bad}", !name.IsMatch(bad));
        foreach (var ok in new[] { "+251911234567", "0911 234 567", "011 123 4567" })
            T.Check($"phone accepted: {ok}", phone.IsMatch(ok));
        foreach (var bad in new[] { "abc", "12", "+251<script>", "0911;DROP", "" })
            T.Check($"phone rejected: {bad}", !phone.IsMatch(bad));
        T.Eq("phone normalised for uniqueness", "+251911234567", InputPatterns.NormalizePhone(" +251 911-234-567 "));
        var pd = new PastDateAttribute();
        T.Check("DOB 1990 valid", pd.IsValid(new DateTime(1990, 5, 1)));
        T.Check("DOB in the future invalid", !pd.IsValid(DateTime.UtcNow.AddYears(1)));
        T.Check("DOB 1850 invalid", !pd.IsValid(new DateTime(1850, 1, 1)));
    }
}

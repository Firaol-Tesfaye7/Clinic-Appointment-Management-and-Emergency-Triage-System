# FLIY Clinic — Audit, Redesign and Implementation Report
*Clinic Appointment Management and Emergency Triage System* · report date 8 Dec 2026

> **How to read this report.** Everything below marked ✅ was verified by a command run during this engagement and the
> output is kept in `Docs/test-results/`. Anything marked ⚠️ or listed under **F. Remaining limitations** was *not* verified.
> The build environment had **no SQL Server and no NuGet access**, which limits what can be proven (details in section E).

---
## A. Original project analysis

**What it was.** ~18,900 lines of C# (excluding migrations and tests) in a conventional layered ASP.NET Core MVC app: controllers → services → EF Core (SQL Server),
a domain-event dispatcher with handlers (audit, notification, SignalR, email), background services (reminders, no-show),
5 roles (Admin, Doctor, Receptionist, TriageNurse, Patient), 9 migrations (10 after this work), a self-contained test runner.

**Strengths worth keeping (deliberately not rewritten).** Server-side `[Authorize(Roles)]` on every controller with anti-forgery
tokens on POSTs; interval-based booking with optimistic concurrency (`RowVersion`); payment state machine with 20 % advance;
file-signature validation of payment evidence; hardened cookies, security headers, rate limiting; secrets not in the repo;
fail-closed `AllowedHosts`; an event-sourced audit trail; a nurse-shift/assignment workflow for triage.
The original baseline built with 0 errors and the original tests gave 240 pass / 1 environmental failure.

**Critical weaknesses found by reading the code paths (not by looking at screens):**

| # | Finding | Severity |
|---|---|---|
| 1 | **Emergency patient could be hidden from every doctor.** All emergencies entered `AwaitingNurse`; the doctor queue and `TakeCase` only handled `AwaitingDoctor`. If no nurse was on shift or nobody assigned one, even a *Critical* patient was invisible to doctors and could not be taken. | **Critical (patient safety)** |
| 2 | **Non-clinical staff made clinical decisions.** Receptionists could enter vital signs, get a priority suggestion, and set the triage priority; Admin could read the clinical triage queue/details and reassign clinical cases. | High |
| 3 | **No clinical record.** No diagnosis, treatment, prescription or follow-up existed — only a free-text `DoctorNotes` field. Appointments could be "Completed" with nothing documented. | High (functional) |
| 4 | **Over-exposure of health data.** Front-desk patient search returned allergies, chronic conditions and blood type. | Medium |
| 5 | **PHI reads were not audited** (patient summary, triage case, consultation). Doctor `PatientSummary` also loaded *all* of the doctor's appointments into memory and discarded the result, and refused doctors who were treating a patient only through a triage case. | Medium |
| 6 | **Inconsistent branding** ("MediClinic", "Educational Demonstration" footer/disclaimers) on a system meant for FLIY Clinic. | Low |

---
## B. Final architecture

Technology stack unchanged (no replacement of a working architecture). Additions: `Consultation` / `ConsultationAddendum` entities
and service, `TriageEscalationRules`, `ConsultationRules` (pure, unit-tested rules), `PhiAccessAudit`.

### Role structure (independent decision: keep five roles)
| Role | Purpose / boundary |
|---|---|
| **Patient** | Books and manages own appointments, pays/submits evidence, reads own finalized consultation summaries. Own data only. |
| **Receptionist** | Front desk + cashier: registers patients, approves/checks-in appointments, records payments, registers emergency arrivals and assigns nurses. **Non-clinical**: may raise an *emergency red flag*, may not enter vitals or classify priority, and cannot open clinical case details (symptoms, vitals, notes); sees only the queue (name, priority, complaint, status). |
| **Triage Nurse** | Clinical assessment of emergencies: accepts assignment, records vitals, sets priority, manages own shift/availability. |
| **Doctor** | All clinical decisions: takes/treats emergency cases, writes and finalizes consultations, reassigns own cases, sets own schedule requests. |
| **Admin** | System administration only: users/roles, departments, services, fees, bank accounts, schedule approval, reports, audit log. **No clinical access.** |

*Why no extra roles:* a separate Cashier / Nurse-Manager / Medical-Director would add accounts and screens without a duty that
cannot be covered by these five in a clinic of this size. *Why Admin lost clinical access:* least privilege — an IT/finance administrator
has no clinical responsibility, so viewing or reassigning cases is both unnecessary and a confidentiality risk.

### Role-permission matrix (generated from real requests — `Docs/test-results/authorization_matrix.txt`)
P=Patient R=Receptionist N=Triage Nurse D=Doctor A=Admin

| Area | View | Create / register | Update / transition | Approve / reject | Cancel | Configure |
|---|---|---|---|---|---|---|
| Own appointments | P | P (book) | P (reschedule) | – | P | – |
| All appointments / check-in | R, D (own patients) | R (book for patient) | R (check-in), D (status) | R (approve/reject requests) | R, D | – |
| Payments | P (own), R, A (evidence) | P (evidence), R (record) | R (verify) | R | – | A (fees, bank accounts) |
| Doctor schedules | D, A | A (create), D (request) | A (mark unavailable) | **A** (approve/decline) | D (own request), A | A |
| Emergency queue | R, D | R, D (register) | D (take, status, priority, notes, vitals) | – | – | – |
| Emergency assessment | N (own cases) | – | N (accept, vitals, priority) | – | – | N (own availability) |
| Nurse assignment | R | R (assign) | R (reassign/release) | – | – | – |
| Emergency case reassignment | – | – | **D (assigned doctor only)** | – | – | – |
| Consultation record | D (own), P (own, finalized) | D | D (draft only) → finalize → addenda only | – | – | – |
| Users, roles, departments, services | A | A | A | – | – | A |
| Audit log | A | – | – | – | – | – |

**Separation-of-duties notes.** Schedules: doctor *requests*, admin *approves*. Triage: receptionist *registers*, nurse *classifies*, doctor *treats*.
⚠️ One known gap: the receptionist both records and verifies a payment (see F).

### Database (changes)
Migration `20261207223554_ConsultationRecords` — **additive only**, generated with EF Core's own design-time scaffolder from the existing snapshot:
`Consultations` (unique `AppointmentId`, `RowVersion`, indexes on patient/doctor) and `ConsultationAddenda`; **all foreign keys `Restrict`** so medical
history can never disappear through a cascade. ✅ `HasPendingModelChanges = False` afterwards (so the old snapshot had no hidden drift).
Idempotent SQL: `Docs/sql/`.

---
## C. Changes made and why

**Emergency triage (finding 1).** `TriageEscalationRules`: a *Critical* case at any pre-treatment stage, and any case no nurse picked up within **10 minutes**,
is shown in the doctor queue (flagged "Not yet assessed") and can be taken directly. Taking such a case closes the open nurse assignment and restores the
nurse's availability in the **same save** as the status change; the nurse's later submit is refused (status is no longer `WithNurse`).
The 10-minute value is a configurable constant, **not a clinical standard — the clinic's medical lead must set it.**

**Professional boundaries (findings 2, 4).** Receptionist: vitals/priority fields removed from the form *and discarded server-side*; instead an escalate-only
"possible emergency" red flag (reason required) creates a provisional *Critical*; otherwise provisional *Normal* pending nurse/doctor classification.
Triage details, priority suggestion, vitals, notes, status, take and reassign are Doctor-only. Admin removed from Triage entirely; reassignment is the assigned doctor only.
Front-desk search no longer returns allergies/chronic conditions/blood type (minimum necessary). "Educational demonstration" wording replaced by decision-support wording.

**Clinical record (finding 3).** Doctor writes a draft while the patient is *checked in*; **Finalize** locks it; afterwards only dated, append-only **addenda**
(no edit/delete). An appointment can only be *Completed* once its consultation is finalized. Patients see only the finalized summary of their own visits.
Prescriptions are recorded as text (no pharmacy integration). Every create/finalize/addendum writes an audit row **in the same transaction**, with identifiers only.

**Privacy & audit (finding 5).** `PhiAccessAudit` logs views of patient summary, triage case and consultation (who, role, when, IP; never clinical content).
It deliberately fails *open* (logs an error) so an audit-store outage cannot block emergency care. Doctor access to a patient now also covers patients treated via a triage case.
Removed the load-everything query in `PatientSummary` and matched patients by id, not by name.

**Branding (finding 6).** FLIY Clinic everywhere (navbar, titles, receipts, emails, notifications); footer shows the official project name.

---
## D. Workflows (final)

**Scheduled patient:** Book (Patient or Receptionist) → Pending → Receptionist approves (Confirmed) → deposit/payment recorded → arrival: **CheckedIn** →
Doctor documents **Consultation** → Finalize → **Completed** (blocked without a finalized record) → follow-up date/instructions stored in the record.
Branches: Cancelled / Rejected / NoShow (background service) / schedule change flags the appointment for attention.

**Emergency / walk-in:** Receptionist registers (registered patient *or* walk-in with name/age; no appointment needed) → optional red flag →
`AwaitingNurse` → receptionist assigns nurse → nurse assesses (vitals, priority) → `AwaitingDoctor` → doctor **takes** → `InTreatment` → Completed / LeftWithoutBeingSeen.
**Safety branch:** Critical (or >10 min unassigned) → visible to and takeable by any doctor at once; nurse stage is bypassed with consistent bookkeeping.
Queue order is always priority then arrival time. Reassignment is a documented doctor-to-doctor hand-over with a mandatory reason.

---
## E. Testing report (actual results)

Environment: .NET 10.0.115 SDK from the Ubuntu archive; **NuGet unreachable** → project built offline against the package DLLs shipped in your ZIP's `bin/`.
| Check | Result |
|---|---|
| Original source builds | ✅ 0 errors (39 pre-existing warnings) |
| Final source builds, incl. Razor views | ✅ 0 errors (a deliberate Razor error was injected to prove views are compiled — it was caught; reverted) |
| Test suite, original | 240 passed, 1 failed (environmental: test looked for `appsettings.json` in my runner's folder) |
| **Test suite, final** | ✅ **360 passed, 0 failed** (`Docs/test-results/test_run_output.txt`) |
| Authorization: every action × every role + anonymous through the real MVC pipeline | ✅ no unauthorised access; Admin/Receptionist/Nurse/Patient boundaries on Triage and Consultation asserted per action |
| Escalation & consultation business rules | ✅ 23 rule tests |
| New LINQ queries translate and execute through EF Core (stub DB, empty results) | ✅ generated SQL inspected: `WHERE Status IN (12,1,0) OR (Status IN (10,11) AND AssignedPriority = 1) OR (Status = 10 AND ArrivedAt <= @cutoff) ORDER BY AssignedPriority, ArrivedAt` |
| Migration | ✅ scaffolded, reviewed (2 tables, 4 indexes, all `Restrict`, `Down()` drops only those), no pending model changes, SQL script generated |
| Final ZIP re-extracted into a clean folder, rebuilt, full suite rerun | ✅ 0 build errors, 360 passed, 0 failed (355 files; no `bin/obj`) |

**Not tested — blocked by environment (no SQL Server):** executing any migration/SQL; real-data behaviour of the doctor take-over transaction, consultation save/finalize/addendum,
the completion gate, concurrency conflicts, double-booking races, payment flows; SignalR delivery; email sending; browser/UI interaction (forms, JS); load/performance.
Those paths compile and their *refusal* paths and query translation ran, but their success paths have **never been executed**. Please run the checklist in section F on a staging database before go-live.

---
## F. Remaining limitations and recommended next steps

1. **Run on SQL Server first.** Apply the migration to a copy of production, then exercise: emergency take-over from `AwaitingNurse`/`WithNurse`, consultation draft → finalize → Completed, addendum, and the patient summary view.
2. **Medical sign-off.** The priority thresholds (`TriagePriorityRules`) and the 10-minute escalation window are placeholders to be approved by the clinic's medical lead. Suggestions are decision support only.
3. **Payments:** the receptionist both records and verifies payments; consider a second approver for verification and a refund/correction workflow (none exists). No online payment gateway — evidence is uploaded and verified manually.
4. **Triage consultation:** emergency cases keep their own `TreatmentNotes`; they do not yet produce a `Consultation` record or follow-up.
5. **Doctor access scope:** a doctor sees patients they have an appointment/triage relationship with, and only *their own* consultation records. Any doctor may open any emergency case (audited, by design). A "view other doctors' records" rule was not invented.
6. **Not re-audited in this pass:** Admin role-change/self-demotion safeguards, password-reset and email-verification flows, account lockout, SMTP, the Admin reports. They passed the existing authorization tests and were hardened in the previous release but were not functionally re-tested.
7. **Dependencies:** NuGet advisories could not be checked (no NuGet access). Run `dotnet list package --vulnerable --include-transitive`.
8. Triage registration screen still loads the full registered-patient list for its dropdown (alongside the AJAX search); it should be removed for large patient volumes.
9. No UI/browser automation exists; screens were verified only by successful Razor compilation and the authorization tests.

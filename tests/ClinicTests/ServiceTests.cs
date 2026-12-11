using System.Data;
using System.Data.Common;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClinicTests;

/// <summary>
/// Query-translation smoke tests. There is no SQL Server in the build environment, so a stub interceptor swallows the
/// connection and returns an empty result set. What this proves: the new/changed LINQ queries inside the REAL services
/// translate to SQL and execute through EF Core without throwing. What it does NOT prove: correctness against real data.
/// </summary>
public static class ServiceTests
{
    sealed class NoConn : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection c, ConnectionEventData e, InterceptionResult r) => InterceptionResult.Suppress();
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection c, ConnectionEventData e, InterceptionResult r, CancellationToken ct = default) => ValueTask.FromResult(InterceptionResult.Suppress());
    }
    sealed class EmptyRows : DbCommandInterceptor
    {
        public List<string> Sql { get; } = new();
        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand cmd, CommandEventData e, InterceptionResult<DbDataReader> r) { Sql.Add(cmd.CommandText); return InterceptionResult<DbDataReader>.SuppressWithResult(new DataTableReader(new DataTable())); }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand cmd, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default) { Sql.Add(cmd.CommandText); return ValueTask.FromResult(InterceptionResult<DbDataReader>.SuppressWithResult(new DataTableReader(new DataTable()))); }
    }
    sealed class NullDispatcher : IEventDispatcher { public Task DispatchAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default) where TEvent : IDomainEvent => Task.CompletedTask; }

    public static async Task RunAsync()
    {
        T.Section("Service query translation (stub database, empty results)");
        var spy = new EmptyRows();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=none;Database=none;Trusted_Connection=True;TrustServerCertificate=True")
            .AddInterceptors(new NoConn(), spy).Options;
        using var db = new ApplicationDbContext(opts);

        var triage = new TriageService(db, new NullDispatcher(), NullLogger<TriageService>.Instance);
        try
        {
            var q = await triage.GetQueueAsync();
            var sql = spy.Sql.LastOrDefault() ?? "";
            T.Check("GetQueueAsync translates and runs", q.Count == 0);
            // Status 10 = AwaitingNurse, 11 = WithNurse; priority 1 = Critical. EF may render OR-ed equalities as IN (...).
            T.Check("queue SQL: Critical cases at the nurse stage (AwaitingNurse/WithNurse) are included",
                sql.Contains("[t].[Status] IN (10, 11) AND [t].[AssignedPriority] = 1"));
            T.Check("queue SQL: un-picked-up AwaitingNurse cases are included after the escalation cutoff",
                sql.Contains("[t].[Status] = 10 AND [t].[ArrivedAt] <= @escalationCutoff"));
            T.Check("queue SQL: normal doctor-queue statuses still included (AwaitingDoctor 12, InTreatment 1, Waiting 0)",
                sql.Contains("[t].[Status] IN (12, 1, 0)"));
            T.Check("queue SQL orders by priority then arrival", sql.Contains("ORDER BY") && sql.IndexOf("[AssignedPriority]", sql.IndexOf("ORDER BY")) > 0 && sql.Contains("[ArrivedAt]"), sql);
        }
        catch (Exception ex) { T.Check("GetQueueAsync translates and runs", false, ex.GetType().Name + ": " + ex.Message); }

        var consult = new ConsultationService(db, NullLogger<ConsultationService>.Instance);
        try { var h = await consult.GetHistoryForDoctorAsync(1, "u1"); T.Check("Consultation history query translates and runs", h.Count == 0); }
        catch (Exception ex) { T.Check("Consultation history query translates and runs", false, ex.GetType().Name + ": " + ex.Message); }
        try { var v = await consult.GetForDoctorAsync(1, "u1"); T.Check("GetForDoctorAsync: unknown appointment -> null (no access)", v == null); }
        catch (Exception ex) { T.Check("GetForDoctorAsync: unknown appointment -> null (no access)", false, ex.GetType().Name + ": " + ex.Message); }
        try { var v = await consult.GetFinalizedForPatientAsync(1, "u1"); T.Check("GetFinalizedForPatientAsync: unknown appointment -> null", v == null); }
        catch (Exception ex) { T.Check("GetFinalizedForPatientAsync: unknown appointment -> null", false, ex.GetType().Name + ": " + ex.Message); }
        try { var r = await consult.SaveAsync(new ClinicAppointmentSystem.ViewModels.Doctor.ConsultationInput { AppointmentId = 1 }, false, "u1");
              T.Check("SaveAsync: not the assigned doctor / unknown appointment -> refused", !r.Success); }
        catch (Exception ex) { T.Check("SaveAsync refuses unknown appointment", false, ex.GetType().Name + ": " + ex.Message); }

        try { var r = await triage.TakeCaseAsync(1, "u1", "Dr X"); T.Check("TakeCaseAsync: no doctor profile -> refused", !r.Success); }
        catch (Exception ex) { T.Check("TakeCaseAsync refuses without a doctor profile", false, ex.GetType().Name + ": " + ex.Message); }
        try { var r = await triage.ReassignCaseAsync(1, 2, "reason", "u1", "Admin Person"); T.Check("ReassignCaseAsync: unknown case -> refused", !r.Success); }
        catch (Exception ex) { T.Check("ReassignCaseAsync refuses unknown case", false, ex.GetType().Name + ": " + ex.Message); }
    }
}

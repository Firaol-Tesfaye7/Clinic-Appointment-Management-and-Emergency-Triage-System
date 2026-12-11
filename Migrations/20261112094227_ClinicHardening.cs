using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicAppointmentSystem.Migrations
{
    /// <inheritdoc />
    public partial class ClinicHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "PatientNumberSeq");

            migrationBuilder.AddColumn<string>(
                name: "PatientNumber",
                table: "PatientProfiles",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "NurseProfiles",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "PhoneNumber",
                table: "AspNetUsers",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MustChangePassword",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "AppointmentPayments",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PendingRegistrations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    FirstName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MiddleName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DateOfBirth = table.Column<DateTime>(type: "date", nullable: false),
                    Gender = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    EmergencyContactName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    EmergencyContactRelationship = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    EmergencyContactPhone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    BloodType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Allergies = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ChronicConditions = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CurrentMedications = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CodeHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CodeExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FailedAttempts = table.Column<int>(type: "int", nullable: false),
                    SendCount = table.Column<int>(type: "int", nullable: false),
                    LastSentAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingRegistrations", x => x.Id);
                });

            // ── Data safety guards + backfills (hand-written; see Docs/DEPLOYMENT_GUIDE.md) ──
            // 1. Refuse to create unique indexes over duplicate legacy data (explicit error, nothing is deleted).
            migrationBuilder.Sql(@"EXEC(N'IF EXISTS (SELECT 1 FROM AspNetUsers WHERE PhoneNumber IS NOT NULL GROUP BY PhoneNumber HAVING COUNT(*) > 1)
    THROW 50001, ''Migration blocked: duplicate phone numbers exist in AspNetUsers. Resolve them (see Docs/DEPLOYMENT_GUIDE.md section 6) and re-run.'', 1;');");
            // 2. Normalise stored transaction references the way the application now does, then guard.
            migrationBuilder.Sql(@"EXEC(N'UPDATE AppointmentPayments SET TransactionReference = UPPER(LTRIM(RTRIM(TransactionReference))) WHERE TransactionReference IS NOT NULL;');");
            migrationBuilder.Sql(@"EXEC(N'IF EXISTS (SELECT 1 FROM AppointmentPayments WHERE TransactionReference IS NOT NULL GROUP BY TransactionReference HAVING COUNT(*) > 1)
    THROW 50002, ''Migration blocked: the same TransactionReference is used by more than one payment. Review these payments (see Docs/DEPLOYMENT_GUIDE.md section 6) and re-run.'', 1;');");
            // 3. Give every existing patient a unique Patient ID (PT-<year>-<6 digits>).
            migrationBuilder.Sql(@"EXEC(N'DECLARE @id int, @n bigint;
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT Id FROM PatientProfiles WHERE PatientNumber IS NULL ORDER BY Id;
OPEN c; FETCH NEXT FROM c INTO @id;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @n = NEXT VALUE FOR PatientNumberSeq;
    UPDATE PatientProfiles SET PatientNumber = CONCAT(''PT-'', YEAR(CreatedAt), ''-'', RIGHT(CONCAT(''000000'', CAST(@n AS varchar(20))), 6)) WHERE Id = @id;
    FETCH NEXT FROM c INTO @id;
END
CLOSE c; DEALLOCATE c;');");
            // 4. Legacy direct-submission triage cases (Waiting, no nurse, no doctor) enter the nurse stage.
            migrationBuilder.Sql(@"EXEC(N'UPDATE TriageCases SET Status = 10 WHERE Status = 0 AND AssignedNurseProfileId IS NULL AND AssignedDoctorProfileId IS NULL;');");

            migrationBuilder.CreateIndex(
                name: "UX_PatientProfiles_PatientNumber",
                table: "PatientProfiles",
                column: "PatientNumber",
                unique: true,
                filter: "[PatientNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AspNetUsers_PhoneNumber",
                table: "AspNetUsers",
                column: "PhoneNumber",
                unique: true,
                filter: "[PhoneNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AppointmentPayments_TransactionReference",
                table: "AppointmentPayments",
                column: "TransactionReference",
                unique: true,
                filter: "[TransactionReference] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PendingRegistrations_NormalizedEmail",
                table: "PendingRegistrations",
                column: "NormalizedEmail",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PendingRegistrations");

            migrationBuilder.DropIndex(
                name: "UX_PatientProfiles_PatientNumber",
                table: "PatientProfiles");

            migrationBuilder.DropIndex(
                name: "UX_AspNetUsers_PhoneNumber",
                table: "AspNetUsers");

            migrationBuilder.DropIndex(
                name: "UX_AppointmentPayments_TransactionReference",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "PatientNumber",
                table: "PatientProfiles");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "NurseProfiles");

            migrationBuilder.DropColumn(
                name: "MustChangePassword",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "AppointmentPayments");

            migrationBuilder.DropSequence(
                name: "PatientNumberSeq");

            migrationBuilder.AlterColumn<string>(
                name: "PhoneNumber",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);
        }
    }
}

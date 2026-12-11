using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicAppointmentSystem.Migrations
{
    /// <inheritdoc />
    public partial class DoctorServiceAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DoctorServiceAssignments",
                columns: table => new
                {
                    DoctorProfileId = table.Column<int>(type: "int", nullable: false),
                    MedicalServiceId = table.Column<int>(type: "int", nullable: false),
                    AssignedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoctorServiceAssignments", x => new { x.DoctorProfileId, x.MedicalServiceId });
                    table.ForeignKey(
                        name: "FK_DoctorServiceAssignments_DoctorProfiles_DoctorProfileId",
                        column: x => x.DoctorProfileId,
                        principalTable: "DoctorProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DoctorServiceAssignments_MedicalServices_MedicalServiceId",
                        column: x => x.MedicalServiceId,
                        principalTable: "MedicalServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DoctorServiceAssignments_MedicalServiceId",
                table: "DoctorServiceAssignments",
                column: "MedicalServiceId");

            // ── BACKFILL: preserve existing behaviour ─────────────────────────
            // Before this feature, any doctor could serve any active service of
            // their own department. Seed one assignment row per (doctor, service)
            // pair sharing a department so every existing doctor keeps every
            // service they could previously be booked for. New assignments are
            // then managed from Admin → Doctor Services.
            migrationBuilder.Sql(@"
INSERT INTO DoctorServiceAssignments (DoctorProfileId, MedicalServiceId, AssignedByUserId, CreatedAt)
SELECT DISTINCT dp.Id, ms.Id, NULL, GETUTCDATE()
FROM DoctorProfiles dp
JOIN MedicalServices ms ON ms.DepartmentId = dp.DepartmentId;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DoctorServiceAssignments");
        }
    }
}

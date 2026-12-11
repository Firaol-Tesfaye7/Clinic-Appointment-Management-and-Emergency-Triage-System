using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicAppointmentSystem.Migrations
{
    /// <inheritdoc />
    public partial class TriageNurseRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AssessmentCompletedAt",
                table: "TriageCases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AssignedNurseProfileId",
                table: "TriageCases",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NurseAcceptedAt",
                table: "TriageCases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "NurseProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LicenseNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DepartmentId = table.Column<int>(type: "int", nullable: true),
                    YearsOfExperience = table.Column<int>(type: "int", nullable: false),
                    Bio = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Availability = table.Column<int>(type: "int", nullable: false),
                    MaxConcurrentCases = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NurseProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NurseProfiles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NurseProfiles_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "NurseAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TriageCaseId = table.Column<int>(type: "int", nullable: false),
                    NurseProfileId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AssignedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AcceptedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AssessmentCompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReleasedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReleaseReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NurseAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NurseAssignments_NurseProfiles_NurseProfileId",
                        column: x => x.NurseProfileId,
                        principalTable: "NurseProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NurseAssignments_TriageCases_TriageCaseId",
                        column: x => x.TriageCaseId,
                        principalTable: "TriageCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TriageCases_AssignedNurseProfileId",
                table: "TriageCases",
                column: "AssignedNurseProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_NurseAssignments_NurseProfileId_Status",
                table: "NurseAssignments",
                columns: new[] { "NurseProfileId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_NurseAssignments_TriageCaseId",
                table: "NurseAssignments",
                column: "TriageCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_NurseProfiles_DepartmentId",
                table: "NurseProfiles",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_NurseProfiles_UserId",
                table: "NurseProfiles",
                column: "UserId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_TriageCases_NurseProfiles_AssignedNurseProfileId",
                table: "TriageCases",
                column: "AssignedNurseProfileId",
                principalTable: "NurseProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TriageCases_NurseProfiles_AssignedNurseProfileId",
                table: "TriageCases");

            migrationBuilder.DropTable(
                name: "NurseAssignments");

            migrationBuilder.DropTable(
                name: "NurseProfiles");

            migrationBuilder.DropIndex(
                name: "IX_TriageCases_AssignedNurseProfileId",
                table: "TriageCases");

            migrationBuilder.DropColumn(
                name: "AssessmentCompletedAt",
                table: "TriageCases");

            migrationBuilder.DropColumn(
                name: "AssignedNurseProfileId",
                table: "TriageCases");

            migrationBuilder.DropColumn(
                name: "NurseAcceptedAt",
                table: "TriageCases");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicAppointmentSystem.Migrations
{
    /// <inheritdoc />
    public partial class PaymentAndBankAccountManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AppointmentPayments_AppointmentId",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "AppointmentPayments");

            migrationBuilder.RenameColumn(
                name: "Method",
                table: "AppointmentPayments",
                newName: "PaymentMethod");

            migrationBuilder.RenameColumn(
                name: "AmountCharged",
                table: "AppointmentPayments",
                newName: "TotalFee");

            migrationBuilder.AddColumn<int>(
                name: "PaymentMethod",
                table: "ConsultationFeeConfigs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SelectedPaymentMethod",
                table: "Appointments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BankAccountId",
                table: "AppointmentPayments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DepositAmount",
                table: "AppointmentPayments",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "DepositPaidAt",
                table: "AppointmentPayments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepositRecordedByUserId",
                table: "AppointmentPayments",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceFileName",
                table: "AppointmentPayments",
                type: "nvarchar(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceFilePath",
                table: "AppointmentPayments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDepositPaid",
                table: "AppointmentPayments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TransactionReference",
                table: "AppointmentPayments",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationNotes",
                table: "AppointmentPayments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VerifiedAt",
                table: "AppointmentPayments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerifiedByUserId",
                table: "AppointmentPayments",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BankAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BankName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AccountHolderName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AccountNumber = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BranchName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PaymentInstructions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankAccounts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentPayments_AppointmentId",
                table: "AppointmentPayments",
                column: "AppointmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentPayments_BankAccountId",
                table: "AppointmentPayments",
                column: "BankAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_AppointmentPayments_BankAccounts_BankAccountId",
                table: "AppointmentPayments",
                column: "BankAccountId",
                principalTable: "BankAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AppointmentPayments_BankAccounts_BankAccountId",
                table: "AppointmentPayments");

            migrationBuilder.DropTable(
                name: "BankAccounts");

            migrationBuilder.DropIndex(
                name: "IX_AppointmentPayments_AppointmentId",
                table: "AppointmentPayments");

            migrationBuilder.DropIndex(
                name: "IX_AppointmentPayments_BankAccountId",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "ConsultationFeeConfigs");

            migrationBuilder.DropColumn(
                name: "SelectedPaymentMethod",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "BankAccountId",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "DepositAmount",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "DepositPaidAt",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "DepositRecordedByUserId",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "EvidenceFileName",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "EvidenceFilePath",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "IsDepositPaid",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "TransactionReference",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "VerificationNotes",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "VerifiedAt",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "VerifiedByUserId",
                table: "AppointmentPayments");

            migrationBuilder.RenameColumn(
                name: "TotalFee",
                table: "AppointmentPayments",
                newName: "AmountCharged");

            migrationBuilder.RenameColumn(
                name: "PaymentMethod",
                table: "AppointmentPayments",
                newName: "Method");

            migrationBuilder.AddColumn<string>(
                name: "ReferenceNumber",
                table: "AppointmentPayments",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentPayments_AppointmentId",
                table: "AppointmentPayments",
                column: "AppointmentId");
        }
    }
}

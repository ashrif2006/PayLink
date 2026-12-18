using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationsAuditReconciliation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReconciliationReports_BillerId_SettlementDate",
                table: "ReconciliationReports");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_PaymentId_Channel",
                table: "Notifications");

            migrationBuilder.AlterColumn<Guid>(
                name: "BillerId",
                table: "ReconciliationReports",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<DateTime>(
                name: "AttemptStartedAt",
                table: "Notifications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentEventId",
                table: "Notifications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Notifications",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "Notifications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContextInformation",
                table: "AuditLogs",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceRecordId",
                table: "AuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "AuditLogs",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE notification SET UserId = payment.InitiatedByUserId " +
                "FROM Notifications AS notification " +
                "INNER JOIN Payments AS payment ON payment.Id = notification.PaymentId;");

            migrationBuilder.AlterColumn<Guid>(
                name: "UserId",
                table: "Notifications",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationReports_BillerId_SettlementDate",
                table: "ReconciliationReports",
                columns: new[] { "BillerId", "SettlementDate" },
                unique: true,
                filter: "[BillerId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationReports_SettlementDate",
                table: "ReconciliationReports",
                column: "SettlementDate",
                unique: true,
                filter: "[BillerId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PaymentEventId_Channel",
                table: "Notifications",
                columns: new[] { "PaymentEventId", "Channel" },
                unique: true,
                filter: "[PaymentEventId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PaymentId",
                table: "Notifications",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId",
                table: "Notifications",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_SourceType_SourceRecordId",
                table: "AuditLogs",
                columns: new[] { "SourceType", "SourceRecordId" },
                unique: true,
                filter: "[SourceRecordId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_PaymentEvents_PaymentEventId",
                table: "Notifications",
                column: "PaymentEventId",
                principalTable: "PaymentEvents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Users_UserId",
                table: "Notifications",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                "CREATE TRIGGER TR_AuditLogs_Immutable ON AuditLogs " +
                "INSTEAD OF UPDATE, DELETE AS " +
                "BEGIN SET NOCOUNT ON; " +
                "THROW 51000, 'Audit logs are immutable.', 1; END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS TR_AuditLogs_Immutable;");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_PaymentEvents_PaymentEventId",
                table: "Notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Users_UserId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_ReconciliationReports_BillerId_SettlementDate",
                table: "ReconciliationReports");

            migrationBuilder.DropIndex(
                name: "IX_ReconciliationReports_SettlementDate",
                table: "ReconciliationReports");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_PaymentEventId_Channel",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_PaymentId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_SourceType_SourceRecordId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "AttemptStartedAt",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "PaymentEventId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ContextInformation",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "SourceRecordId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "AuditLogs");

            migrationBuilder.AlterColumn<Guid>(
                name: "BillerId",
                table: "ReconciliationReports",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationReports_BillerId_SettlementDate",
                table: "ReconciliationReports",
                columns: new[] { "BillerId", "SettlementDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PaymentId_Channel",
                table: "Notifications",
                columns: new[] { "PaymentId", "Channel" });
        }
    }
}

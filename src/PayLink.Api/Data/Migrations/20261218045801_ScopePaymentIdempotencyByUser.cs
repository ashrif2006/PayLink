using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ScopePaymentIdempotencyByUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_IdempotencyKey",
                table: "Payments");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_InitiatedByUserId_IdempotencyKey",
                table: "Payments",
                columns: new[] { "InitiatedByUserId", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_InitiatedByUserId_IdempotencyKey",
                table: "Payments");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_IdempotencyKey",
                table: "Payments",
                column: "IdempotencyKey",
                unique: true);
        }
    }
}

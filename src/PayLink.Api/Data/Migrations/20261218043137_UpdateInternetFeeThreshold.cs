using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class UpdateInternetFeeThreshold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "FeeRules",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000004"),
                column: "Config",
                value: "{\"tiers\":[{\"upTo\":200,\"fee\":2.00},{\"upTo\":null,\"fee\":4.00}]}");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "FeeRules",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000004"),
                column: "Config",
                value: "{\"tiers\":[{\"upTo\":500,\"fee\":2.00},{\"upTo\":null,\"fee\":4.00}]}");
        }
    }
}

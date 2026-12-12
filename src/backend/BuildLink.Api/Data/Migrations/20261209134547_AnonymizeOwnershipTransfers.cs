using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnonymizeOwnershipTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ToUserId",
                table: "CompanyOwnershipTransfers",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "FromUserId",
                table: "CompanyOwnershipTransfers",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CompanyOwnershipTransfers_PendingParticipants",
                table: "CompanyOwnershipTransfers",
                sql: "\"Status\" <> 'Pending' OR (\"FromUserId\" IS NOT NULL AND \"ToUserId\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new System.NotSupportedException("Deleted account references cannot be restored automatically.");
        }
    }
}

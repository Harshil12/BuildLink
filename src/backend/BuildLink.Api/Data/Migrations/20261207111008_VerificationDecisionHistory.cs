using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class VerificationDecisionHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VerificationRequests_CompanyId",
                table: "VerificationRequests");

            migrationBuilder.DropIndex(
                name: "IX_VerificationRequests_UserId_Type",
                table: "VerificationRequests");

            migrationBuilder.DropIndex(
                name: "IX_VerificationRequests_UserId_Type_CompanyId",
                table: "VerificationRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VerificationRequests_Status",
                table: "VerificationRequests");

            migrationBuilder.CreateTable(
                name: "VerificationDecisionHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VerificationRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerificationDecisionHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VerificationDecisionHistory_VerificationRequests_Verificati~",
                        column: x => x.VerificationRequestId,
                        principalTable: "VerificationRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRequests_CompanyId_Type",
                table: "VerificationRequests",
                columns: new[] { "CompanyId", "Type" },
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Approved') AND \"CompanyId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRequests_UserId_Type",
                table: "VerificationRequests",
                columns: new[] { "UserId", "Type" },
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Approved') AND \"CompanyId\" IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VerificationRequests_Status",
                table: "VerificationRequests",
                sql: "\"Status\" IN ('Pending', 'Approved', 'Rejected', 'Revoked')");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationDecisionHistory_VerificationRequestId",
                table: "VerificationDecisionHistory",
                column: "VerificationRequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VerificationDecisionHistory");

            migrationBuilder.DropIndex(
                name: "IX_VerificationRequests_CompanyId_Type",
                table: "VerificationRequests");

            migrationBuilder.DropIndex(
                name: "IX_VerificationRequests_UserId_Type",
                table: "VerificationRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VerificationRequests_Status",
                table: "VerificationRequests");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRequests_CompanyId",
                table: "VerificationRequests",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRequests_UserId_Type",
                table: "VerificationRequests",
                columns: new[] { "UserId", "Type" },
                unique: true,
                filter: "\"Status\" = 'Pending' AND \"CompanyId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRequests_UserId_Type_CompanyId",
                table: "VerificationRequests",
                columns: new[] { "UserId", "Type", "CompanyId" },
                unique: true,
                filter: "\"Status\" = 'Pending' AND \"CompanyId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VerificationRequests_Status",
                table: "VerificationRequests",
                sql: "\"Status\" IN ('Pending', 'Approved', 'Rejected')");
        }
    }
}

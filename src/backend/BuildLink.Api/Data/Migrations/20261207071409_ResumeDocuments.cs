using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ResumeDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ResumeDocumentId",
                table: "JobApplications",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ResumeDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResumeDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResumeDocuments_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_ResumeDocumentId",
                table: "JobApplications",
                column: "ResumeDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_ResumeDocuments_StorageKey",
                table: "ResumeDocuments",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ResumeDocuments_UserId",
                table: "ResumeDocuments",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_JobApplications_ResumeDocuments_ResumeDocumentId",
                table: "JobApplications",
                column: "ResumeDocumentId",
                principalTable: "ResumeDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobApplications_ResumeDocuments_ResumeDocumentId",
                table: "JobApplications");

            migrationBuilder.DropTable(
                name: "ResumeDocuments");

            migrationBuilder.DropIndex(
                name: "IX_JobApplications_ResumeDocumentId",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "ResumeDocumentId",
                table: "JobApplications");
        }
    }
}

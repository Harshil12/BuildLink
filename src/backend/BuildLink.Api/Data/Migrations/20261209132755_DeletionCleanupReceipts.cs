using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class DeletionCleanupReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DeletionRequestId",
                table: "StorageDeletions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DeletionCleanupReceipts",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FilesScheduled = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeletionCleanupReceipts", x => x.RequestId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StorageDeletions_DeletionRequestId",
                table: "StorageDeletions",
                column: "DeletionRequestId");

            migrationBuilder.AddForeignKey(
                name: "FK_StorageDeletions_DeletionCleanupReceipts_DeletionRequestId",
                table: "StorageDeletions",
                column: "DeletionRequestId",
                principalTable: "DeletionCleanupReceipts",
                principalColumn: "RequestId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StorageDeletions_DeletionCleanupReceipts_DeletionRequestId",
                table: "StorageDeletions");

            migrationBuilder.DropTable(
                name: "DeletionCleanupReceipts");

            migrationBuilder.DropIndex(
                name: "IX_StorageDeletions_DeletionRequestId",
                table: "StorageDeletions");

            migrationBuilder.DropColumn(
                name: "DeletionRequestId",
                table: "StorageDeletions");
        }
    }
}

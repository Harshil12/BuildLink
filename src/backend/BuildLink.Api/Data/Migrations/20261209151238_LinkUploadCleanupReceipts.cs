using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LinkUploadCleanupReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DeletionRequestId",
                table: "StorageUploadIntents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OwnerUserId",
                table: "StorageUploadIntents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UploadsAssociated",
                table: "DeletionCleanupReceipts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_StorageUploadIntents_DeletionRequestId",
                table: "StorageUploadIntents",
                column: "DeletionRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_StorageUploadIntents_OwnerUserId",
                table: "StorageUploadIntents",
                column: "OwnerUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_StorageUploadIntents_DeletionCleanupReceipts_DeletionReques~",
                table: "StorageUploadIntents",
                column: "DeletionRequestId",
                principalTable: "DeletionCleanupReceipts",
                principalColumn: "RequestId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StorageUploadIntents_DeletionCleanupReceipts_DeletionReques~",
                table: "StorageUploadIntents");

            migrationBuilder.DropIndex(
                name: "IX_StorageUploadIntents_DeletionRequestId",
                table: "StorageUploadIntents");

            migrationBuilder.DropIndex(
                name: "IX_StorageUploadIntents_OwnerUserId",
                table: "StorageUploadIntents");

            migrationBuilder.DropColumn(
                name: "DeletionRequestId",
                table: "StorageUploadIntents");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "StorageUploadIntents");

            migrationBuilder.DropColumn(
                name: "UploadsAssociated",
                table: "DeletionCleanupReceipts");
        }
    }
}

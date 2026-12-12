using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class JobSlugs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Slug",
                table: "JobListings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.Sql("UPDATE \"JobListings\" SET \"Slug\" = 'job-' || replace(\"Id\"::text, '-', '') WHERE \"Slug\" IS NULL");
            migrationBuilder.AlterColumn<string>(name: "Slug", table: "JobListings", type: "character varying(100)",
                maxLength: 100, nullable: false, oldClrType: typeof(string), oldType: "character varying(100)", oldMaxLength: 100, oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobListings_Slug",
                table: "JobListings",
                column: "Slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JobListings_Slug",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "Slug",
                table: "JobListings");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PublicSlugs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Slug",
                table: "ProfessionalProfiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Slug",
                table: "Companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.Sql("UPDATE \"ProfessionalProfiles\" SET \"Slug\" = 'professional-' || replace(\"Id\"::text, '-', '') WHERE \"Slug\" IS NULL");
            migrationBuilder.Sql("UPDATE \"Companies\" SET \"Slug\" = 'company-' || replace(\"Id\"::text, '-', '') WHERE \"Slug\" IS NULL");
            migrationBuilder.AlterColumn<string>(name: "Slug", table: "ProfessionalProfiles", type: "character varying(100)",
                maxLength: 100, nullable: false, oldClrType: typeof(string), oldType: "character varying(100)", oldMaxLength: 100, oldNullable: true);
            migrationBuilder.AlterColumn<string>(name: "Slug", table: "Companies", type: "character varying(100)",
                maxLength: 100, nullable: false, oldClrType: typeof(string), oldType: "character varying(100)", oldMaxLength: 100, oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfessionalProfiles_Slug",
                table: "ProfessionalProfiles",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Companies_Slug",
                table: "Companies",
                column: "Slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProfessionalProfiles_Slug",
                table: "ProfessionalProfiles");

            migrationBuilder.DropIndex(
                name: "IX_Companies_Slug",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "Slug",
                table: "ProfessionalProfiles");

            migrationBuilder.DropColumn(
                name: "Slug",
                table: "Companies");
        }
    }
}

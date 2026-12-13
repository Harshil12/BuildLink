using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProfileAvailability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "ProfessionalProfiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "EmploymentAvailable",
                table: "ProfessionalProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "FreelanceAvailable",
                table: "ProfessionalProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ProjectAvailable",
                table: "ProfessionalProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "ProfessionalProfiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "YearsExperience",
                table: "ProfessionalProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProfessionalProfiles_Experience",
                table: "ProfessionalProfiles",
                sql: "\"YearsExperience\" IS NULL OR (\"YearsExperience\" >= 0 AND \"YearsExperience\" <= 80)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ProfessionalProfiles_Experience",
                table: "ProfessionalProfiles");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "ProfessionalProfiles");

            migrationBuilder.DropColumn(
                name: "EmploymentAvailable",
                table: "ProfessionalProfiles");

            migrationBuilder.DropColumn(
                name: "FreelanceAvailable",
                table: "ProfessionalProfiles");

            migrationBuilder.DropColumn(
                name: "ProjectAvailable",
                table: "ProfessionalProfiles");

            migrationBuilder.DropColumn(
                name: "State",
                table: "ProfessionalProfiles");

            migrationBuilder.DropColumn(
                name: "YearsExperience",
                table: "ProfessionalProfiles");
        }
    }
}

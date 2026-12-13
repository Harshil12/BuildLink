using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProfessionalRegistrations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ProfileEntries_Kind",
                table: "ProfileEntries");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProfileEntries_Kind",
                table: "ProfileEntries",
                sql: "\"Kind\" IN ('Qualification', 'Certification', 'Registration', 'Experience', 'Skill', 'Software', 'Language')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ProfileEntries_Kind",
                table: "ProfileEntries");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProfileEntries_Kind",
                table: "ProfileEntries",
                sql: "\"Kind\" IN ('Qualification', 'Certification', 'Experience', 'Skill', 'Software', 'Language')");
        }
    }
}

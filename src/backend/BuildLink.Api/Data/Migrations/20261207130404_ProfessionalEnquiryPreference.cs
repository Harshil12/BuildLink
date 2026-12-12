using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProfessionalEnquiryPreference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AcceptsEnquiries",
                table: "ProfessionalProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AcceptsEnquiries",
                table: "ProfessionalProfiles");
        }
    }
}

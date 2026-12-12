using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnonymizeEnquiries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ProjectEnquiries_Recipient",
                table: "ProjectEnquiries");

            migrationBuilder.AlterColumn<string>(
                name: "SenderUserId",
                table: "ProjectEnquiries",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<bool>(
                name: "RecipientRemoved",
                table: "ProjectEnquiries",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProjectEnquiries_Recipient",
                table: "ProjectEnquiries",
                sql: "(NOT \"RecipientRemoved\" AND ((\"ProfessionalProfileId\" IS NOT NULL)::int + (\"CompanyId\" IS NOT NULL)::int) = 1) OR (\"RecipientRemoved\" AND \"ProfessionalProfileId\" IS NULL AND \"CompanyId\" IS NULL AND \"Status\" = 'Closed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new System.NotSupportedException("Deleted enquiry participants and content cannot be restored automatically.");
        }
    }
}

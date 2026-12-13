using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectEnquiries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProjectEnquiries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderUserId = table.Column<string>(type: "text", nullable: false),
                    ProfessionalProfileId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    Location = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectEnquiries", x => x.Id);
                    table.CheckConstraint("CK_ProjectEnquiries_Recipient", "((\"ProfessionalProfileId\" IS NOT NULL)::int + (\"CompanyId\" IS NOT NULL)::int) = 1");
                    table.CheckConstraint("CK_ProjectEnquiries_Status", "\"Status\" IN ('Submitted', 'Viewed', 'Responded', 'Accepted', 'Declined', 'Closed')");
                    table.ForeignKey(
                        name: "FK_ProjectEnquiries_AspNetUsers_SenderUserId",
                        column: x => x.SenderUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectEnquiries_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectEnquiries_ProfessionalProfiles_ProfessionalProfileId",
                        column: x => x.ProfessionalProfileId,
                        principalTable: "ProfessionalProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EnquiryStatusHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnquiryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ActorUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnquiryStatusHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnquiryStatusHistory_ProjectEnquiries_EnquiryId",
                        column: x => x.EnquiryId,
                        principalTable: "ProjectEnquiries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EnquiryStatusHistory_EnquiryId",
                table: "EnquiryStatusHistory",
                column: "EnquiryId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectEnquiries_CompanyId",
                table: "ProjectEnquiries",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectEnquiries_ProfessionalProfileId",
                table: "ProjectEnquiries",
                column: "ProfessionalProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectEnquiries_SenderUserId",
                table: "ProjectEnquiries",
                column: "SenderUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EnquiryStatusHistory");

            migrationBuilder.DropTable(
                name: "ProjectEnquiries");
        }
    }
}

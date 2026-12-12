using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class JobDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ApplicationDeadline",
                table: "JobListings",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CategoryId",
                table: "JobListings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxExperience",
                table: "JobListings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinExperience",
                table: "JobListings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SalaryMax",
                table: "JobListings",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SalaryMin",
                table: "JobListings",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SalaryVisible",
                table: "JobListings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "WorkArrangement",
                table: "JobListings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "On-site");

            migrationBuilder.CreateIndex(
                name: "IX_JobListings_CategoryId",
                table: "JobListings",
                column: "CategoryId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JobListings_Experience",
                table: "JobListings",
                sql: "(\"MinExperience\" IS NULL OR \"MinExperience\" BETWEEN 0 AND 80) AND (\"MaxExperience\" IS NULL OR \"MaxExperience\" BETWEEN 0 AND 80) AND (\"MinExperience\" IS NULL OR \"MaxExperience\" IS NULL OR \"MinExperience\" <= \"MaxExperience\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JobListings_Salary",
                table: "JobListings",
                sql: "(\"SalaryMin\" IS NULL OR \"SalaryMin\" >= 0) AND (\"SalaryMax\" IS NULL OR \"SalaryMax\" >= 0) AND (\"SalaryMin\" IS NULL OR \"SalaryMax\" IS NULL OR \"SalaryMin\" <= \"SalaryMax\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JobListings_WorkArrangement",
                table: "JobListings",
                sql: "\"WorkArrangement\" IN ('On-site', 'Hybrid', 'Remote')");

            migrationBuilder.AddForeignKey(
                name: "FK_JobListings_ProfessionalCategories_CategoryId",
                table: "JobListings",
                column: "CategoryId",
                principalTable: "ProfessionalCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobListings_ProfessionalCategories_CategoryId",
                table: "JobListings");

            migrationBuilder.DropIndex(
                name: "IX_JobListings_CategoryId",
                table: "JobListings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JobListings_Experience",
                table: "JobListings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JobListings_Salary",
                table: "JobListings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JobListings_WorkArrangement",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "ApplicationDeadline",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "MaxExperience",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "MinExperience",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "SalaryMax",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "SalaryMin",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "SalaryVisible",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "WorkArrangement",
                table: "JobListings");
        }
    }
}

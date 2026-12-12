using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class JobPostingSearchData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CountryCode",
                table: "JobListings",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasUnknownPublicationHistory",
                table: "JobListings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Existing records may have been published before this timestamp was tracked.
            migrationBuilder.Sql("UPDATE \"JobListings\" SET \"HasUnknownPublicationHistory\" = TRUE");

            migrationBuilder.AddColumn<DateTime>(
                name: "PublishedAtUtc",
                table: "JobListings",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CountryCode",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "HasUnknownPublicationHistory",
                table: "JobListings");

            migrationBuilder.DropColumn(
                name: "PublishedAtUtc",
                table: "JobListings");
        }
    }
}

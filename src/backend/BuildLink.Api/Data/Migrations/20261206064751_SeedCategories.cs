using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeedCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "ProfessionalCategories",
                columns: new[] { "Id", "IsActive", "Name", "Slug" },
                values: new object[,]
                {
                    { new Guid("e2989000-8e28-47b4-9000-000000000001"), true, "Architects", "architects" },
                    { new Guid("e2989000-8e28-47b4-9000-000000000002"), true, "Interior Designers", "interior-designers" },
                    { new Guid("e2989000-8e28-47b4-9000-000000000003"), true, "Civil Engineers", "civil-engineers" },
                    { new Guid("e2989000-8e28-47b4-9000-000000000004"), true, "Structural Engineers", "structural-engineers" },
                    { new Guid("e2989000-8e28-47b4-9000-000000000005"), true, "Contractors", "contractors" },
                    { new Guid("e2989000-8e28-47b4-9000-000000000006"), true, "Landscape Architects", "landscape-architects" },
                    { new Guid("e2989000-8e28-47b4-9000-000000000007"), true, "Urban Planners", "urban-planners" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ProfessionalCategories",
                keyColumn: "Id",
                keyValue: new Guid("e2989000-8e28-47b4-9000-000000000001"));

            migrationBuilder.DeleteData(
                table: "ProfessionalCategories",
                keyColumn: "Id",
                keyValue: new Guid("e2989000-8e28-47b4-9000-000000000002"));

            migrationBuilder.DeleteData(
                table: "ProfessionalCategories",
                keyColumn: "Id",
                keyValue: new Guid("e2989000-8e28-47b4-9000-000000000003"));

            migrationBuilder.DeleteData(
                table: "ProfessionalCategories",
                keyColumn: "Id",
                keyValue: new Guid("e2989000-8e28-47b4-9000-000000000004"));

            migrationBuilder.DeleteData(
                table: "ProfessionalCategories",
                keyColumn: "Id",
                keyValue: new Guid("e2989000-8e28-47b4-9000-000000000005"));

            migrationBuilder.DeleteData(
                table: "ProfessionalCategories",
                keyColumn: "Id",
                keyValue: new Guid("e2989000-8e28-47b4-9000-000000000006"));

            migrationBuilder.DeleteData(
                table: "ProfessionalCategories",
                keyColumn: "Id",
                keyValue: new Guid("e2989000-8e28-47b4-9000-000000000007"));
        }
    }
}

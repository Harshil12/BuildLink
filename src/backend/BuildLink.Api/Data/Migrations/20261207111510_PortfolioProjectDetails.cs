using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PortfolioProjectDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AreaSquareMetres",
                table: "PortfolioProjects",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Collaborators",
                table: "PortfolioProjects",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProjectStatus",
                table: "PortfolioProjects",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Services",
                table: "PortfolioProjects",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AreaSquareMetres",
                table: "PortfolioProjects");

            migrationBuilder.DropColumn(
                name: "Collaborators",
                table: "PortfolioProjects");

            migrationBuilder.DropColumn(
                name: "ProjectStatus",
                table: "PortfolioProjects");

            migrationBuilder.DropColumn(
                name: "Services",
                table: "PortfolioProjects");
        }
    }
}

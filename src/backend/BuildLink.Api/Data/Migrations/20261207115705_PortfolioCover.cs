using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildLink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PortfolioCover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PortfolioMedia_ProjectId",
                table: "PortfolioMedia");

            migrationBuilder.AddColumn<bool>(
                name: "IsCover",
                table: "PortfolioMedia",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioMedia_ProjectId",
                table: "PortfolioMedia",
                column: "ProjectId",
                unique: true,
                filter: "\"IsCover\" = TRUE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PortfolioMedia_ProjectId",
                table: "PortfolioMedia");

            migrationBuilder.DropColumn(
                name: "IsCover",
                table: "PortfolioMedia");

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioMedia_ProjectId",
                table: "PortfolioMedia",
                column: "ProjectId");
        }
    }
}

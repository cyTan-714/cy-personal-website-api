using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddRunsAndHikes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "distance_m",
                table: "training_sessions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "elevation_gain_m",
                table: "training_sessions",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "distance_m",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "elevation_gain_m",
                table: "training_sessions");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAccentColour : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "accent_colour",
                table: "asp_net_users",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "green");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "accent_colour",
                table: "asp_net_users");
        }
    }
}

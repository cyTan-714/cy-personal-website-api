using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddVisitorIp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "shortened_ip",
                table: "visit_events",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "shortened_ip",
                table: "visit_events");
        }
    }
}

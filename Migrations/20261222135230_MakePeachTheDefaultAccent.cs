using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class MakePeachTheDefaultAccent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "accent_colour",
                table: "asp_net_users",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "peach",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10,
                oldDefaultValue: "green");
                migrationBuilder.Sql("UPDATE asp_net_users SET accent_colour = 'peach' WHERE accent_colour = 'green';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "accent_colour",
                table: "asp_net_users",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "green",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10,
                oldDefaultValue: "peach");
        }
    }
}

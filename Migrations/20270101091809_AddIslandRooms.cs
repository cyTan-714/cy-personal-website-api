using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddIslandRooms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "island_rooms",
                columns: table => new
                {
                    user_id = table.Column<string>(type: "text", nullable: false),
                    place = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wall = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    spot_left = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    spot_front = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    spot_right = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_island_rooms", x => new { x.user_id, x.place });
                    table.ForeignKey(
                        name: "fk_island_rooms_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "island_rooms");
        }
    }
}

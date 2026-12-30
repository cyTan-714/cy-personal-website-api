using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCommunityIslands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "community_islands",
                columns: table => new
                {
                    user_id = table.Column<string>(type: "text", nullable: false),
                    house = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    back_left = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    back_right = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    front_left = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    front_right = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    spot_left = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    spot_right = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    spot_front = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_community_islands", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_community_islands_asp_net_users_user_id",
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
                name: "community_islands");
        }
    }
}

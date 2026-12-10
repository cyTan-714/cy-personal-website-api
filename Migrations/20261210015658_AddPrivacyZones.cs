using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPrivacyZones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "show_route_ends",
                table: "tracker_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int[]>(
                name: "best_effort_seconds",
                table: "session_routes",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);

            migrationBuilder.CreateTable(
                name: "privacy_zones",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    lat_e6 = table.Column<int>(type: "integer", nullable: false),
                    lon_e6 = table.Column<int>(type: "integer", nullable: false),
                    hidden_lat_e6 = table.Column<int>(type: "integer", nullable: false),
                    hidden_lon_e6 = table.Column<int>(type: "integer", nullable: false),
                    radius_m = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_privacy_zones", x => x.id);
                    table.ForeignKey(
                        name: "fk_privacy_zones_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_privacy_zones_user_id",
                table: "privacy_zones",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "privacy_zones");

            migrationBuilder.DropColumn(
                name: "show_route_ends",
                table: "tracker_settings");

            migrationBuilder.DropColumn(
                name: "best_effort_seconds",
                table: "session_routes");
        }
    }
}

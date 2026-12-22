using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddActivities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "details",
                table: "training_sessions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "effort",
                table: "training_sessions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "own_activity_id",
                table: "training_sessions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sport",
                table: "training_sessions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "whats_new_seen_on",
                table: "tracker_settings",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "own_activities",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    icon = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    removed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_own_activities", x => x.id);
                    table.ForeignKey(
                        name: "fk_own_activities_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_training_sessions_own_activity_id",
                table: "training_sessions",
                column: "own_activity_id");

            migrationBuilder.CreateIndex(
                name: "ix_own_activities_user_id_name",
                table: "own_activities",
                columns: new[] { "user_id", "name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_training_sessions_own_activities_own_activity_id",
                table: "training_sessions",
                column: "own_activity_id",
                principalTable: "own_activities",
                principalColumn: "id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_training_sessions_own_activities_own_activity_id",
                table: "training_sessions");

            migrationBuilder.DropTable(
                name: "own_activities");

            migrationBuilder.DropIndex(
                name: "ix_training_sessions_own_activity_id",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "details",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "effort",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "own_activity_id",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "sport",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "whats_new_seen_on",
                table: "tracker_settings");
        }
    }
}

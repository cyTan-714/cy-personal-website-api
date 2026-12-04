using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBouldering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "grade_system",
                table: "training_sessions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "place_id",
                table: "training_sessions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "places",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'1000', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    branch = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    area = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    grade_system = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    website = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    map_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    added_by_id = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_places", x => x.id);
                    table.ForeignKey(
                        name: "fk_places_asp_net_users_added_by_id",
                        column: x => x.added_by_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "session_climbs",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    session_id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    grade = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    sent = table.Column<bool>(type: "boolean", nullable: false),
                    hold_colour = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_climbs", x => x.id);
                    table.ForeignKey(
                        name: "fk_session_climbs_training_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "training_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "session_comments",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    session_id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_comments", x => x.id);
                    table.ForeignKey(
                        name: "fk_session_comments_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_session_comments_training_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "training_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "place_reviews",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    place_id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    stars = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_place_reviews", x => x.id);
                    table.ForeignKey(
                        name: "fk_place_reviews_places_place_id",
                        column: x => x.place_id,
                        principalTable: "places",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_place_reviews_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "places",
                columns: new[] { "id", "added_by_id", "area", "branch", "created_at", "grade_system", "map_url", "name", "slug", "updated_at", "website" },
                values: new object[,]
                {
                    { 1, null, "Petaling Jaya", "Jaya One", new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc), "BumpDots", "https://www.google.com/maps/search/?api=1&query=BUMP%20Bouldering%20Jaya%20One", "BUMP Bouldering", "bump-jaya-one", new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc), "https://www.bumpbouldering.com/jaya-one" },
                    { 2, null, "Kuala Lumpur", "Pavilion Bukit Jalil", new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc), "BumpDots", "https://www.google.com/maps/search/?api=1&query=BUMP%20Bouldering%20Pavilion%20Bukit%20Jalil", "BUMP Bouldering", "bump-pavilion-bukit-jalil", new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc), "https://www.bumpbouldering.com/pavilion-bukit-jalil" },
                    { 3, null, "Bandar Sunway", "Sunway Square", new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc), "BumpDots", "https://www.google.com/maps/search/?api=1&query=BUMP%20Bouldering%20Sunway%20Square", "BUMP Bouldering", "bump-sunway-square", new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc), "https://www.bumpbouldering.com/" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_training_sessions_place_id",
                table: "training_sessions",
                column: "place_id");

            migrationBuilder.CreateIndex(
                name: "ix_place_reviews_place_id_user_id",
                table: "place_reviews",
                columns: new[] { "place_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_place_reviews_user_id",
                table: "place_reviews",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_places_added_by_id",
                table: "places",
                column: "added_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_places_name_branch",
                table: "places",
                columns: new[] { "name", "branch" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_places_slug",
                table: "places",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_session_climbs_session_id",
                table: "session_climbs",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_session_comments_session_id",
                table: "session_comments",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_session_comments_user_id",
                table: "session_comments",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_training_sessions_places_place_id",
                table: "training_sessions",
                column: "place_id",
                principalTable: "places",
                principalColumn: "id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_training_sessions_places_place_id",
                table: "training_sessions");

            migrationBuilder.DropTable(
                name: "place_reviews");

            migrationBuilder.DropTable(
                name: "session_climbs");

            migrationBuilder.DropTable(
                name: "session_comments");

            migrationBuilder.DropTable(
                name: "places");

            migrationBuilder.DropIndex(
                name: "ix_training_sessions_place_id",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "grade_system",
                table: "training_sessions");

            migrationBuilder.DropColumn(
                name: "place_id",
                table: "training_sessions");
        }
    }
}

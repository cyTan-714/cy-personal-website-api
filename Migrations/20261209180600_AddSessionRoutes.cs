using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "session_routes",
                columns: table => new
                {
                    session_id = table.Column<int>(type: "integer", nullable: false),
                    lat_e6 = table.Column<int[]>(type: "integer[]", nullable: false),
                    lon_e6 = table.Column<int[]>(type: "integer[]", nullable: false),
                    ele_dm = table.Column<int[]>(type: "integer[]", nullable: true),
                    seconds = table.Column<int[]>(type: "integer[]", nullable: true),
                    split_seconds = table.Column<int[]>(type: "integer[]", nullable: false),
                    split_climb_m = table.Column<int[]>(type: "integer[]", nullable: false),
                    sent_points = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_routes", x => x.session_id);
                    table.ForeignKey(
                        name: "fk_session_routes_training_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "training_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "session_routes");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkoutCovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cover",
                table: "workouts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // Existing Push, Pull and Leg days get the covers the templates have (Data/StarterWorkouts.cs),
            // in English or in Chinese (a template started in 中文 is saved under its Chinese name).
            // Only names that match exactly: a workout a member renamed keeps no cover until they pick one.
            migrationBuilder.Sql("UPDATE workouts SET cover = 'chest' WHERE name IN ('Push day', '推日');");
            migrationBuilder.Sql("UPDATE workouts SET cover = 'back' WHERE name IN ('Pull day', '拉日');");
            migrationBuilder.Sql("UPDATE workouts SET cover = 'legs' WHERE name IN ('Leg day', '腿日');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cover",
                table: "workouts");
        }
    }
}

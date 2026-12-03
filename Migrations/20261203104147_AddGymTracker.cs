using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddGymTracker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "exercises",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'1000', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    owner_id = table.Column<string>(type: "text", nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    muscle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    equipment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exercises", x => x.id);
                    table.ForeignKey(
                        name: "fk_exercises_asp_net_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tracker_settings",
                columns: table => new
                {
                    user_id = table.Column<string>(type: "text", nullable: false),
                    rest_timer_on = table.Column<bool>(type: "boolean", nullable: false),
                    rest_seconds = table.Column<int>(type: "integer", nullable: false),
                    default_visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    barbell_step = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    dumbbell_step = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    machine_step = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tracker_settings", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_tracker_settings_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "workouts",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    is_starter = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workouts", x => x.id);
                    table.ForeignKey(
                        name: "fk_workouts_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "exercise_steps",
                columns: table => new
                {
                    user_id = table.Column<string>(type: "text", nullable: false),
                    exercise_id = table.Column<int>(type: "integer", nullable: false),
                    weight_step = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exercise_steps", x => new { x.user_id, x.exercise_id });
                    table.ForeignKey(
                        name: "fk_exercise_steps_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_exercise_steps_exercises_exercise_id",
                        column: x => x.exercise_id,
                        principalTable: "exercises",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "training_sessions",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    workout_id = table.Column<int>(type: "integer", nullable: true),
                    title = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_training_sessions", x => x.id);
                    table.ForeignKey(
                        name: "fk_training_sessions_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_training_sessions_workouts_workout_id",
                        column: x => x.workout_id,
                        principalTable: "workouts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "workout_exercises",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    workout_id = table.Column<int>(type: "integer", nullable: false),
                    exercise_id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workout_exercises", x => x.id);
                    table.ForeignKey(
                        name: "fk_workout_exercises_exercises_exercise_id",
                        column: x => x.exercise_id,
                        principalTable: "exercises",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_workout_exercises_workouts_workout_id",
                        column: x => x.workout_id,
                        principalTable: "workouts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "session_exercises",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    session_id = table.Column<int>(type: "integer", nullable: false),
                    exercise_id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_exercises", x => x.id);
                    table.ForeignKey(
                        name: "fk_session_exercises_exercises_exercise_id",
                        column: x => x.exercise_id,
                        principalTable: "exercises",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_session_exercises_training_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "training_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "session_sets",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    session_exercise_id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    weight_kg = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    reps = table.Column<int>(type: "integer", nullable: false),
                    done = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_sets", x => x.id);
                    table.ForeignKey(
                        name: "fk_session_sets_session_exercises_session_exercise_id",
                        column: x => x.session_exercise_id,
                        principalTable: "session_exercises",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "exercises",
                columns: new[] { "id", "created_at", "equipment", "muscle", "name", "owner_id" },
                values: new object[,]
                {
                    { 1, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Chest", "Bench press", null },
                    { 2, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Chest", "Incline bench press", null },
                    { 3, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Chest", "Decline bench press", null },
                    { 4, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Chest", "Dumbbell bench press", null },
                    { 5, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Chest", "Incline dumbbell press", null },
                    { 6, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Chest", "Dumbbell fly", null },
                    { 7, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Chest", "Cable fly", null },
                    { 8, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Chest", "Machine chest press", null },
                    { 9, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Chest", "Pec deck", null },
                    { 10, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Chest", "Push-up", null },
                    { 11, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Chest", "Dip", null },
                    { 12, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Back", "Deadlift", null },
                    { 13, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Back", "Pull-up", null },
                    { 14, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Back", "Chin-up", null },
                    { 15, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Back", "Lat pulldown", null },
                    { 16, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Back", "Close-grip lat pulldown", null },
                    { 17, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Back", "Barbell row", null },
                    { 18, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Back", "Dumbbell row", null },
                    { 19, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Back", "Seated cable row", null },
                    { 20, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Back", "T-bar row", null },
                    { 21, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Back", "Machine row", null },
                    { 22, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Back", "Straight-arm pulldown", null },
                    { 23, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Back", "Back extension", null },
                    { 24, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Back", "Shrug", null },
                    { 25, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Legs", "Squat", null },
                    { 26, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Legs", "Front squat", null },
                    { 27, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Hack squat", null },
                    { 28, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Leg press", null },
                    { 29, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Legs", "Romanian deadlift", null },
                    { 30, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Legs", "Sumo deadlift", null },
                    { 31, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Legs", "Bulgarian split squat", null },
                    { 32, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Legs", "Walking lunge", null },
                    { 33, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Legs", "Goblet squat", null },
                    { 34, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Legs", "Step-up", null },
                    { 35, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Leg extension", null },
                    { 36, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Leg curl", null },
                    { 37, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Legs", "Hip thrust", null },
                    { 38, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Calf raise", null },
                    { 39, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Seated calf raise", null },
                    { 40, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Hip abduction", null },
                    { 41, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Legs", "Hip adduction", null },
                    { 42, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Shoulders", "Overhead press", null },
                    { 43, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Shoulders", "Seated dumbbell press", null },
                    { 44, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Shoulders", "Arnold press", null },
                    { 45, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Shoulders", "Machine shoulder press", null },
                    { 46, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Shoulders", "Lateral raise", null },
                    { 47, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Shoulders", "Cable lateral raise", null },
                    { 48, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Shoulders", "Front raise", null },
                    { 49, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Shoulders", "Rear delt fly", null },
                    { 50, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Shoulders", "Reverse pec deck", null },
                    { 51, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Shoulders", "Face pull", null },
                    { 52, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Shoulders", "Upright row", null },
                    { 53, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Biceps", "Barbell curl", null },
                    { 54, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Biceps", "EZ-bar curl", null },
                    { 55, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Biceps", "Dumbbell curl", null },
                    { 56, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Biceps", "Hammer curl", null },
                    { 57, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Biceps", "Incline dumbbell curl", null },
                    { 58, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Biceps", "Preacher curl", null },
                    { 59, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Biceps", "Cable curl", null },
                    { 60, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Biceps", "Concentration curl", null },
                    { 61, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Triceps", "Triceps pushdown", null },
                    { 62, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Triceps", "Overhead triceps extension", null },
                    { 63, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Triceps", "Skull crusher", null },
                    { 64, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Triceps", "Close-grip bench press", null },
                    { 65, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Triceps", "Triceps kickback", null },
                    { 66, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Triceps", "Bench dip", null },
                    { 67, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Forearms", "Wrist curl", null },
                    { 68, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Barbell", "Forearms", "Reverse curl", null },
                    { 69, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Core", "Hanging leg raise", null },
                    { 70, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Core", "Hanging knee raise", null },
                    { 71, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Core", "Cable crunch", null },
                    { 72, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Core", "Crunch", null },
                    { 73, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Core", "Decline sit-up", null },
                    { 74, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Core", "Russian twist", null },
                    { 75, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Core", "Ab wheel rollout", null },
                    { 76, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Bodyweight", "Core", "Dead bug", null },
                    { 77, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Core", "Pallof press", null },
                    { 78, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Cable", "Core", "Cable woodchop", null },
                    { 79, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Dumbbell", "Core", "Side bend", null },
                    { 80, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Machine", "Core", "Machine crunch", null }
                });

            migrationBuilder.CreateIndex(
                name: "ix_exercise_steps_exercise_id",
                table: "exercise_steps",
                column: "exercise_id");

            migrationBuilder.CreateIndex(
                name: "ix_exercises_owner_id_name",
                table: "exercises",
                columns: new[] { "owner_id", "name" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_session_exercises_exercise_id",
                table: "session_exercises",
                column: "exercise_id");

            migrationBuilder.CreateIndex(
                name: "ix_session_exercises_session_id",
                table: "session_exercises",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_session_sets_session_exercise_id",
                table: "session_sets",
                column: "session_exercise_id");

            migrationBuilder.CreateIndex(
                name: "ix_training_sessions_user_id_client_id",
                table: "training_sessions",
                columns: new[] { "user_id", "client_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_training_sessions_user_id_started_at",
                table: "training_sessions",
                columns: new[] { "user_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_training_sessions_workout_id",
                table: "training_sessions",
                column: "workout_id");

            migrationBuilder.CreateIndex(
                name: "ix_workout_exercises_exercise_id",
                table: "workout_exercises",
                column: "exercise_id");

            migrationBuilder.CreateIndex(
                name: "ix_workout_exercises_workout_id_exercise_id",
                table: "workout_exercises",
                columns: new[] { "workout_id", "exercise_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_workouts_user_id",
                table: "workouts",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "exercise_steps");

            migrationBuilder.DropTable(
                name: "session_sets");

            migrationBuilder.DropTable(
                name: "tracker_settings");

            migrationBuilder.DropTable(
                name: "workout_exercises");

            migrationBuilder.DropTable(
                name: "session_exercises");

            migrationBuilder.DropTable(
                name: "exercises");

            migrationBuilder.DropTable(
                name: "training_sessions");

            migrationBuilder.DropTable(
                name: "workouts");
        }
    }
}

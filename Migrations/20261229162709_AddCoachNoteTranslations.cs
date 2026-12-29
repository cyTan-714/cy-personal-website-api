using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCoachNoteTranslations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "translated_at",
                table: "coach_notes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "translated_language",
                table: "coach_notes",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "translated_text",
                table: "coach_notes",
                type: "character varying(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "translated_tip",
                table: "coach_notes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "translated_at",
                table: "coach_notes");

            migrationBuilder.DropColumn(
                name: "translated_language",
                table: "coach_notes");

            migrationBuilder.DropColumn(
                name: "translated_text",
                table: "coach_notes");

            migrationBuilder.DropColumn(
                name: "translated_tip",
                table: "coach_notes");
        }
    }
}

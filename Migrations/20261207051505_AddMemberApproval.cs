using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyPersonalWebsite.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMemberApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "approved_at",
                table: "asp_net_users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "confirmation_sent_at",
                table: "asp_net_users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                table: "asp_net_users",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<string>(
                name: "how_you_know_me",
                table: "asp_net_users",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            // Every account made before approval existed counts as confirmed and approved, so nobody
            // already signed up is locked out or deleted by the clean-up of unconfirmed accounts.
            // Like a DB::table('users')->update([...]) inside a Laravel migration.
            migrationBuilder.Sql("UPDATE asp_net_users SET email_confirmed = true, approved_at = now();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "approved_at",
                table: "asp_net_users");

            migrationBuilder.DropColumn(
                name: "confirmation_sent_at",
                table: "asp_net_users");

            migrationBuilder.DropColumn(
                name: "created_at",
                table: "asp_net_users");

            migrationBuilder.DropColumn(
                name: "how_you_know_me",
                table: "asp_net_users");
        }
    }
}

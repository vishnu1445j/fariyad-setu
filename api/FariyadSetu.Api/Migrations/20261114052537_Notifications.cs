using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <inheritdoc />
    public partial class Notifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "provider",
                table: "notification",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_ref",
                table: "notification",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "mobile_verified_at",
                table: "citizen",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "provider",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "provider_ref",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "mobile_verified_at",
                table: "citizen");
        }
    }
}
